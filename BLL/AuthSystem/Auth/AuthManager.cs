using BLL.Interface;
using Domain.Entities;
using Domain.Constants;
using Domain.Enums;
using DTO.Base;
using DTO.Menu;
using DTO.User;
using Infrastructure.Data;
using LinqKit;
using Microsoft.AspNetCore.Http;
using Services.SessionServices;
using Utilities;
using Utilities.Extentions;

namespace BLL
{
    /// <summary>
    /// عملیات احراز هویت و لاگین
    /// </summary>
    public class AuthManager : Manager<User, ApplicationContext>, IAuthManager
    {
        private readonly IHttpContextAccessor httpContextAccessor;
        private readonly ISession Session;

        public AuthManager(DbContexts _Context, IHttpContextAccessor httpContextAccessor) : base(_Context, httpContextAccessor)
        {
            this.httpContextAccessor = httpContextAccessor;
            Session = httpContextAccessor?.HttpContext?.Session ?? null;
        }



        /// <summary>
        /// گرفتن اطلاعات لاگین کاربر
        /// </summary>
        /// <param name="Username">نام کاربری</param>
        /// <param name="Password">کلمه عبور</param>
        /// <returns></returns>
        public BaseResult Login0(string Username = null, string Password = null, int? UserId = null)
        {
            Username = Username?.Trim().ToLower().ToEnglishNumber().ToPersianCharacter();
            if (UserId == null && (string.IsNullOrWhiteSpace(Username) || string.IsNullOrWhiteSpace(Password)))
                return new BaseResult(false, "نام کاربری و کلمه عبور را وارد کنید.");

            var authenticatedId = UserId.HasValue ? (long?)UserId.Value : VerifyPasswordAccount(Username, Password);
            if (!authenticatedId.HasValue)
                return new BaseResult(false, "نام کاربری یا کلمه عبور صحیح نیست.");
            #region گرفتن اطلاعات کاربر و اعتبار سنجی
            var filter = PredicateBuilder.New<User>(x => x.Id == authenticatedId.Value && x.IsDeleted == false);

            var user = UOW.Users.GetOneDTO<UserSessionDTO>(UserSessionDTO.Selector, filter);

            if (user == null)
                return new BaseResult
                {
                    Status = false,
                    Message = "حساب کاربری شما یافت نشد!"
                };
            if (!user.IsEnabled)
                return new BaseResult
                {
                    Status = false,
                    Message = "حساب کاربری شما فعال نمی باشد! </br> جهت فعالسازی با پشتیبانی تماس بگیرید.",
                    Model = user
                };
            #endregion


            #region بررسی دوره تغییر کلمه عبور توسط کاربر
            if (user.PasswordIsChanged)
            {
                var changePassCycle = UOW.Constants.GetChangePasswordCycle() ?? 60;
                if (user.ChangePasswordCycle != null)
                {
                    var cycle = changePassCycle;
                    if (user.ChangePasswordCycle != null && user.ChangePasswordCycle < changePassCycle)
                        cycle = (int)user.ChangePasswordCycle;
                    var LastChangePassword = UOW.UserLogs.FirstOrDefault(x => x.IsSuccess && x.MenuType == MenuType.Profile && x.ActionType == ActionType.ChangePassword && x.TargetId == user.Id);
                    // اگر کلمه عبور را تغییر نداده بود و یا به اندازه یک سیکل از اخرین تغییر آن گذشته بود
                    if (LastChangePassword == null || LastChangePassword.CreateDate.AddDays(cycle) < DateTime.Now)
                        user.PasswordIsChanged = false;
                }
            }
            #endregion


            SetAuthenticatedUser(user);

            return new BaseResult
            {
                Status = true,
                Message = "کاربر گرامی " + user.FullName + "، خوش آمدید.",
                Model = user
            };
        }

        public BaseResult Login(string Username = null, string Password = null, int? UserId = null)
        {
            Username = Username?.Trim().ToLower().ToEnglishNumber().ToPersianCharacter();
            if (UserId == null &&
                (string.IsNullOrWhiteSpace(Username) || string.IsNullOrWhiteSpace(Password)))
                return new BaseResult(false, "نام کاربری و کلمه عبور را وارد کنید.");

            // ابتدا حساب را با نام کاربری پیدا می‌کنیم و رمز را در حافظه اعتبارسنجی می‌کنیم.
            // هیچ رمز یا هش ورودی به شرط SQL فرستاده نمی‌شود.
            var authenticatedId = UserId.HasValue ? (long?)UserId.Value : VerifyPasswordAccount(Username, Password);
            if (!authenticatedId.HasValue)
                return new BaseResult(false, "نام کاربری یا کلمه عبور صحیح نیست.");

            #region گرفتن اطلاعات کاربر و اعتبار سنجی
            var filter = PredicateBuilder.New<User>(x => x.Id == authenticatedId.Value && x.IsDeleted == false);

            var user = UOW.Users.GetOneDTO<UserSessionDTO>(UserSessionDTO.Selector, filter);

            if (user == null)
                return new BaseResult
                {
                    Status = false,
                    Message = "نام کاربری یا کلمه عبور صحیح نیست."
                };
            if (!user.IsEnabled)
                return new BaseResult
                {
                    Status = false,
                    Message = "حساب کاربری شما فعال نمی باشد! </br> جهت فعالسازی با پشتیبانی تماس بگیرید.",
                    Model = user
                };
            #endregion


            // ✅ ست کردن سشن
            SetAuthenticatedUser(user);

            return new BaseResult
            {
                Status = true,
                Message = "کاربر گرامی " + user.FullName + "، خوش آمدید.",
                Model = user
            };
        }



