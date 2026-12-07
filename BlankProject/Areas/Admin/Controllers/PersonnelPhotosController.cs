using ClosedXML.Excel;
using Domain.Constants;
using Filters;
using Food.Models.PersonnelPhotos;
using Food.Services.PersonnelPhotos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Services.SessionServices;

namespace Food.Areas.Admin.Controllers;

[Area("Admin")]
[UserAuthorize(IsPublic: true)]
[AutoValidateAntiforgeryToken]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class PersonnelPhotosController : Controller
{
    private readonly PersonnelPhotoStore _store;
    private readonly ILogger<PersonnelPhotosController> _logger;
    public PersonnelPhotosController(PersonnelPhotoStore store, ILogger<PersonnelPhotosController> logger)
    { _store = store; _logger = logger; }
    private bool IsAdmin => HttpContext.Session.GetUser()?.RoleId == RoleConstant.Admin;
    private bool IsMealBooker => HttpContext.Session.GetUser()?.RoleId == RoleConstant.MealBooker;

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        var user = HttpContext.Session.GetUser();
        if (user?.IsEnabled != true || (user.RoleId != RoleConstant.Admin && user.RoleId != RoleConstant.MealBooker))
            context.Result = StatusCode(403, "این بخش فقط برای مدیر سامانه و رزروکنندهٔ غذا در دسترس است.");
        base.OnActionExecuting(context);
    }

    private List<PersonnelPhoto> VisibleRecords(string? search = null)
    {
        var user = HttpContext.Session.GetUser();
        var query = (search ?? "").Trim();
        var code = PersonnelPhotoStore.NormalizeCode(query);
        return _store.List().Where(r => (IsAdmin || r.UploadedBy == user.Id) &&
            (query.Length == 0 || (r.FirstName + " " + r.LastName).Contains(query, StringComparison.OrdinalIgnoreCase) ||
             (code.Length > 0 && r.PersonnelCode.Contains(code, StringComparison.Ordinal))))
            .OrderByDescending(r => r.CreatedUtc).ThenBy(r => r.Id).ToList();
    }

    private PersonnelPhotosPage PageModel(PersonnelPhotoForm? form = null, string? search = null, int page = 1)
    {
        search = (search ?? "").Trim();
        if (search.Length > 180) search = search[..180];
        try
        {
            var all = VisibleRecords();
            var matching = search.Length == 0 ? all : VisibleRecords(search);
            var pages = Math.Max(1, (matching.Count + 19) / 20);
            page = Math.Clamp(page, 1, pages);
            return new PersonnelPhotosPage
            {
                Form = form ?? NewFormForCurrentUser(), Records = matching.Skip((page - 1) * 20).Take(20).ToList(),
                Search = search, Page = page, Pages = pages, Matches = matching.Count, Total = all.Count,
                IsAdmin = IsAdmin, HasSubmitted = IsMealBooker && _store.HasSubmitted(HttpContext.Session.GetUser().Id)
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Could not load personnel photo records");
            ModelState.AddModelError("", "محل نگهداری عکس‌ها در دسترس نیست؛ مجوز پوشهٔ ذخیره‌سازی روی سرور را بررسی کنید.");
            return new PersonnelPhotosPage { Form = form ?? new(), IsAdmin = IsAdmin };
        }
    }

    [HttpGet]
    public IActionResult Index(string? search, int page = 1) => View(PageModel(search: search, page: page));

    private PersonnelPhotoForm NewFormForCurrentUser()
    {
        var user = HttpContext.Session.GetUser();
        if (user?.RoleId != RoleConstant.MealBooker) return new PersonnelPhotoForm();
        var fullNameParts = (user.FullName ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new PersonnelPhotoForm
        {
            FirstName = fullNameParts.FirstOrDefault() ?? "",
            LastName = string.Join(" ", fullNameParts.Skip(1)),
            PersonnelCode = CurrentUserPersonnelCode()
        };
    }

    private string CurrentUserPersonnelCode()
    {
        var user = HttpContext.Session.GetUser();
        var username = PersonnelPhotoStore.NormalizeCode(user?.Username);
        if (username.Length is >= 1 and <= 20 && username.All(char.IsAsciiDigit)) return username;
        return user?.PersonCode?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";
    }

    private static string NormalizePersonName(string? value)
    {
        var normalized = (value ?? "").Normalize(System.Text.NormalizationForm.FormKC)
            .Replace('ي', 'ی').Replace('ك', 'ک');
        return string.Join(" ", normalized.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    [HttpPost, RequestSizeLimit(6 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 6 * 1024 * 1024)]
    public async Task<IActionResult> Save(PersonnelPhotoForm form)
    {
        var user = HttpContext.Session.GetUser();
        if (IsMealBooker)
        {
            try
            {
                if (_store.HasSubmitted(user.Id))
                {
                    TempData["PersonnelPhotoError"] = "شما فقط یک‌بار می‌توانید اطلاعات و عکس خودتان را ثبت کنید؛ ثبت قبلی شما محفوظ است.";
                    return RedirectToAction(nameof(Index));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogError(ex, "Could not check one-time personnel photo registration. UserId: {UserId}", user.Id);
                ModelState.AddModelError("", "امکان بررسی سابقهٔ ثبت وجود ندارد؛ لطفاً بعداً دوباره تلاش کنید.");
                return View("Index", PageModel(form));
            }
        }
        form.FirstName = (form.FirstName ?? "").Trim();
        form.LastName = (form.LastName ?? "").Trim();
        form.PersonnelCode = PersonnelPhotoStore.NormalizeCode(form.PersonnelCode);
        ModelState.Clear();
        TryValidateModel(form);
        if (IsMealBooker)
        {
            var ownCode = CurrentUserPersonnelCode();
            if (string.IsNullOrWhiteSpace(ownCode))
                ModelState.AddModelError("PersonnelCode", "کد پرسنلی حساب شما مشخص نیست؛ برای تکمیل اطلاعات با مدیر سامانه تماس بگیرید.");
            else if (!string.Equals(form.PersonnelCode, ownCode, StringComparison.Ordinal))
                ModelState.AddModelError("PersonnelCode", "فقط می‌توانید اطلاعات و عکس مربوط به کد پرسنلی حساب خودتان را ثبت کنید.");

            var ownName = NormalizePersonName(user.FullName);
            var submittedName = NormalizePersonName(form.FirstName + " " + form.LastName);
            if (ownName.Length == 0 || !string.Equals(submittedName, ownName, StringComparison.Ordinal))
                ModelState.AddModelError("FirstName", "نام و نام خانوادگی باید مطابق اطلاعات حساب کاربری شما باشد.");
        }
        if (form.Photo != null && (form.Photo.Length == 0 || form.Photo.Length > PersonnelPhotoStore.MaxPhotoBytes))
            ModelState.AddModelError("Photo", "عکس باید بین ۱ بایت و ۵ مگابایت باشد.");
        if (!ModelState.IsValid) return View("Index", PageModel(form));
        try
        {
            var record = await _store.SaveAsync(form, user.Id, HttpContext.RequestAborted, enforceSingleSubmission: IsMealBooker);
            _logger.LogInformation("Personnel photo saved. PhotoId: {PhotoId}, UserId: {UserId}", record.Id, user.Id);
            TempData["PersonnelPhotoSuccess"] = $"اطلاعات و عکس با نام «{record.PhotoName}» ثبت شد.";
            return RedirectToAction(nameof(Index));
        }
        catch (InvalidOperationException ex) { ModelState.AddModelError("", ex.Message); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Personnel photo save failed. UserId: {UserId}", HttpContext.Session.GetUser()?.Id);
            ModelState.AddModelError("", "ذخیرهٔ عکس انجام نشد؛ فضای دیسک و مجوز نوشتن پوشهٔ عکس‌ها را بررسی کنید.");
        }
        return View("Index", PageModel(form));
    }

    private PersonnelPhoto? Accessible(Guid id)
    {
        var record = _store.Find(id);
        return record != null && (IsAdmin || record.UploadedBy == HttpContext.Session.GetUser().Id) ? record : null;
    }

    [HttpGet]
    public IActionResult Photo(Guid id, bool download = false)
    {
        var record = Accessible(id);
        if (record == null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (download) return PhysicalFile(_store.PhotoPath(record), record.ContentType, record.PhotoName);
        return PhysicalFile(_store.PhotoPath(record), record.ContentType);
    }

    [HttpGet]
    public IActionResult DetailsFile(Guid id)
    {
        var record = Accessible(id);
        if (record == null) return NotFound();
        return PhysicalFile(_store.InfoPath(record), "application/json", record.PersonnelCode + ".json");
    }

    [HttpGet]
    public IActionResult Export()
    {
        if (!IsAdmin) return StatusCode(403, "خروجی کلی فقط برای مدیر سامانه در دسترس است.");
        var records = VisibleRecords();
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("اطلاعات عکس پرسنل");
        sheet.RightToLeft = true;
        sheet.Cell(1, 1).Value = "نام";
        sheet.Cell(1, 2).Value = "نام خانوادگی";
        sheet.Cell(1, 3).Value = "کد پرسنلی";
        sheet.Column(3).Style.NumberFormat.Format = "@";
        var row = 2;
        foreach (var record in records)
        {
            sheet.Cell(row, 1).Value = record.FirstName;
            sheet.Cell(row, 2).Value = record.LastName;
            sheet.Cell(row, 3).Value = record.PersonnelCode;
            row++;
        }
        sheet.Columns(1, 3).Width = 26;
        var header = sheet.Range(1, 1, 1, 3);
        header.Style.Font.Bold = true;
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#167868");
        sheet.SheetView.FreezeRows(1);
        if (records.Count > 0) sheet.Range(1, 1, row - 1, 3).SetAutoFilter();
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "PersonnelPhotos.xlsx");
    }

    [HttpPost]
    public async Task<IActionResult> Delete(Guid id)
    {
        if (!IsAdmin)
            return StatusCode(403, "ثبت اطلاعات فقط یک‌بار انجام می‌شود و امکان حذف آن توسط کاربر وجود ندارد.");
        try
        {
            var user = HttpContext.Session.GetUser();
            await _store.DeleteAsync(id, user.Id, IsAdmin);
            _logger.LogInformation("Personnel photo removed. PhotoId: {PhotoId}, UserId: {UserId}", id, user.Id);
            TempData["PersonnelPhotoSuccess"] = "عکس و پروندهٔ آن حذف شد.";
        }
        catch (InvalidOperationException ex) { TempData["PersonnelPhotoError"] = ex.Message; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Could not delete personnel photo. PhotoId: {PhotoId}", id);
            TempData["PersonnelPhotoError"] = "حذف انجام نشد؛ مجوز پوشهٔ عکس‌ها روی سرور را بررسی کنید.";
        }
        return RedirectToAction(nameof(Index));
    }
}
