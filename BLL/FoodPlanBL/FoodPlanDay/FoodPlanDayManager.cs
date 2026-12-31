using BLL.Interface;
using Domain.Entities;
using DTO;
using DTO.Base;
using DTO.DataTable;
using DTO.Entities;
using Infrastructure.Data;
using Microsoft.AspNetCore.Http;

namespace BLL;

public class FoodPlanDayManager : Manager<FoodPlanDay, ApplicationContext>, IFoodPlanDayManager
{
    public FoodPlanDayManager(DbContexts contexts, IHttpContextAccessor httpContextAccessor) : base(contexts, httpContextAccessor)
    {
    }

    /// <summary>
    /// گرفتن لیست کاربران برای نمایش در پنل مدیریت
    /// </summary>
    /// <returns></returns>
    public DataTableResponseDTO<FoodPlanDayDataTableDTO> GetDataTableDTO(DataTableSearchDTO searchData)
    {
        return UOW.FoodPlanDay.GetDataTableDTO(searchData);
    }

    public DataTableResponseDTO<FoodPlanDayDataTableDTO> GetFoodPlanDayDataTableDTO(DataTableSearchDTO searchData, long FoodPlanId)
    {
        return UOW.FoodPlanDay.GetFoodPlanDayDataTableDTO(searchData, FoodPlanId);
    }

    public List<FoodPlanDayDataTableDTO> GetFoodPlanDayListForPlan(long foodPlanId)
    {
        return UOW.FoodPlanDay.GetDTO(
            FoodPlanDayDataTableDTO.Selector,
            x => x.FoodPlanId == foodPlanId && x.IsDeleted == false)
            .ToList();
    }

    public IList<SelectListDTO> GetSelectListDTO()
    {
        return UOW.Days.GetDTO<SelectListDTO>(SelectListDTO.DaySelector).ToList();
    }
    public IList<SelectListDTO> GetSelectListMealDTO()
    {
        return UOW.Meal.GetDTO<SelectListDTO>(SelectListDTO.MealSelector).ToList();
    }
    public IList<SelectListDTO> GetSelectListDaysDTO()
    {
        return UOW.Days.GetDTO<SelectListDTO>(SelectListDTO.DaySelector).ToList();
    }
    public IList<SelectListDTO> GetSelectListFoodDTO()
    {
        return UOW.Food.GetDTO<SelectListDTO>(SelectListDTO.FoodsSelector, x => x.IsDeleted != true && x.FoodTypesId == 3).ToList();
    }
    public IList<SelectListDTO> GetSelectListFoodDesserDTO()
    {
        return UOW.Food.GetDTO<SelectListDTO>(SelectListDTO.FoodsSelector, x => x.IsDeleted != true && x.FoodTypesId == 2).ToList();
    }
    public IList<SelectListDTO> GetSelectListFoodDorchinDTO()
    {
        return UOW.Food.GetDTO<SelectListDTO>(SelectListDTO.FoodsSelector, x => x.IsDeleted != true && x.FoodTypesId == 1).ToList();
    }

    public BaseResult AddFoodPlanDay(FoodPlanDayDataTableDTO model)
    {
        var error = ValidateFoodPlanDay(model);
        if (error != null)
            return new BaseResult(false, error);
        if (model.FoodPlanDayId != 0)
            return new BaseResult(false, "شناسه ردیف جدید معتبر نیست؛ فرم را دوباره باز کنید.");

        var fPday = new FoodPlanDay()
        {
            FoodPlanId = model.FoodPlanId,
            DayId = model.DayId,
            MealId = model.MealId,
            FoodId = model.FoodId,
            FoodDesserId = model.FoodDesserId,
            FoodDorchinId = model.FoodDorchinId,
            Count = model.Count,
            RegUserId = model.UserCreateId,
            CreateDate = DateTime.Now,
            RegDate = DateTime.Now,
            IsDeleted = false,
        };
        return base.Create(fPday);
    }