        private long? VerifyPasswordAccount(string username, string password)
        {
            var account = UOW.Users.FirstOrDefault(x => x.Username == username && x.IsDeleted == false);

            // اکسل‌های قبلی صفر ابتدایی را حذف می‌کردند. فقط اگر نام کاربری دقیق وجود ندارد،
            // حساب رزروکننده عددی با همان کد دست‌نخورده را به عنوان نام مستعار بررسی کن.
            if (account == null && username.Length <= 20 && username.All(char.IsAsciiDigit))
            {
                var canonical = username.TrimStart('0');
                if (canonical.Length > 0)
                {
                    int? numericCode = int.TryParse(canonical, out var personCode) && personCode > 0
                        ? personCode : null;
                    var candidates = UOW.Users.Get(x =>
                            (x.Username == canonical || (numericCode.HasValue && x.PersonCode == numericCode)) &&
                            x.RoleId == RoleConstant.MealBooker && x.IsDeleted == false)
                        .Where(x => !string.IsNullOrEmpty(x.Username) && x.Username.All(char.IsAsciiDigit) &&
                            x.Username.TrimStart('0') == canonical).Take(2).ToList();
                    if (candidates.Count == 1) account = candidates[0];
                }
            }

            if (account == null)
                return null;
            if (PasswordCredential.Verify(account.Password, password))
                return account.Id;

            // فقط رمز اولیه کد پرسنلی که قبلاً بدون صفر ذخیره شده، با شکل دارای صفر هم پذیرفته شود.
            // این شاخه برای رمز تغییر یافته هرگز اجرا نمی‌شود و همچنان هش ذخیره‌شده بررسی می‌شود.
            if (!account.PasswordIsChanged && account.RoleId == RoleConstant.MealBooker &&
                account.Username.All(char.IsAsciiDigit))
            {
                var normalized = PasswordCredential.Normalize(password);
                if (!string.IsNullOrEmpty(normalized) && normalized.All(char.IsAsciiDigit) &&
                    normalized.TrimStart('0') == account.Username.TrimStart('0') &&
                    username.TrimStart('0') == account.Username.TrimStart('0') &&
                    PasswordCredential.Verify(account.Password, account.Username))
                    return account.Id;
            }
            return null;
        }

        public UserSessionDTO LoginWithFaceZP(long enrollId)
        {
            return LoginWithFaceZP(enrollId.ToString());
        }

        public UserSessionDTO LoginWithFaceZP(string personnelCode)
        {
            personnelCode = personnelCode?.Trim().ToEnglishNumber();
            if (string.IsNullOrWhiteSpace(personnelCode))
                return null;

            var user = UOW.Users.GetOneDTO<UserSessionDTO>(
                UserSessionDTO.FaceSelector,
                x => x.Username == personnelCode &&
                     x.IsEnabled && x.IsDeleted == false);

            if (user == null)
                return null;

            // کد عددی 001234 و 1234 به یک شخص اشاره می‌کنند،
            // ولی حسابی با PersonCode متناقض نباید پذیرفته شود.
            if (user.PersonCode.HasValue &&
                int.TryParse(personnelCode, out var numericCode) &&
                user.PersonCode.Value != numericCode)
                return null;

            SetAuthenticatedUser(user, includeMenus: false);
            return user;
        }

        public UserSessionDTO LoginWithVerifiedFacePersonnel(
            long personId, string personCode)
        {
            if (personId <= 0 || string.IsNullOrWhiteSpace(personCode))
                return null;

            personCode = personCode.Trim().ToEnglishNumber();
            var user = UOW.Users.GetOneDTO<UserSessionDTO>(
                UserSessionDTO.FaceSelector,
                x => x.PersonId == personId && x.IsEnabled && x.IsDeleted == false);

            if (user == null)
            {
                user = UOW.Users.GetOneDTO<UserSessionDTO>(
                    UserSessionDTO.FaceSelector,
                    x => x.Username == personCode && x.IsEnabled && x.IsDeleted == false);
            }

            if (user == null && int.TryParse(personCode, out var parsedCode))
            {
                user = UOW.Users.GetOneDTO<UserSessionDTO>(
                    UserSessionDTO.FaceSelector,
                    x => x.PersonCode == parsedCode &&
                         x.IsEnabled && x.IsDeleted == false);
            }

            if (user == null)
                return null;

            // تطابق صرفاً رشته‌ای کافی نیست؛ شناسه‌های هویتی
            // شناخته‌شده نباید به پرسنل دیگری تعلق داشته باشند.
            if (user.PersonId.HasValue && user.PersonId.Value != personId)
                return null;
            if (user.PersonCode.HasValue &&
                int.TryParse(personCode, out var expectedPersonCode) &&
                user.PersonCode.Value != expectedPersonCode)
                return null;

            SetAuthenticatedUser(user, includeMenus: false);
            return user;
        }

