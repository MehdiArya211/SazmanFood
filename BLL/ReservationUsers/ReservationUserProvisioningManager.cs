using Domain.Constants;
using Domain.Entities;
using Domain.Enums;
using DTO.Base;
using Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Utilities;
using Utilities.Extentions;

namespace BLL;

/// <summary>
/// ایجاد خودکار حساب ورود برای پرسنلی که در سهمیه غذا ثبت می‌شود.
/// </summary>
public class ReservationUserProvisioningManager
    : Manager<User, ApplicationContext>,
      IReservationUserProvisioningManager
{
    // همزمانی درخواست‌های تشخیص چهره در یک نمونه وب نباید
    // منجر به درج چند حساب یا دسترسی تکراری شود.
    private static readonly object ProvisioningSync = new();

    public ReservationUserProvisioningManager(
        DbContexts contexts,
        IHttpContextAccessor httpContextAccessor)
        : base(contexts, httpContextAccessor)
    {
    }

    public BaseResult EnsureReservationUser(
        long? personId,
        string personCode,
        string fullName,
        string nationalCode,
        long? organGarrisonId,
        long creatorId,
        int omdOrgId = 0)
    {
        lock (ProvisioningSync)
        {
            return EnsureReservationUserCore(
                personId, personCode, fullName, nationalCode,
                organGarrisonId, creatorId, omdOrgId);
        }
    }

    public BaseResult EnsureReservationRoleIfMissing(long userId)
    {
        lock (ProvisioningSync)
        {
            var user = UOW.Users.FirstOrDefault(x =>
                x.Id == userId && x.IsDeleted == false && x.IsEnabled);
            if (user == null)
                return new BaseResult(false, "حساب کاربری معتبر یافت نشد.");

            // نقش‌های موجود و دسترسی‌های وابسته به آن‌ها دست‌نخورده می‌مانند.
            if (user.RoleId > 0)
                return new BaseResult(true, null, user.Id);

            var roleResult = EnsureReservationRole();
            if (!roleResult.Status)
                return roleResult;

            user.RoleId = RoleConstant.MealBooker;
            return base.Update(user);
        }
    }

    private BaseResult EnsureReservationUserCore(
        long? personId,
        string personCode,
        string fullName,
        string nationalCode,
        long? organGarrisonId,
        long creatorId,
        int omdOrgId)
    {
        personCode = Normalize(personCode);

        if (string.IsNullOrWhiteSpace(personCode))
            return new BaseResult(false, "برای ساخت حساب کاربری، کد پرسنلی الزامی است.");

        int? parsedPersonCode = null;
        if (int.TryParse(personCode, out var personCodeValue))
            parsedPersonCode = personCodeValue;

        var hasDeletedAccount = UOW.Users.Any(x =>
            x.IsDeleted == true &&
            ((personId.HasValue && x.PersonId == personId.Value) ||
             x.Username == personCode ||
             (parsedPersonCode.HasValue && x.PersonCode == parsedPersonCode)));

        if (hasDeletedAccount)
        {
            return new BaseResult(false,
                "برای این کد حساب قبلی وجود دارد. با مدیر سامانه تماس بگیرید.");
        }

        var existingUser = UOW.Users.FirstOrDefault(x =>
            x.IsDeleted == false &&
            ((personId.HasValue && x.PersonId == personId.Value) ||
             x.Username == personCode ||
             (parsedPersonCode.HasValue && x.PersonCode == parsedPersonCode)));

        if (existingUser != null)
        {
            // تطابق نام کاربری به تنهایی کافی نیست؛ اگر حساب موجود صراحتاً
            // به شخص دیگری وصل شده، نباید با چهره یک نفر وارد آن حساب شد.
            if ((personId.HasValue && existingUser.PersonId.HasValue &&
                 existingUser.PersonId.Value != personId.Value) ||
                (parsedPersonCode.HasValue && existingUser.PersonCode.HasValue &&
                 existingUser.PersonCode.Value != parsedPersonCode.Value))
            {
                return new BaseResult(false,
                    "کد پرسنلی با اطلاعات هویتی حساب موجود مطابقت ندارد. با مدیر سامانه تماس بگیرید.");
            }

            if (!existingUser.IsEnabled)
            {
                return new BaseResult(false,
                    "حساب کاربری غیرفعال است. با مدیر سامانه تماس بگیرید.");
            }

            if (existingUser.RoleId <= 0)
            {
                var existingRoleResult = EnsureReservationRole();
                if (!existingRoleResult.Status)
                    return existingRoleResult;

                existingUser.RoleId = RoleConstant.MealBooker;
                var updateResult = base.Update(existingUser);
                if (!updateResult.Status)
                    return updateResult;
            }

            return new BaseResult(true,
                "حساب کاربری پرسنل قبلاً ایجاد شده است.", existingUser.Id);
        }

        var roleResult = EnsureReservationRole();
        if (!roleResult.Status)
            return roleResult;

        int? parsedNationalCode = null;
        if (int.TryParse(Normalize(nationalCode), out var nationalCodeValue))
            parsedNationalCode = nationalCodeValue;

        // کد پرسنلی شماره موبایل نیست. شماره ساختگی برای حساب نسازیم
        // تا پیامک‌ها یا بازیابی رمز به شخص دیگری ارسال نشود.
        var normalizedName = string.IsNullOrWhiteSpace(fullName)
            ? personCode
            : fullName.Trim().ToPersianCharacter();
        if (normalizedName.Length > 50)
            normalizedName = normalizedName.Substring(0, 50);

        var user = new User
        {
            Name = normalizedName,
            Username = personCode,
            Password = PasswordCredential.Create(personCode),
            Mobile = null,
            RoleId = RoleConstant.MealBooker,
            Type = UserType.Other,
            CreatorId = creatorId > 0 ? creatorId : null,
            CreateDate = DateTime.Now,
            IsDeleted = false,
            OmdOrgId = omdOrgId,
            PersonId = personId,
            PersonCode = parsedPersonCode,
            NationalCode = parsedNationalCode,
            OrganGarrisonId = organGarrisonId,
            PasswordIsChanged = false,
            IsEnabled = true
        };

        var result = base.Create(user);
        if (result.Status)
        {
            result.Message = "حساب کاربری رزرو غذا با موفقیت ایجاد شد.";
            return result;
        }

        // Unique Index نام کاربری در دیتابیس، رقابت بین چند نمونه وب
        // را در سطح SQL محدود می‌کند. در صورت همزمانی، حساب موجود
        // پس از شکست درج دوباره بررسی می‌شود.
        var createdElsewhere = UOW.Users.FirstOrDefault(x =>
            x.Username == personCode && x.IsDeleted == false);
        if (createdElsewhere != null &&
            createdElsewhere.IsEnabled &&
            (!personId.HasValue || !createdElsewhere.PersonId.HasValue ||
             createdElsewhere.PersonId.Value == personId.Value))
        {
            return new BaseResult(true,
                "حساب پرسنلی قبلاً ایجاد شده است.", createdElsewhere.Id);
        }

        return result;
    }

    private BaseResult EnsureReservationRole()
    {
        var role = UOW.Roles.FirstOrDefault(x =>
            x.Id == RoleConstant.MealBooker &&
            x.IsDeleted == false &&
            x.IsEnabled);

        if (role == null)
            return new BaseResult(false, "نقش رزروکننده غذا با شناسه 7 تعریف یا فعال نشده است.");

        var allowedMenuIds = UOW.Menus
            .Get(x =>
                x.IsEnabled &&
                (
                    (x.Area == "admin" && x.Controller == "dashboard" && x.Action == "index") ||
                    (x.Area == "reservemanagment" && x.Controller == "reserve" && x.Action == "index") ||
                    (x.Area == "fooduser" && x.Controller == "myfood" && x.Action == "index")
                ))
            .Select(x => x.Id)
            .ToList();

        var currentMenuIds = UOW.RoleMenus
            .Get(x => x.RoleId == RoleConstant.MealBooker)
            .Select(x => x.MenuId)
            .ToList();

        var missingMenuIds = allowedMenuIds
            .Except(currentMenuIds)
            .ToList();

        foreach (var menuId in missingMenuIds)
        {
            UOW.RoleMenus.Add(new RoleMenu
            {
                RoleId = RoleConstant.MealBooker,
                MenuId = menuId
            });
        }

        if (missingMenuIds.Count > 0 && UOW.Commit() == false)
            return new BaseResult(false, "ثبت دسترسی‌های نقش رزروکننده غذا با خطا همراه بوده است.");

        return new BaseResult(true, null, RoleConstant.MealBooker);
    }

    private static string Normalize(string value)
    {
        value = value?.Trim().ToEnglishNumber();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
