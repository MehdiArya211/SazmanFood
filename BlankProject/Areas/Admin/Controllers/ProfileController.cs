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

        private readonly ISession session;
        private readonly IRedisManager Redis;
        private readonly IHttpContextAccessor httpContextAccessor;
        private readonly IUserLogManager logManager;
        private readonly IDataTableManager dataTableManager;

        public ProfileController(IUserManager _userManager, IHttpContextAccessor _httpContextAccessor, IUserPasswordHistoryManager _PasswordHistoryManager, IRedisManager _Redis,
                                 IUserLogManager _logManager, IDataTableManager _dataTableManager)
        {
            logManager = _logManager;
            dataTableManager = _dataTableManager;
            userManager = _userManager;
            PasswordHistoryManager = _PasswordHistoryManager;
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
            ViewBag.FullName = user.FullName;
            var model = new UserProfileChangePasswordDTO() { Id = user.Id, PasswordIsChanged = user.PasswordIsChanged };
            return View(model);
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ChangePassword(UserProfileChangePasswordDTO model, string Captcha)
        {
            // شناسه صاحب حساب فقط از نشست احراز هویت‌شده خوانده می‌شود؛
            // کاربر نباید بتواند شناسه حساب دیگری را از فرم ارسال کند.
            var currentUser = session.GetUser();
            if (currentUser == null)
                return Unauthorized(new { Status = false, Message = "نشست کاربری منقضی شده است." });

            if (model == null)
                return BadRequest(new { Status = false, Message = "اطلاعات تغییر رمز معتبر نیست." });

            model.Id = currentUser.Id;
            var captcha = HttpContext.Session.GetString("Captcha")?.Trim().ToEnglishNumber();
            Captcha = Captcha?.Trim().ToEnglishNumber();
            if (string.IsNullOrWhiteSpace(captcha) || captcha != Captcha)
            {
                _ = Redis.db.SetLog(Redis.ContextAccessor, ActionType.ChangePassword, MenuType.Profile, false, $"کاربر با آیدی {model.Id} : " + "کد امنیتی صحیح نیست!", model.Id, FajrActionType.changePassword).Result;
                return Json(new { Status = false, Message = "کد امنیتی صحیح نیست!" });
            }

            // ورودی رمز با همان روالی نرمال شود که موقع ذخیره و ورود استفاده می‌شود؛
            // این کار مقایسهٔ تکرار رمز و اعتبارسنجی ارقام فارسی/عربی را هماهنگ می‌کند.
            model.OldPassword = model.OldPassword?.Trim().ToEnglishNumber();
            model.Password = model.Password?.Trim().ToEnglishNumber();
            model.RePassword = model.RePassword?.Trim().ToEnglishNumber();
            ModelState.Clear();
            TryValidateModel(model);

            if (ModelState.IsValid)
            {
                var res = new BaseResult();

                // پیش از تغییر رمز فقط سابقه بررسی می‌شود؛ رمز ناموفق نباید به‌عنوان رمز استفاده‌شده ثبت شود.
                if (!PasswordHistoryManager.IsPasswordInHistory(model.Id, model.Password))
                {
                    res = userManager.ProfileChangePassword(model);
                    if (res.Status)
                        PasswordHistoryManager.CheckPasswordHistory(model.Id, model.Password, true);
                }
                else
                {
                    return Json(new
                    {
                        Status = false,
                        Message = "کلمه عبور جدید نباید با رمزهای قبلی شما یکسان باشد. رمز دیگری انتخاب کنید."
                    });
                }
                 
                _ = Redis.db.SetLog(Redis.ContextAccessor, ActionType.ChangePassword, MenuType.Profile, res.Status, $"کاربر با آیدی {model.Id} : " + res.Message, model.Id, FajrActionType.changePassword).Result;
                return Json(res);
            }
            else
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                _ = Redis.db.SetLog(Redis.ContextAccessor, ActionType.Update, MenuType.Profile, false, $"کاربر با آیدی {model.Id} : " + string.Join("/", errors), model.Id, FajrActionType.changePassword).Result;
                return Json(new
                {
                    Status = false,
                    Message = string.Join("</br>", errors)
                });
            }
        }
        #endregion

    }
}