    public FoodPlanDayDataTableDTO GetFoodPlanDayEditDTO(long id)
    {
        if (id <= 0) return null;
        return UOW.FoodPlanDay.GetOneDTO<FoodPlanDayDataTableDTO>(FoodPlanDayDataTableDTO.Selector, x => x.Id == id && x.IsDeleted != true);
    }

    public BaseResult UpdateFoodPlanDay(FoodPlanDayDataTableDTO model)
    {
        var error = ValidateFoodPlanDay(model);
        if (error != null)
            return new BaseResult(false, error);

        // غذا فقط در همان برنامه‌ای که به آن تعلق دارد ویرایش می‌شود.
        var FPDEdit = UOW.FoodPlanDay.FirstOrDefault(x =>
            x.Id == model.FoodPlanDayId && x.FoodPlanId == model.FoodPlanId && x.IsDeleted != true);
        if (FPDEdit == null)
            return new BaseResult(false, "غذای مورد نظر در این برنامه یافت نشد یا حذف شده است.");
        // تغییر شناسه غذای اصلی برای وعده‌ای که رزرو جاری یا آینده دارد، ارتباط رزرو و برنامه را مختل می‌کند.
        // جزئیات رزرو شناسه برنامه ندارد، پس تطابق غذا/روز/وعده را محافظه‌کارانه بررسی می‌کنیم.
        if (FPDEdit.FoodId != model.FoodId &&
            UOW.FoodReserveDetail.Any(x => x.MainFoodId == FPDEdit.FoodId &&
                x.DayId == FPDEdit.DayId && x.MealId == FPDEdit.MealId &&
                x.FoodReserve.WeekEndDate >= DateTime.Today))
            return new BaseResult(false, "برای این غذا رزرو جاری یا آینده وجود دارد. از ویرایش درجا برای تغییر عنوان با حفظ رزرو استفاده کنید.");

        FPDEdit.DayId = model.DayId;
        FPDEdit.MealId = model.MealId;
        FPDEdit.FoodId = model.FoodId;
        FPDEdit.FoodDesserId = model.FoodDesserId;
        FPDEdit.FoodDorchinId = model.FoodDorchinId;
        FPDEdit.Count = model.Count;
        FPDEdit.LastEditUserId = model.UserCreateId;
        FPDEdit.LastEditDate = DateTime.Now;

        return base.Update(FPDEdit);
    }

    public BaseResult UpdateFoodPlanDayFood(long foodPlanId, long foodPlanDayId, long foodId,
        string title, string previousTitle, bool confirmSharedTitleChange, long userId)
    {
        title = title?.Trim();
        if (foodPlanId <= 0 || foodPlanDayId <= 0 || foodId <= 0 ||
            !UOW.FoodPlan.Any(x => x.Id == foodPlanId && x.IsDeleted != true))
            return new BaseResult(false, "شناسه برنامه یا غذا معتبر نیست.");

        if (string.IsNullOrWhiteSpace(title) || title.Length > 150)
            return new BaseResult(false, "عنوان غذا را وارد کنید (حداکثر ۱۵۰ کاراکتر).");

        var row = UOW.FoodPlanDay.FirstOrDefault(x =>
            x.Id == foodPlanDayId && x.FoodPlanId == foodPlanId && x.IsDeleted != true);
        if (row == null || row.FoodId != foodId)
            return new BaseResult(false, "ردیف غذا تغییر کرده یا یافت نشد؛ برنامه را دوباره باز کنید.");

        var food = UOW.Food.FirstOrDefault(x => x.Id == foodId && x.IsDeleted != true && x.FoodTypesId == 3);
        if (food == null)
            return new BaseResult(false, "غذای اصلی معتبر نیست.");

        if (!string.Equals(food.Title, previousTitle, StringComparison.Ordinal))
            return new BaseResult(false, "عنوان غذا قبلاً تغییر کرده است؛ برنامه را دوباره باز کنید.");

        if (string.Equals(food.Title, title, StringComparison.Ordinal))
            return new BaseResult(true, "عنوان غذا بدون تغییر باقی ماند.", title);

        if (!confirmSharedTitleChange)
            return new BaseResult(false, "تغییر عنوان در همه محل‌های استفاده از این غذا را تأیید کنید.");

        // فقط عنوان موجودیت غذا را تغییر بده؛ شناسه برنامه، غذا، رزرو و ژتون ثابت می‌مانند.
        // نام مشترک در همه برنامه‌ها، رزروها و گزارش‌های وابسته به این شناسه به‌روز می‌شود.
        food.Title = title;
        food.LastEditUserId = userId;
        food.LastEditDate = DateTime.Now;
        UOW.Food.Update(food, x => x.Title, x => x.LastEditUserId, x => x.LastEditDate);
        return UOW.Commit()
            ? new BaseResult(true, "عنوان غذا با حفظ شناسه و رزروها تغییر کرد.", title)
            : new BaseResult(false, "ذخیره عنوان غذا انجام نشد.");
    }

