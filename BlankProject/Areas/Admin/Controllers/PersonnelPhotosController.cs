using System.Globalization;
using System.IO.Compression;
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
    private readonly DataExtractionPersonSyncClient _dataExtractionSync;
    private readonly ILogger<PersonnelPhotosController> _logger;
    public PersonnelPhotosController(
        PersonnelPhotoStore store,
        DataExtractionPersonSyncClient dataExtractionSync,
        ILogger<PersonnelPhotosController> logger)
    {
        _store = store;
        _dataExtractionSync = dataExtractionSync;
        _logger = logger;
    }
    private bool IsAdmin => HttpContext.Session.GetUser()?.RoleId == RoleConstant.Admin;
    private bool IsMealBooker => HttpContext.Session.GetUser()?.RoleId == RoleConstant.MealBooker;
    private bool CanSubmitOwnPhoto => IsMealBooker && !HttpContext.Session.GetInt32("ImpersonationAdminId").HasValue;

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        var user = HttpContext.Session.GetUser();
        if (user?.IsEnabled != true || (user.RoleId != RoleConstant.Admin && user.RoleId != RoleConstant.MealBooker))
            context.Result = StatusCode(403, "این بخش فقط برای مدیر سامانه و رزروکنندهٔ غذا در دسترس است.");
        base.OnActionExecuting(context);
    }

    private List<PersonnelPhoto> VisibleRecords(string? search = null, DateTime? from = null, DateTime? to = null)
    {
        var user = HttpContext.Session.GetUser();
        var query = (search ?? "").Trim();
        var code = PersonnelPhotoStore.NormalizeCode(query);
        return _store.List().Where(r => (IsAdmin || r.UploadedBy == user.Id) &&
            (!from.HasValue || r.CreatedUtc.AddMinutes(210).Date >= from.Value) &&
            (!to.HasValue || r.CreatedUtc.AddMinutes(210).Date <= to.Value) &&
            (query.Length == 0 || (r.FirstName + " " + r.LastName).Contains(query, StringComparison.OrdinalIgnoreCase) ||
             (code.Length > 0 && r.PersonnelCode.Contains(code, StringComparison.Ordinal))))
            .OrderByDescending(r => r.CreatedUtc).ThenBy(r => r.Id).ToList();
    }

    private PersonnelPhotosPage PageModel(PersonnelPhotoForm? form = null, string? search = null, int page = 1, string? fromDate = null, string? toDate = null)
    {
        search = (search ?? "").Trim();
        if (search.Length > 180) search = search[..180];
        try
        {
            var user = HttpContext.Session.GetUser();
            var all = VisibleRecords();
            var valid = TryDates(fromDate, toDate, out var from, out var to);
            var matching = valid ? VisibleRecords(search, from, to) : new List<PersonnelPhoto>();
            var pages = Math.Max(1, (matching.Count + 19) / 20);
            page = Math.Clamp(page, 1, pages);
            var currentPhoto = !IsAdmin && user != null ? _store.FindByUser(user.Id) : null;
            return new PersonnelPhotosPage
            {
                Form = IsAdmin ? new PersonnelPhotoForm() : NewFormForCurrentUser(),
                Records = IsAdmin ? matching : matching.Skip((page - 1) * 20).Take(20).ToList(),
                CurrentPhoto = currentPhoto,
                FromDate = fromDate ?? "", ToDate = toDate ?? "",
                Search = search, Page = page, Pages = IsAdmin ? 1 : pages, Matches = matching.Count, Total = all.Count,
                IsAdmin = IsAdmin, HasSubmitted = currentPhoto != null || (IsMealBooker && _store.HasSubmitted(user!.Id)),
                CanSubmit = CanSubmitOwnPhoto
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Could not load personnel photo records");
            ModelState.AddModelError("", "محل نگهداری عکس‌ها در دسترس نیست؛ مجوز پوشهٔ ذخیره‌سازی روی سرور را بررسی کنید.");
            return new PersonnelPhotosPage { Form = IsAdmin ? new() : NewFormForCurrentUser(), IsAdmin = IsAdmin, CanSubmit = CanSubmitOwnPhoto };
        }
    }

    [HttpGet]
    public IActionResult Index(string? search, int page = 1, string? fromDate = null, string? toDate = null)
        => View(PageModel(search: search, page: page, fromDate: fromDate, toDate: toDate));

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
        var personCode = user?.PersonCode?.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (username.Length is >= 1 and <= 20 && username.All(char.IsAsciiDigit) &&
            (personCode == null || (int.TryParse(username, out var numericUsername) && numericUsername == user?.PersonCode)))
            return username;
        return personCode ?? "";
    }

    [HttpPost, RequestSizeLimit(2 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 2 * 1024 * 1024)]
    public async Task<IActionResult> Save(PersonnelPhotoForm form)
    {
        if (!CanSubmitOwnPhoto)
            return StatusCode(403, "ثبت عکس فقط توسط خود پرسنل از حساب شخصی‌شان امکان‌پذیر است.");
        var user = HttpContext.Session.GetUser();
        var ownDetails = NewFormForCurrentUser();
        form.FirstName = ownDetails.FirstName;
        form.LastName = ownDetails.LastName;
        form.PersonnelCode = ownDetails.PersonnelCode;
        ModelState.Clear();
        TryValidateModel(form);
        var existing = _store.FindByUser(user.Id);
        if (string.IsNullOrWhiteSpace(form.PersonnelCode))
            ModelState.AddModelError("PersonnelCode", "کد پرسنلی حساب شما مشخص نیست؛ برای تکمیل اطلاعات با مدیر سامانه تماس بگیرید.");
        if (string.IsNullOrWhiteSpace(form.LastName))
            ModelState.AddModelError("LastName", "نام و نام خانوادگی حساب شما کامل نیست؛ با مدیر سامانه تماس بگیرید.");
        if (form.Photo == null && existing == null)
            ModelState.AddModelError("Photo", "عکس پرسنلی را انتخاب کنید.");
        if (form.Photo != null && form.Photo.Length < PersonnelPhotoStore.MinPhotoBytes)
            ModelState.AddModelError("Photo", "حجم عکس کمتر از ۳۰ کیلوبایت است؛ عکس بزرگ‌تری انتخاب کنید.");
        if (form.Photo != null && form.Photo.Length > PersonnelPhotoStore.MaxPhotoBytes)
            ModelState.AddModelError("Photo", "حجم عکس بیشتر از ۸۰۰ کیلوبایت است؛ عکس کوچک‌تری انتخاب کنید.");
        if (!ModelState.IsValid) return View("Index", PageModel(form));
        try
        {
            var wasUpdate = existing != null;
            PersonnelPhoto record;
            if (form.Photo != null)
            {
                record = await _store.SaveAsync(form, user.Id, HttpContext.RequestAborted, allowOwnReplace: true);
            }
            else
            {
                record = existing!;
            }
            _logger.LogInformation(
                "Personnel photo saved. PhotoId: {PhotoId}, UserId: {UserId}, Replace: {Replace}, NewFile: {NewFile}",
                record.Id, user.Id, wasUpdate, form.Photo != null);

            var sync = await _dataExtractionSync.SyncAsync(
                record, _store.PhotoPath(record), HttpContext.RequestAborted);
            if (sync.Success)
            {
                TempData["PersonnelPhotoSuccess"] = wasUpdate
                    ? $"اطلاعات و عکس به‌روز شد. {sync.Message}"
                    : $"اطلاعات و عکس ثبت شد. {sync.Message}";
            }
            else
            {
                _logger.LogWarning(
                    "Personnel photo saved locally but DataExtraction sync failed. PhotoId: {PhotoId}, Reason: {Reason}",
                    record.Id, sync.Message);
                TempData["PersonnelPhotoError"] =
                    $"اطلاعات و عکس در سامانه تغذیه ذخیره شد؛ اما ثبت در نرم‌افزار مدیریت یکپارچه دستگاه‌ها ناموفق بود. {sync.Message}";
            }
            return RedirectToAction(nameof(Index));
        }
        catch (PersonnelPhotoQualityException ex) { ModelState.AddModelError("Photo", ex.Message); }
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

    [AcceptVerbs("GET", "POST")]
    [RequestFormLimits(ValueCountLimit = 100000)]
    public IActionResult Export(string? search, string? fromDate, string? toDate, string scope = "all", List<Guid>? ids = null)
    {
        if (!IsAdmin) return StatusCode(403, "خروجی کلی فقط برای مدیر سامانه در دسترس است.");
        if (!TryExportRecords(search, fromDate, toDate, scope, ids, out var records))
            return BadRequest("بازه تاریخ نامعتبر است یا هیچ پرونده‌ای انتخاب نشده است.");
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("اطلاعات عکس پرسنل");
        sheet.RightToLeft = true;
        sheet.Cell(1, 1).Value = "نام";
        sheet.Cell(1, 2).Value = "نام خانوادگی";
        sheet.Cell(1, 3).Value = "کد پرسنلی";
        sheet.Cell(1, 4).Value = "نام فایل عکس";
        sheet.Cell(1, 5).Value = "تاریخ ثبت (شمسی، ایران)";
        sheet.Column(3).Style.NumberFormat.Format = "@";
        var row = 2;
        foreach (var record in records)
        {
            sheet.Cell(row, 1).Value = record.FirstName;
            sheet.Cell(row, 2).Value = record.LastName;
            sheet.Cell(row, 3).Value = record.PersonnelCode;
            sheet.Cell(row, 4).Value = record.PhotoName;
            sheet.Cell(row, 5).Value = PersianRegistrationDate(record.CreatedUtc);
            row++;
        }
        sheet.Columns(1, 5).Width = 26;
        var header = sheet.Range(1, 1, 1, 5);
        header.Style.Font.Bold = true;
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#167868");
        sheet.SheetView.FreezeRows(1);
        if (records.Count > 0) sheet.Range(1, 1, row - 1, 5).SetAutoFilter();
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "PersonnelPhotos.xlsx");
    }

    private static string PersianRegistrationDate(DateTime utc)
    {
        var date = utc.AddMinutes(210);
        var calendar = new PersianCalendar();
        return $"{calendar.GetYear(date):0000}/{calendar.GetMonth(date):00}/{calendar.GetDayOfMonth(date):00} {date:HH:mm:ss}";
    }

    private bool TryDates(string? fromDate, string? toDate, out DateTime? from, out DateTime? to)
    {
        from = null; to = null;
        bool Parse(string? value, out DateTime? date)
        {
            date = null;
            if (string.IsNullOrWhiteSpace(value)) return true;
            var parts = PersonnelPhotoStore.NormalizeCode(value).Split('/');
            if (parts.Length != 3 || !int.TryParse(parts[0], out var y) ||
                !int.TryParse(parts[1], out var m) || !int.TryParse(parts[2], out var d) || y < 1200 || y > 1600)
                return false;
            try { date = new PersianCalendar().ToDateTime(y, m, d, 0, 0, 0, 0); return true; }
            catch (ArgumentOutOfRangeException) { return false; }
        }
        if (!Parse(fromDate, out from) || !Parse(toDate, out to) ||
            (from.HasValue && to.HasValue && from.Value > to.Value))
        {
            ModelState.AddModelError("", "تاریخ‌ها را به‌صورت شمسی ۱۴۰۵/۰۹/۲۳ وارد کنید؛ تاریخ شروع باید قبل از پایان باشد.");
            return false;
        }
        return true;
    }

    private bool TryExportRecords(string? search, string? fromDate, string? toDate,
        string scope, List<Guid>? ids, out List<PersonnelPhoto> records)
    {
        records = new();
        if (!ModelState.IsValid || !TryDates(fromDate, toDate, out var from, out var to)) return false;
        if (scope != "all" && scope != "selected") return false;
        var selected = (ids ?? new()).ToHashSet();
        if (scope == "selected" && selected.Count == 0) return false;
        records = VisibleRecords(search, from, to)
            .Where(r => scope == "all" || selected.Contains(r.Id)).ToList();
        return records.Count > 0;
    }

    [HttpPost]
    [RequestFormLimits(ValueCountLimit = 100000)]
    public async Task<IActionResult> ExportPhotos(string? search, string? fromDate, string? toDate,
        string scope = "all", List<Guid>? ids = null)
    {
        if (!IsAdmin) return StatusCode(403);
        if (!TryExportRecords(search, fromDate, toDate, scope, ids, out var records))
            return BadRequest("بازه تاریخ نامعتبر است یا هیچ پرونده‌ای انتخاب نشده است.");
        var path = Path.Combine(Path.GetTempPath(), "personnel-photos-" + Guid.NewGuid().ToString("N") + ".zip");
        var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
            81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        try
        {
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var record in records)
                {
                    HttpContext.RequestAborted.ThrowIfCancellationRequested();
                    // Each registration has its own folder, so repeated personnel codes never overwrite a photo.
                    var entry = zip.CreateEntry(record.Id.ToString("N") + "/" + Path.GetFileName(record.PhotoName), CompressionLevel.NoCompression);
                    await using var target = entry.Open();
                    await using var photo = System.IO.File.OpenRead(_store.PhotoPath(record));
                    await photo.CopyToAsync(target, HttpContext.RequestAborted);
                }
            }
            stream.Position = 0;
            return File(stream, "application/zip", "PersonnelPhotos.zip");
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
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
