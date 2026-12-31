using BLL;
using BLL.Interface;
using Domain.Enums;
using DTO.User;
using DTO.UserLog;
using Filters;
using Microsoft.AspNetCore.Mvc;
using Services.RedisService;
using Services.SessionServices;
using FajrLog.Enum;
using DTO.Base;
using Utilities.Extentions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Food.Areas.Admin.Controllers
{

    /// <summary>
    /// پروفایل کاربر
    /// </summary>

    [Area("Admin")]
    //[UserAuthorize(Area: "admin", Controller: "profile", Action: "edit")]
    // فقط صفحه تغییر رمز از الزام تغییر رمز اولیه مستثنی است.
    // بقیه بخش‌های پروفایل باید همان قانون دسترسی را رعایت کنند.
    [UserAuthorize(IsPublic: true)]
    public class ProfileController : Controller
    {
        private readonly IUserManager userManager;
        private readonly IUserPasswordHistoryManager PasswordHistoryManager;
        private readonly IConstantManager constantManager;

        private readonly ISession session;
        private readonly IRedisManager Redis;
        private readonly IHttpContextAccessor httpContextAccessor;
        private readonly IUserLogManager logManager;
        private readonly IDataTableManager dataTableManager;

        public ProfileController(IUserManager _userManager, IHttpContextAccessor _httpContextAccessor, IUserPasswordHistoryManager _PasswordHistoryManager, IRedisManager _Redis,
                                 IUserLogManager _logManager, IDataTableManager _dataTableManager, IConstantManager _constantManager)
        {
            logManager = _logManager;
            dataTableManager = _dataTableManager;
            userManager = _userManager;
            PasswordHistoryManager = _PasswordHistoryManager;
            constantManager = _constantManager;
            httpContextAccessor = _httpContextAccessor;
            Redis = _Redis;
            session = _httpContextAccessor.HttpContext.Session;
        }


        #region نمایش ورود و خروج
        public IActionResult LoginLog()
        {
            return View();
        }


        /// <summary>
        /// لیست داده مورد نیاز برای دیتاتیبل
        /// </summary>
        /// <returns></returns>
        [HttpPost]
        public ActionResult GetLoginLog(UserLoginLogFilter filters)
        {
            var user = session.GetUser();
            filters.UserId = user.Id;
            var SearchModel = dataTableManager.GetSearchModel();
            var model = logManager.GetLoginDataTableDTO(SearchModel, filters);
            return Json(model);
        }

        #endregion


        #region ویرایش
        [UserAuthorize(IsPublic: true)]
        public IActionResult Edit()
        {
            var user = session.GetUser();
            var model = userManager.GetEditProfileDTO(user.Id);
            return View(model);
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Edit(UserEditProfileDTO model)
        {
            if (ModelState.IsValid)
            {
                var res = userManager.UpdateProfile(model);
                _ = Redis.db.SetLog(Redis.ContextAccessor, ActionType.Update, MenuType.Profile, res.Status, $"کاربر {model.Username} با آیدی {model.Id} : " + res.Message, model.Id, FajrActionType.editProfile).Result;
                return Json(res);
            }
            else
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                _ = Redis.db.SetLog(Redis.ContextAccessor, ActionType.Update, MenuType.Profile, false, $"کاربر {model.Username} با آیدی {model.Id} : " + string.Join("/", errors), model.Id, FajrActionType.editProfile).Result;
                return Json(new
                {
                    Status = false,
                    Message = string.Join("</br>", errors)
                });
            }
        }

        #endregion


        #region تغییر کلمه عبور
        [HttpGet]
        public IActionResult ChangePassword()
        {
            var user = session.GetUser();
            if (user == null)
                return RedirectToAction("Index", "Authentication", new { area = "" });
            return PasswordChangeView(user.Id, user.PasswordIsChanged, user.Username, user.FullName);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ChangePassword(UserProfileChangePasswordDTO model, string Captcha)
        {
            var currentUser = session.GetUser();
            var ajax = string.Equals(Request.Headers["X-Requested-With"].ToString(),
                "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);
            if (currentUser == null)
                return ajax ? Unauthorized(new { Status = false, Message = "نشست کاربری منقضی شده است." })
                    : RedirectToAction("Index", "Authentication", new { area = "" });

            IActionResult Failure(string message)
            {
                try
                {
                    _ = Redis.db.SetLog(Redis.ContextAccessor, ActionType.ChangePassword, MenuType.Profile,
                        false, "درخواست تغییر رمز ناموفق بود.", currentUser.Id, FajrActionType.changePassword).Result;
                }
                catch (Exception ex)
                {
                    HttpContext.RequestServices.GetService<ILogger<ProfileController>>()?.LogWarning(ex,
                        "Password change failure audit could not be saved for UserId {UserId}", currentUser.Id);
                }
                if (ajax) return Json(new { Status = false, Message = message });
                return PasswordChangeView(currentUser.Id, currentUser.PasswordIsChanged,
                    currentUser.Username, currentUser.FullName, message);
            }

            if (model == null) return Failure("اطلاعات تغییر رمز معتبر نیست.");

            // شناسه صاحب حساب از نشست خوانده می‌شود، نه از فرم.
            model.Id = currentUser.Id;
            var captcha = HttpContext.Session.GetString("Captcha")?.Trim().ToEnglishNumber();
            Captcha = Captcha?.Trim().ToEnglishNumber();
            HttpContext.Session.Remove("Captcha");
            if (string.IsNullOrWhiteSpace(captcha) || captcha != Captcha)
                return Failure("کد امنیتی صحیح نیست!");

            // رمز قبلی باید بدون دستکاری به اعتبارسنجی سازگار با هش‌های قدیمی برسد.
            model.Password = Utilities.PasswordCredential.Normalize(model.Password);
            model.RePassword = Utilities.PasswordCredential.Normalize(model.RePassword);
            ModelState.Clear();
            TryValidateModel(model);
            if (!ModelState.IsValid)
                return Failure(string.Join(" / ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage)));

            var res = userManager.ProfileChangePassword(model);
            if (!res.Status) return Failure(res.Message ?? "ذخیره رمز انجام نشد.");

            // شکست تاریخچه یا لاگ پس از ثبت موفق نباید پیام شکست تغییر رمز نشان دهد.
            try
            {
                PasswordHistoryManager.CheckPasswordHistory(model.Id, model.Password, true);
            }
            catch (Exception ex)
            {
                HttpContext.RequestServices.GetService<ILogger<ProfileController>>()?.LogWarning(ex, "Password history record failed for UserId {UserId}", model.Id);
            }
            try
            {
                _ = Redis.db.SetLog(Redis.ContextAccessor, ActionType.ChangePassword, MenuType.Profile,
                    true, "کلمه عبور با موفقیت تغییر یافت.", model.Id, FajrActionType.changePassword).Result;
            }
            catch (Exception ex)
            {
                HttpContext.RequestServices.GetService<ILogger<ProfileController>>()?.LogWarning(ex, "Password change audit failed for UserId {UserId}", model.Id);
            }

            if (ajax) return Json(res);

            // ارسال معمولی فرم و Redirect به Password Manager مرورگر اجازه تشخیص رمز جدید را می‌دهد.
            if (res.Model is bool forcedChange && forcedChange)
                return RedirectToAction("Index", "Reserve", new { area = "ReserveManagment" });
            TempData["PasswordChangeSuccess"] = "کلمه عبور با موفقیت تغییر یافت. در صورت نمایش پیام مرورگر، رمز ذخیره‌شده را به‌روزرسانی کنید.";
            return RedirectToAction(nameof(ChangePassword));
        }

        private IActionResult PasswordChangeView(long id, bool passwordIsChanged, string username, string fullName, string error = null)
        {
            // مقادیر رمز هرگز به HTML پاسخ بازگردانده نشوند.
            ModelState.Clear();
            ViewBag.FullName = fullName;
            ViewBag.Username = username;
            ViewBag.PasswordAllowedSameCharacters = constantManager.GetPasswordAllowedSameCharacters() ?? 4;
            ViewBag.Error = error;
            ViewBag.Success = TempData["PasswordChangeSuccess"];
            return View("ChangePassword", new UserProfileChangePasswordDTO { Id = id, PasswordIsChanged = passwordIsChanged });
        }
        #endregion

    }
}
