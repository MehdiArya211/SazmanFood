using Domain.Constants;
using Filters;
using Food.Models.Notifications;
using Food.Services.Notifications;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Services.SessionServices;

namespace Food.Areas.Admin.Controllers;

[Area("Admin")]
[UserAuthorize(IsPublic: true, CheckPasswordChange: false)]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class NotificationsController : Controller
{
    private readonly FoodNotificationStore _store;
    private readonly ILogger<NotificationsController> _logger;

    public NotificationsController(FoodNotificationStore store, ILogger<NotificationsController> logger)
    { _store = store; _logger = logger; }

    private bool IsAdmin => HttpContext.Session.GetUser()?.RoleId == RoleConstant.Admin;
    private bool IsFaceAuthenticatedSession =>
        HttpContext.Session.GetString("VerifiedFaceLogin") == "true" ||
        HttpContext.Session.GetString("LoginMethod") == "Face";

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (HttpContext.Session.GetUser()?.IsEnabled != true)
            context.Result = StatusCode(StatusCodes.Status403Forbidden, "برای مشاهدهٔ اعلان‌ها باید با حساب فعال وارد شوید.");
        else if (IsFaceAuthenticatedSession)
            context.Result = StatusCode(StatusCodes.Status403Forbidden, "اعلان‌ها فقط پس از ورود با نام کاربری و کلمهٔ عبور نمایش داده می‌شوند.");
        base.OnActionExecuting(context);
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var user = HttpContext.Session.GetUser();
        var items = await _store.ListForUserAsync(user.Id, HttpContext.RequestAborted);
        return View("Inbox", items);
    }

    [HttpGet]
    public async Task<IActionResult> Manage()
    {
        if (!IsAdmin) return StatusCode(403, "مدیریت اعلان‌ها فقط برای مدیر سامانه در دسترس است.");
        return View(new FoodNotificationManagePage { Items = await _store.ListForAdminAsync(HttpContext.RequestAborted) });
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(40 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 40 * 1024 * 1024)]
    public async Task<IActionResult> Create([Bind(Prefix = "Form")] FoodNotificationForm form)
    {
        if (!IsAdmin) return StatusCode(403, "فقط مدیر سامانه اجازهٔ ثبت اعلان دارد.");
        if (form.Image != null && form.Image.Length > FoodNotificationStore.MaxImageBytes)
            ModelState.AddModelError(nameof(form.Image), "حجم عکس نباید بیشتر از ۱۰ مگابایت باشد.");
        if (form.Attachment != null && form.Attachment.Length > FoodNotificationStore.MaxAttachmentBytes)
            ModelState.AddModelError(nameof(form.Attachment), "حجم فایل پیوست نباید بیشتر از ۲۵ مگابایت باشد.");
        if (!ModelState.IsValid)
            return View("Manage", await BuildManagePageAsync(form));

        try
        {
            var user = HttpContext.Session.GetUser();
            await _store.CreateAsync(form, user.Id, HttpContext.RequestAborted);
            TempData["FoodNotificationSuccess"] = "اعلان برای همهٔ کاربران ثبت شد و در ورود بعدی نمایش داده می‌شود.";
            return RedirectToAction(nameof(Manage));
        }
        catch (InvalidOperationException ex) { ModelState.AddModelError("", ex.Message); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Could not store notification attachments. AdminId: {AdminId}", HttpContext.Session.GetUser()?.Id);
            ModelState.AddModelError("", "ذخیرهٔ اعلان انجام نشد؛ فضای دیسک و مجوز نوشتن پوشهٔ پیوست‌ها را بررسی کنید.");
        }
        return View("Manage", await BuildManagePageAsync(form));
    }

    private async Task<FoodNotificationManagePage> BuildManagePageAsync(FoodNotificationForm form) =>
        new() { Form = form, Items = await _store.ListForAdminAsync(HttpContext.RequestAborted) };

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        if (!IsAdmin) return StatusCode(403, "فقط مدیر سامانه اجازهٔ حذف اعلان را دارد.");
        try
        {
            var deleted = await _store.DeleteAsync(id, HttpContext.RequestAborted);
            TempData[deleted ? "FoodNotificationSuccess" : "FoodNotificationError"] = deleted
                ? "اعلان و پیوست‌های آن حذف شد."
                : "اعلان موردنظر پیدا نشد.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Could not delete notification. NotificationId: {NotificationId}", id);
            TempData["FoodNotificationError"] = "حذف اعلان انجام نشد؛ مجوز پوشهٔ پیوست‌ها را بررسی کنید.";
        }
        return RedirectToAction(nameof(Manage));
    }

    [HttpGet]
    public async Task<IActionResult> NextUnread()
    {
        var user = HttpContext.Session.GetUser();
        var item = await _store.NextUnreadAsync(user.Id, HttpContext.RequestAborted);
        return Json(new { status = true, notification = item == null ? null : ToClientItem(item) });
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id)
    {
        var user = HttpContext.Session.GetUser();
        var item = await _store.GetForUserAsync(id, user.Id, HttpContext.RequestAborted);
        if (item == null) return NotFound(new { status = false, message = "اعلان پیدا نشد یا دیگر فعال نیست." });
        return Json(new { status = true, notification = ToClientItem(item) });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkRead(Guid id)
    {
        var user = HttpContext.Session.GetUser();
        var found = await _store.MarkReadAsync(id, user.Id, HttpContext.RequestAborted);
        return found
            ? Json(new { status = true })
            : NotFound(new { status = false, message = "اعلان پیدا نشد یا حذف شده است." });
    }

    [HttpGet]
    public async Task<IActionResult> Image(Guid id)
    {
        var user = HttpContext.Session.GetUser();
        var item = await _store.GetForUserAsync(id, user.Id, HttpContext.RequestAborted);
        if (item?.ImageStoredName == null) return NotFound();
        var path = _store.ImagePath(item);
        if (!System.IO.File.Exists(path)) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Cache-Control"] = "private, no-store";
        return PhysicalFile(path, ImageContentType(item.ImageStoredName));
    }

    [HttpGet]
    public async Task<IActionResult> Download(Guid id)
    {
        var user = HttpContext.Session.GetUser();
        var item = await _store.GetForUserAsync(id, user.Id, HttpContext.RequestAborted);
        if (item?.AttachmentStoredName == null) return NotFound();
        var path = _store.AttachmentPath(item);
        if (!System.IO.File.Exists(path)) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Cache-Control"] = "private, no-store";
        return PhysicalFile(path, "application/octet-stream", item.AttachmentOriginalName ?? "notification-attachment");
    }

    private object ToClientItem(FoodNotificationItem item) => new
    {
        id = item.Id,
        title = item.Title,
        body = item.Body,
        createdAtUtc = item.CreatedAtUtc,
        isRead = item.IsRead,
        imageUrl = item.ImageStoredName == null ? null : Url.Action(nameof(Image), new { id = item.Id }),
        imageName = item.ImageOriginalName,
        attachmentUrl = item.AttachmentStoredName == null ? null : Url.Action(nameof(Download), new { id = item.Id }),
        attachmentName = item.AttachmentOriginalName
    };

    private static string ImageContentType(string storedName) => Path.GetExtension(storedName).ToLowerInvariant() switch
    {
        ".jpg" => "image/jpeg",
        ".png" => "image/png",
        ".webp" => "image/webp",
        _ => "application/octet-stream"
    };
}