    private string ValidateFoodPlanDay(FoodPlanDayDataTableDTO model)
    {
        if (model == null || model.FoodPlanId <= 0 ||
            !UOW.FoodPlan.Any(x => x.Id == model.FoodPlanId && x.IsDeleted != true))
            return "برنامه غذایی مورد نظر یافت نشد یا حذف شده است.";

        if (model.DayId <= 0 || !UOW.Days.Any(x => x.Id == model.DayId))
            return "روز معتبر را انتخاب کنید.";
        if (model.MealId <= 0 || !UOW.Meal.Any(x => x.Id == model.MealId))
            return "وعده غذایی معتبر را انتخاب کنید.";
        if (model.FoodId <= 0 ||
            !UOW.Food.Any(x => x.Id == model.FoodId && x.IsDeleted != true && x.FoodTypesId == 3))
            return "غذای اصلی معتبر را انتخاب کنید.";
        if (model.FoodDesserId.HasValue &&
            !UOW.Food.Any(x => x.Id == model.FoodDesserId.Value && x.IsDeleted != true && x.FoodTypesId == 2))
            return "دسر انتخاب‌شده معتبر نیست؛ دسر دیگری انتخاب کنید یا آن را خالی بگذارید.";
        if (model.FoodDorchinId.HasValue &&
            !UOW.Food.Any(x => x.Id == model.FoodDorchinId.Value && x.IsDeleted != true && x.FoodTypesId == 1))
            return "دورچین انتخاب‌شده معتبر نیست؛ دورچین دیگری انتخاب کنید یا آن را خالی بگذارید.";
        if (model.Count < 0)
            return "تعداد پخت نمی‌تواند منفی باشد.";
        return null;
    }

    public BaseResult GetAllDay()
    {
        var res = UOW.Days.GetAll().ToList();
        return new BaseResult()
        {

            Message = "",
            Model = res
        };
    }

    public List<FoodPlanDayListForSahmiyebandiDTO> GetAllFoodForSahmiyebandikadrandvazifeh0(
    int orgId, long dayId, long mealId, long yearsId)
    {
        var foods = UOW.FoodPlanDay
            .GetDTO(FoodPlanDayListForSahmiyebandiDTO.Selector,
            x => x.FoodPlan.OrganId == orgId && x.DayId == dayId && x.MealId == mealId && x.FoodPlan.YearsId==4)
            .ToList();

        return foods;
    }

    public List<FoodPlanDayListForSahmiyebandiDTO> GetAllFoodForSahmiyebandikadrandvazifeh(
         long dayId, long mealId, long yearsId)
    {
        var foods = UOW.FoodPlanDay
            .GetDTO(
                FoodPlanDayListForSahmiyebandiDTO.Selector,
                x =>
                    //x.FoodPlan.OrganId == orgId &&
                    x.FoodPlan.YearsId == yearsId &&
                    x.FoodPlan.IsActive &&
                    x.DayId == dayId &&
                    x.MealId == mealId
            )
            .ToList();

        // اگر برای dropdown می‌خوای تکراری‌ها حذف شود
        foods = foods
            .GroupBy(x => x.FoodId)
            .Select(g => g.First())
            .OrderBy(x => x.FoodTitle)
            .ToList();

        return foods;
    }





}