        /// <summary>
        /// گرفتن اطلاعات لازم برای ذخیره کاربر در سشن
        /// </summary>
        /// <param name="id">شناسه کاربر</param>
        /// <returns></returns>
        public UserSessionDTO GetSessionDTO(int id)
        {
            var user = UOW.Users.GetOneDTO<UserSessionDTO>(UserSessionDTO.Selector, x => x.Id == id);
            if (user?.RoleId == RoleConstant.Admin)
                user.Menus = UOW.Menus.GetDTO<MenuSessionDTO>(
                    MenuSessionDTO.Selector, x => x.IsEnabled)
                    .OrderBy(x => x.Order).ToList();
            return user;
        }




        private void SetAuthenticatedUser(UserSessionDTO user, bool includeMenus = true)
        {
            if (includeMenus && user?.RoleId == RoleConstant.Admin)
                user.Menus = UOW.Menus.GetDTO<MenuSessionDTO>(
                    MenuSessionDTO.Selector, x => x.IsEnabled)
                    .OrderBy(x => x.Order).ToList();
            else if (!includeMenus && user != null)
                user.Menus = Array.Empty<MenuSessionDTO>();

            Session.SetUser(user);
        }

        /// <summary>
        /// لاگ اوت کاربر
        /// </summary>
        public void Logout()
        {
            Session.RemoveUser();
        }



        /// <summary>
        ///  داده خامی که از منوهای کاربر دریافت می شود،
        ///  به صورت ساختار درختی واقعی در می آید
        /// </summary>
        /// <param name="data">داده خام خارج از ساختار درختی</param>
        /// <param name="parentId">آیدی والد</param>
        /// <returns></returns>
        public List<MenuSessionDTO> ReshapeMenuData(IEnumerable<MenuSessionDTO> data, long? parentId = null)
        {
            if (data == null || data.Count() == 0)
                return null;

            var model = data.Where(x => x.ParentId == parentId && x.ShowInMenu).ToList();

            if (model == null || model.Count() == 0)
                return null;

            foreach (var item in model)
                item.SubMenus = ReshapeMenuData(data, item.Id);

            return model;
        }


        public BaseResult LoginAuth00(string Username = null, string Password = null, int? UserId = null)
        {
            Username = Username?.Trim().ToLower().ToEnglishNumber().ToPersianCharacter();
            string HashPassword = Password?.GetHash();

            if (string.IsNullOrEmpty(Username) && string.IsNullOrEmpty(Password) && UserId == null)
                return new BaseResult { Status = false, Message = "نام کاربری و کلمه عبور را وارد کنید" };

            #region گرفتن اطلاعات کاربر و اعتبار سنجی
            var filter = PredicateBuilder.New<User>(true);
            if (UserId != null)
            {
                // ✅ ورود با چهره یا ورود مستقیم با UserId
                //اینجا باید بشه کدپرسنلی
                filter.And(x => x.Id == UserId);
            }
            else
            {
                // ✅ ورود با یوزرنیم و پسورد
                // filter.And(x => x.Username == Username && x.Password == HashPassword);
                filter.And(x => x.Username == Username);
            }

            var user = UOW.Users.GetOneDTO<UserSessionDTO>(UserSessionDTO.Selector, filter);

            if (user == null)
                return new BaseResult
                {
                    Status = false,
                    Message = "حساب کاربری شما یافت نشد!"
                };
            if (!user.IsEnabled)
                return new BaseResult
                {
                    Status = false,
                    Message = "حساب کاربری شما فعال نمی باشد! </br> جهت فعالسازی با پشتیبانی تماس بگیرید.",
                    Model = user
                };
            #endregion


            // ✅ ست کردن سشن
            SetAuthenticatedUser(user);

            return new BaseResult
            {
                Status = true,
                Message = "کاربر گرامی " + user.FullName + "، خوش آمدید.",
                Model = user
            };
        }
        public BaseResult LoginAuth(string UserId)
        {
           // var usermain=UOW.Users.GetById(UserId);
            var user = UOW.Users.GetOneDTO<UserSessionDTO>(UserSessionDTO.Selector, x=>x.Username==UserId);


            if (user == null)
                return new BaseResult
                {
                    Status = false,
                    Message = "حساب کاربری شما یافت نشد!"
                };
            if (!user.IsEnabled)
                return new BaseResult
                {
                    Status = false,
                    Message = "حساب کاربری شما فعال نمی باشد! </br> جهت فعالسازی با پشتیبانی تماس بگیرید.",
                    Model = user
                };


            SetAuthenticatedUser(user);

            return new BaseResult
            {
                Status = true,
                Message = "کاربر گرامی " + user.FullName + "، خوش آمدید.",
                Model = user
            };
        }
    }

}
