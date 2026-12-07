using System.Globalization;
using Domain.Constants;
using Filters;
using Food.Models.Files;
using Food.Services.Files;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Services.SessionServices;

namespace Food.Areas.Admin.Controllers;

[Area("Admin")]
[UserAuthorize(IsPublic: true)]
[AutoValidateAntiforgeryToken]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class FileManagerController : Controller
{
    private readonly ManagedFileStore _store;
    private readonly ILogger<FileManagerController> _logger;
    public FileManagerController(ManagedFileStore store, ILogger<FileManagerController> logger)
    { _store = store; _logger = logger; }

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        var user = HttpContext.Session.GetUser();
        if (user?.IsEnabled != true || user.RoleId != RoleConstant.Admin)
            context.Result = StatusCode(403, new { message = "فقط مدیر سامانه به مدیریت فایل دسترسی دارد." });
        base.OnActionExecuting(context);
    }

    [HttpGet]
    public IActionResult Index(string? search, string category = "all", int page = 1)
    {
        try
        {
            var all = _store.List();
            var categories = new[] { "all", "images", "documents", "programs", "archives", "other" };
            if (!categories.Contains(category)) category = "all";
            search = (search ?? "").Trim();
            if (search.Length > 180) search = search[..180];
            var filtered = all.Where(f => (category == "all" || f.Category == category) &&
                (search.Length == 0 || f.Name.Contains(search, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(f => f.CreatedUtc).ThenBy(f => f.Id).ToList();
            var pages = Math.Max(1, (filtered.Count + 19) / 20);
            page = Math.Clamp(page, 1, pages);
            return View(new FileManagerPage
            {
                Files = filtered.Skip((page - 1) * 20).Take(20).ToList(),
                Search = search, Category = category, Page = page, Pages = pages, Matches = filtered.Count,
                Total = all.Count, TotalBytes = all.Sum(f => f.Size),
                Counts = all.GroupBy(f => f.Category).ToDictionary(g => g.Key, g => g.Count())
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "File manager storage is unavailable");
            ViewBag.StorageError = "دسترسی به محل نگهداری فایل‌ها برقرار نیست. مجوز نوشتن پوشهٔ مدیریت فایل روی سرور را بررسی کنید.";
            return View(new FileManagerPage());
        }
    }

    [HttpPost, RequestSizeLimit(64 * 1024)]
    public Task<IActionResult> Start(string name, long size) => Run(async () =>
    {
        var user = HttpContext.Session.GetUser();
        var id = await _store.StartAsync(name, size, user.Id, user.FullName ?? user.Username);
        _logger.LogInformation("Managed upload started. FileId: {FileId}, UserId: {UserId}", id, user.Id);
        return Json(new { id, chunkBytes = ManagedFileStore.ChunkBytes });
    });

    [HttpPost, RequestSizeLimit(6 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 6 * 1024 * 1024)]
    public Task<IActionResult> Chunk(Guid id, int index, IFormFile chunk) => Run(async () =>
    {
        await _store.WriteChunkAsync(id, index, HttpContext.Session.GetUser().Id, chunk, HttpContext.RequestAborted);
        return Json(new { status = true });
    });

    [HttpPost]
    public Task<IActionResult> Complete(Guid id) => Run(async () =>
    {
        var user = HttpContext.Session.GetUser();
        var file = await _store.CompleteAsync(id, user.Id, HttpContext.RequestAborted);
        _logger.LogInformation("Managed file uploaded. FileId: {FileId}, UserId: {UserId}, Bytes: {Bytes}", id, user.Id, file.Size);
        return Json(new { status = true, name = file.Name });
    });

    [HttpPost]
    public Task<IActionResult> Cancel(Guid id) => Run(async () =>
    {
        await _store.CancelAsync(id, HttpContext.Session.GetUser().Id);
        return Json(new { status = true });
    });

    [HttpPost]
    public Task<IActionResult> Delete(Guid id) => Run(async () =>
    {
        await _store.DeleteAsync(id);
        _logger.LogInformation("Managed file deleted. FileId: {FileId}, UserId: {UserId}", id, HttpContext.Session.GetUser().Id);
        return Json(new { status = true });
    });

    [HttpGet]
    public IActionResult Download(Guid id)
    {
        var file = _store.Find(id);
        if (file == null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return PhysicalFile(_store.DataPath(id), "application/octet-stream", file.Name, enableRangeProcessing: true);
    }

    [HttpGet]
    public IActionResult Preview(Guid id)
    {
        var file = _store.Find(id);
        if (file == null) return NotFound();
        if (!CanPreview(file)) return NotFound();
        Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Content-Security-Policy"] = "sandbox; default-src 'none'; frame-ancestors 'self'";
        return PhysicalFile(_store.DataPath(id), file.ContentType, enableRangeProcessing: true);
    }

    private async Task<IActionResult> Run(Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        catch (OperationCanceledException) { return StatusCode(499); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Managed file operation failed. UserId: {UserId}", HttpContext.Session.GetUser()?.Id);
            return StatusCode(500, new { message = "ذخیره یا حذف فایل انجام نشد؛ فضای دیسک و مجوز نوشتن پوشهٔ فایل‌ها را بررسی کنید." });
        }
    }

    public static bool CanPreview(ManagedFile file) => file.ContentType.StartsWith("image/", StringComparison.Ordinal) || file.ContentType == "application/pdf";
    public static string Size(long bytes) => bytes >= 1024 * 1024 ? $"{bytes / (1024d * 1024):0.#} MB" : bytes >= 1024 ? $"{bytes / 1024d:0.#} KB" : $"{bytes} B";
    public static string PersianDate(DateTime utc)
    {
        var date = DateTime.SpecifyKind(utc, DateTimeKind.Utc).AddMinutes(210);
        var calendar = new PersianCalendar();
        return $"{calendar.GetYear(date):0000}/{calendar.GetMonth(date):00}/{calendar.GetDayOfMonth(date):00} · {date:HH:mm}";
    }
}
