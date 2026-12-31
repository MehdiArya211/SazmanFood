using BLL;
using ClosedXML.Excel;
using Domain.Constants;
using BLL.Interface;
using Domain.Enums;
using DTO.Base;
using DTO.User;
using FajrLog.Enum;
using Filters;
using ITOWebApiClient;
using Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Services.RedisService;
using Services.SessionServices;
using Utilities.Extentions;

namespace Food.Areas.AuthSystem.Controllers
{
    /// <summary>
    /// مدیریت کاربران - پرسنل
    /// </summary>
    [Area("AuthSystem")]
    [UserAuthorize(Area: "AuthSystem", Controller: "users", Action: "index")]
    public class UsersController : Controller
    {
        private readonly IUserManager UserManager;
        private readonly IRoleManager roleManager;
        private readonly IUserPasswordHistoryManager PasswordHistoryManager;
        private readonly IDataTableManager dataTableManager;
        private readonly IRedisManager Redis;
        private readonly ApiTokenCacheClient _apiTokenClient;
        private readonly IWebApiManager webApiManager;
        private readonly ISession Session;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<UsersController> _logger;

        public UsersController(
            IRedisManager _Redis,
            IHttpContextAccessor _httpContextAccessor,
            IUserManager _UserManager,
            IRoleManager _roleManager,
            IUserPasswordHistoryManager _PasswordHistoryManager,
            IDataTableManager _dataTableManager,
            ApiTokenCacheClient apiTokenCache,
            IWebApiManager _webApiManager,
            IServiceScopeFactory scopeFactory,
            ILogger<UsersController> logger)
        {
            UserManager = _UserManager;
            roleManager = _roleManager;
            dataTableManager = _dataTableManager;
            Redis = _Redis;
            _apiTokenClient = apiTokenCache;
            webApiManager = _webApiManager;
            Session = _httpContextAccessor.HttpContext.Session;

            _scopeFactory = scopeFactory;
            _logger = logger;

            PasswordHistoryManager = _PasswordHistoryManager;
        }

        private string GetAccessToken() => _apiTokenClient.GetApiToken(
            CustomSettings.Instance.ClientId,
            CustomSettings.Instance.Scope,
            CustomSettings.Instance.ClientSecret,
            CustomSettings.Instance.ROPC_UserName,
            CustomSettings.Instance.ROPC_Password).GetAwaiter().GetResult();

        private static string NormalizePersonCode(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "";

            var normalized = value.Trim().ToEnglishNumber();
            // کد پرسنلی رشته است، نه عدد اعشاری. فقط پسوند نمایشی .0 را حذف کن؛
            // صفر ابتدایی باید حفظ شود و عدد اعشاری غیرصفر نباید به حساب دیگری تبدیل شود.
            var dot = normalized.IndexOf('.');
            if (dot > 0 && dot < normalized.Length - 1 &&
                normalized[..dot].All(char.IsAsciiDigit) &&
                normalized[(dot + 1)..].All(c => c == '0'))
                normalized = normalized[..dot];

            return normalized;
        }

        private bool CanImportMealBookers() =>
            Session.GetUser()?.RoleId == RoleConstant.Admin;

        private sealed record MealBookerImportRowResult(
            int Row, string PersonCode, string FullName, string Status, string Message);

        #region نمایش همه

        public IActionResult Index()
        {
            ViewData["Roles"] = new SelectList(
                roleManager.GetSelectListDTO(),
                "Id",
                "Title"
            );

            return View();
        }

        [HttpPost]
        public ActionResult GetList(UserFilterDataTableDTO filters)
        {
            var SearchModel = dataTableManager.GetSearchModel();

            var model = UserManager.GetDataTableDTO(
                SearchModel,
                filters
            );

            return Json(model);
        }

        #endregion

        #region ثبت گروهی کاربران رزرو غذا

        [HttpGet]
        public IActionResult ImportMealBookers()
        {
            if (!CanImportMealBookers())
                return Forbid();

            return View();
        }

        [HttpGet]
        public IActionResult DownloadMealBookersTemplate()
        {
            if (!CanImportMealBookers())
                return Forbid();

            using var workbook = new XLWorkbook();
            var sheet = workbook.Worksheets.Add("کاربران رزرو غذا");
            sheet.RightToLeft = true;
            sheet.Cell(1, 1).Value = "کد پرسنلی";
            sheet.Cell(1, 2).Value = "نام";
            sheet.Cell(1, 3).Value = "نام خانوادگی";
            sheet.Column(1).Style.NumberFormat.Format = "@";
            sheet.Column(1).Width = 23;
            sheet.Column(2).Width = 25;
            sheet.Column(3).Width = 30;
            var header = sheet.Range(1, 1, 1, 3);
            header.Style.Font.Bold = true;
            header.Style.Fill.BackgroundColor = XLColor.LightGreen;

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return File(stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "MealBookersTemplate.xlsx");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult PreviewMealBookersColumns(IFormFile file, bool hasHeader)
        {
            if (!CanImportMealBookers())
                return StatusCode(StatusCodes.Status403Forbidden,
                    new { status = false, message = "دسترسی به ثبت گروهی کاربران ندارید." });

            if (file == null || file.Length == 0)
                return Json(new { status = false, message = "فایل اکسل را انتخاب کنید." });
            if (!string.Equals(Path.GetExtension(file.FileName), ".xlsx",
                    StringComparison.OrdinalIgnoreCase) || file.Length > 5 * 1024 * 1024)
                return Json(new { status = false,
                    message = "فقط فایل xlsx با حجم حداکثر ۵ مگابایت پذیرفته می‌شود." });

            try
            {
                using var stream = file.OpenReadStream();
                using var workbook = new XLWorkbook(stream);
                var sheet = workbook.Worksheets.FirstOrDefault();
                if (sheet?.FirstRowUsed() == null || sheet.FirstRowUsed().RowNumber() != 1)
                    return Json(new { status = false, message = "اطلاعات اکسل باید از ردیف اول شروع شود." });

                var count = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
                if (count == 0 || count > 200)
                    return Json(new { status = false,
                        message = "فایل باید بین ۱ تا ۲۰۰ ستون داده داشته باشد." });

                var columns = Enumerable.Range(1, count).Select(index =>
                {
                    var header = sheet.Cell(1, index);
                    var sample = sheet.Cell(hasHeader ? 2 : 1, index);
                    return new
                    {
                        index,
                        letter = header.Address.ColumnLetter,
                        title = hasHeader && !header.HasFormula
                            ? header.GetFormattedString()?.Trim() : "",
                        sample = sample.HasFormula ? "" : sample.GetFormattedString()?.Trim()
                    };
                }).ToArray();
                return Json(new { status = true, columns });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "پیش‌نمایش ستون‌های اکسل کاربران خوانده نشد.");
                return Json(new { status = false, message = "فایل اکسل خوانده نشد." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ImportMealBookers(IFormFile file, int codeColumn,
            int nameColumn, int familyColumn, bool hasHeader)
        {
            if (!CanImportMealBookers())
                return StatusCode(StatusCodes.Status403Forbidden,
                    new { status = false, message = "دسترسی به ثبت گروهی کاربران ندارید." });

            if (file == null || file.Length == 0)
                return Json(new { status = false, message = "فایل اکسل را انتخاب کنید." });

            if (!string.Equals(Path.GetExtension(file.FileName), ".xlsx",
                    StringComparison.OrdinalIgnoreCase) ||
                file.Length > 5 * 1024 * 1024)
                return Json(new { status = false,
                    message = "فقط فایل xlsx با حجم حداکثر ۵ مگابایت پذیرفته می‌شود." });

            try
            {
                using var fileStream = file.OpenReadStream();
                using var workbook = new XLWorkbook(fileStream);
                var sheet = workbook.Worksheets.FirstOrDefault();
                if (sheet == null || sheet.FirstRowUsed() == null)
                    return Json(new { status = false, message = "فایل اکسل فاقد اطلاعات است." });

                var lastColumn = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
                if (sheet.FirstRowUsed().RowNumber() != 1 || lastColumn > 200 ||
                    codeColumn < 1 || codeColumn > lastColumn ||
                    nameColumn < 1 || nameColumn > lastColumn ||
                    codeColumn == nameColumn ||
                    familyColumn < 0 || familyColumn > lastColumn ||
                    (familyColumn != 0 &&
                     (familyColumn == codeColumn || familyColumn == nameColumn)))
                    return Json(new { status = false,
                        message = "انتخاب ستون‌های اکسل معتبر نیست؛ فایل را دوباره بررسی کنید." });

                var combinedName = familyColumn == 0;
                var selectedColumns = combinedName
                    ? new[] { codeColumn, nameColumn }
                    : new[] { codeColumn, nameColumn, familyColumn };
                var rows = sheet.RowsUsed()
                    .Where(row => (!hasHeader || row.RowNumber() != 1) &&
                        selectedColumns.Any(column => !row.Cell(column).IsEmpty()))
                    .Take(1001).ToList();
                if (rows.Count == 0)
                    return Json(new { status = false, message = "فایل اکسل ردیف پرسنلی ندارد." });
                if (rows.Count > 1000)
                    return Json(new { status = false, message = "در هر فایل حداکثر ۱۰۰۰ نفر قابل ثبت است." });

                var results = new List<MealBookerImportRowResult>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var created = 0;
                var existing = 0;
                var failed = 0;
                var creatorId = Session.GetUser().Id;

                foreach (var row in rows)
                {
                    var rowNumber = row.RowNumber();
                    var personCode = "";
                    var fullName = "";
                    try
                    {
                        if (selectedColumns.Any(column => row.Cell(column).HasFormula))
                            throw new ArgumentException("استفاده از فرمول در ستون‌های اطلاعات پرسنل مجاز نیست.");

                        personCode = NormalizePersonCode(row.Cell(codeColumn).GetFormattedString());
                        // کد متنی اکسل (از جمله صفر ابتدایی) باید همان نام کاربری و رمز اولیه باشد.
                        // برای تشخیص تکرار، نسخه بدون صفر را جداگانه استفاده می‌کنیم.
                        var canonicalCode = personCode.TrimStart('0');
                        var firstOrFullName = row.Cell(nameColumn).GetFormattedString()?.Trim() ?? "";
                        var lastName = combinedName ? "" : row.Cell(familyColumn).GetFormattedString()?.Trim() ?? "";
                        fullName = combinedName
                            ? firstOrFullName
                            : $"{firstOrFullName} {lastName}".Trim();

                        if (personCode.Length < 6 || personCode.Length > 19 || canonicalCode.Length == 0 ||
                            personCode.Any(c => c < '0' || c > '9'))
                            throw new ArgumentException("کد پرسنلی باید ۶ تا ۱۹ رقم باشد. ستون کد را در اکسل از نوع Text قرار دهید.");
                        if (string.IsNullOrWhiteSpace(firstOrFullName))
                            throw new ArgumentException(combinedName
                                ? "نام و نشان در ستون انتخاب‌شده خالی است."
                                : "نام در ستون انتخاب‌شده خالی است.");
                        if (!combinedName && string.IsNullOrWhiteSpace(lastName))
                            throw new ArgumentException("نام خانوادگی در ستون انتخاب‌شده خالی است.");
                        if (fullName.Length > 50)
                            throw new ArgumentException("نام کامل نباید بیشتر از ۵۰ کاراکتر باشد.");
                        if (!seen.Add(canonicalCode))
                            throw new ArgumentException("این کد پرسنلی در همین فایل تکرار شده است.");

                        // Each row gets a fresh DbContext: a failed SaveChanges must
                        // not leave tracked entities behind for the following row.
                        using var scope = _scopeFactory.CreateScope();
                        var context = scope.ServiceProvider.GetRequiredService<ApplicationContext>();
                        int? numericCode = int.TryParse(personCode, out var parsedCode)
                            ? parsedCode : null;
                        var conflictingAccount = context.Users.FirstOrDefault(x =>
                            x.IsDeleted == false &&
                            x.Username != personCode &&
                            ((numericCode.HasValue && x.PersonCode == numericCode) ||
                             x.Username == canonicalCode));
                        if (conflictingAccount != null)
                        {
                            failed++;
                            results.Add(new MealBookerImportRowResult(
                                rowNumber, personCode, fullName, "failed",
                                "این کد پرسنلی به حسابی با نام کاربری متفاوت متصل است؛ با مدیر سامانه بررسی کنید."));
                            continue;
                        }

                        var provisioning = scope.ServiceProvider
                            .GetRequiredService<IReservationUserProvisioningManager>();
                        var saved = provisioning.EnsureReservationUser(
                            null, personCode, fullName, null, null, creatorId);

                        if (!saved.Status)
                        {
                            failed++;
                            results.Add(new MealBookerImportRowResult(
                                rowNumber, personCode, fullName, "failed",
                                saved.Message ?? "ثبت حساب انجام نشد."));
                            continue;
                        }

                        var alreadyExists = saved.Message?.Contains("قبلاً", StringComparison.Ordinal) == true;
                        if (alreadyExists) existing++;
                        else created++;
                        results.Add(new MealBookerImportRowResult(
                            rowNumber, personCode, fullName,
                            alreadyExists ? "existing" : "created",
                            alreadyExists
                                ? "حساب از قبل وجود دارد؛ رمز و دسترسی‌های قبلی حفظ شد."
                                : "حساب رزروکننده ایجاد شد."));
                    }
                    catch (ArgumentException ex)
                    {
                        failed++;
                        results.Add(new MealBookerImportRowResult(
                            rowNumber, personCode, fullName, "failed", ex.Message));
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex,
                            "ثبت گروهی کاربر رزرو غذا در ردیف {Row} ناموفق بود.", rowNumber);
                        failed++;
                        results.Add(new MealBookerImportRowResult(
                            rowNumber, personCode, fullName, "failed",
                            "ثبت حساب این ردیف با خطای سیستمی مواجه شد."));
                    }
                }

                return Json(new
                {
                    status = true,
                    total = results.Count,
                    created,
                    existing,
                    failed,
                    rows = results
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "خواندن فایل ثبت گروهی کاربران رزرو غذا ناموفق بود.");
                return Json(new { status = false,
                    message = "فایل اکسل خوانده نشد. فایل نمونه با پسوند xlsx را بررسی کنید." });
            }
        }

        #endregion

        #region ایجاد

        public IActionResult LoadCreateForm()
        {
            ViewData["RoleId"] = new SelectList(
                roleManager.GetSelectListDTO(),
                "Id",
                "Title"
            );

            ViewData["UserType"] = new SelectList(
                EnumExtensions.ToEnumViewModel<UserType>(),
                "Id",
                "Title"
            );

            ViewData["Gharargah"] = new SelectList(
                webApiManager.GetOrganInfo(GetAccessToken()),
                "Id",
                "UnitTitle"
            );


            return PartialView("_Create", new UserCreateDTO());
        }


        //[HttpGet]
        //public IActionResult GetOrgByGharargah(int id)
        //{
        //    var result = webApiManager.GetOrganInfo(
        //        id,
        //        access_token
        //    );

        //    return Json(result);
        //}


        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Create(UserCreateDTO model)
        {
            try
            {
                if (model.RoleId == 0)
                {
                    return Json(new
                    {
                        Status = false,
                        Message = "نوع دسترسی کاربر را مشخص کنید!"
                    });
                }

                if (!ModelState.IsValid)
                {
                    var errors = ModelState.Values
                        .SelectMany(v => v.Errors)
                        .Select(e => e.ErrorMessage);

                    return Json(new
                    {
                        Status = false,
                        Message = string.Join("</br>", errors)
                    });
                }

                var initialPassword = model.PersonCode!.Value
                    .ToString(System.Globalization.CultureInfo.InvariantCulture);
                var res = UserManager.Create(model);

                PasswordHistoryManager.CheckPasswordHistory(
                    res.Model,
                    initialPassword,
                    false
                );

                return Json(res);
            }
            catch
            {
                return Json(new
                {
                    Status = false,
                    Message = "ثبت اطلاعات با خطا همراه بوده است!"
                });
            }
        }


        #endregion


        #region ویرایش

        public IActionResult LoadEditForm(long id)
        {
            var user = UserManager.GetEditDTO(id);

            if (user == null)
                return NotFound();

            ViewData["RoleId"] = new SelectList(
                roleManager.GetSelectListDTO(),
                "Id",
                "Title",
                user.RoleId
            );

            ViewData["UserType"] = new SelectList(
                EnumExtensions.ToEnumViewModel<UserType>(),
                "Id",
                "Title",
                user.Type
            );

            ViewData["Gharargah"] = new SelectList(
                webApiManager.GetOrganInfo(GetAccessToken()),
                "Id",
                "UnitTitle",
                user.OmdOrgId
            );


            return PartialView("_Edit", user);
        }


        [HttpGet]
        public IActionResult GetEditOrgByGharargah(int id)
        {
            var result = webApiManager.GetOrganByGharargahId(
                id,
                GetAccessToken()
            );

            return Json(result);
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Edit(long id, UserEditDTO model)
        {
            try
            {
                if (id != model.Id)
                {
                    return Json(new
                    {
                        Status = false,
                        Message = "کاربر یافت نشد!"
                    });
                }

                if (model.RoleId == null)
                {
                    return Json(new
                    {
                        Status = false,
                        Message = "نوع دسترسی کاربر را مشخص کنید!"
                    });
                }

                if (!ModelState.IsValid)
                {
                    var errors = ModelState.Values
                        .SelectMany(v => v.Errors)
                        .Select(e => e.ErrorMessage);

                    return Json(new
                    {
                        Status = false,
                        Message = string.Join("</br>", errors)
                    });
                }

                return Json(UserManager.Update(model));
            }
            catch
            {
                return Json(new
                {
                    Status = false,
                    Message = "ثبت اطلاعات با خطا همراه بوده است!"
                });
            }
        }

        #endregion


        #region تغییر رمز

        public IActionResult LoadChangePasswordForm(long id, string FullName)
        {
            ViewBag.FullName = FullName;

            return PartialView(
                "_ChangePassword",
                new UserChangePasswordDTO
                {
                    Id = id
                }
            );
        }


        [HttpPost]
        public IActionResult ChangePassword(long id, UserChangePasswordDTO model)
        {
            if (!ModelState.IsValid)
            {
                return Json(new
                {
                    Status = false,
                    Message = "اطلاعات صحیح نیست"
                });
            }

            return Json(
                UserManager.ChangePassword(model)
            );
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ResetPassword(long id)
        {
            // دسترسی این عملیات با مجوز «کاربران» در UserAuthorize کنترل می‌شود.
            var result = UserManager.ResetPasswordToPersonnelCode(id);
            if (result.Status)
                _logger.LogInformation("Administrator reset a user's password to personnel code. TargetUserId: {UserId}, AdminId: {AdminId}",
                    id, Session.GetUser()?.Id);
            return Json(new { result.Status, result.Message });
        }

        #endregion


        #region فعال غیر فعال

        public IActionResult ToggleEnable(long id)
        {
            var model = UserManager.GetById(id);

            model.IsEnabled = !model.IsEnabled;

            var res = UserManager.Update(model);

            return Json(new
            {
                res.Status,
                model.IsEnabled
            });
        }

        #endregion


        #region حذف

        [HttpPost]
        public IActionResult Delete(long id)
        {
            var result = UserManager.Delete(id);

            return Json(new
            {
                Status = result,
                Message = result
                    ? "کاربر حذف شد"
                    : "حذف انجام نشد"
            });
        }

        #endregion
    }
}
