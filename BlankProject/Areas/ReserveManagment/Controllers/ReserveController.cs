using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using DTO.User;
using Food.Services;
using BLL;
using BLL.FoodManag.FoodBL;
using BLL.Interface;
using BLL.ReserveManagment;
using Domain.Entities;
using Domain.Entities.FoodManage;
using Domain.Entities.FoodReservation;
using DTO.Entities;
using DTO.Entities.FoodReservation;
using Filters;
using Food.Tickets;
using Microsoft.AspNetCore.Mvc;
using Services.RedisService;
using Services.SessionServices;

namespace Food.Areas.ReserveManagment.Controllers
{
    /// <summary>
    /// مدیریت رزرو غذا - غذا
    /// </summary>
    [Area("ReserveManagment")]
    [UserAuthorize(IsPublic: true)]
    public class ReserveController : Controller
    {
        private const string FaceDirectPrintSessionKey = "FaceDirectPrintIds";
        private readonly IFoodManager _foodManager;
        private readonly IFoodPlanDayManager _foodPlanDayManager;
        private readonly IMealManager _mealManager;
        private readonly IFoodReserveManager _foodReserveManager;
        private readonly IFoodReserveDetailManager _foodReserveDetailManager;
        private readonly IRedisManager _redis;
        private readonly IUnitQuotaManager _unitQuotaManager;
        private readonly IConstantManager _constantManager;
        private readonly ILogger<ReserveController> _logger;
        private readonly FoodBlacklistService _blacklist;
        private readonly ApplicationContext _reservationDb;

        public ReserveController(IFoodPlanDayManager foodPlanDayManager, IMealManager mealManager, IFoodManager foodManager
            , IFoodReserveManager foodReserveManager, IRedisManager redis,
            IFoodReserveDetailManager foodReserveDetailManager,
            IUnitQuotaManager unitQuotaManager,
            IConstantManager constantManager,
            ILogger<ReserveController> logger, FoodBlacklistService blacklist, ApplicationContext reservationDb)
        {
            _foodPlanDayManager = foodPlanDayManager;
            _foodManager = foodManager;
            _mealManager = mealManager;
            _foodReserveManager = foodReserveManager;
            _redis = redis;
            _foodReserveDetailManager = foodReserveDetailManager;
            _unitQuotaManager = unitQuotaManager;
            _constantManager = constantManager;
            _logger = logger;
            _blacklist = blacklist;
            _reservationDb = reservationDb;
        }

        [HttpGet]
        public IActionResult Index(int week = 0, int day = 0, long? targetUserId = null)
        {
            if (week < 0 || week > 1)
                return BadRequest("بازه هفته انتخاب‌شده معتبر نیست.");

            var user = HttpContext.Session.GetUser();
            if (user == null)
                return RedirectToAction("IndexZP", "Authentication", new { area = "" });
            if (targetUserId.HasValue)
            {
                if (!PersonnelReservationAccess.Allowed(_reservationDb, HttpContext))
                    return StatusCode(403, "دسترسی رزرو غذا برای پرسنل را ندارید.");
                user = _reservationDb.Users.AsNoTracking()
                    .Where(x => x.Id == targetUserId.Value && x.IsEnabled && x.IsDeleted == false)
                    .Select(UserSessionDTO.Selector).SingleOrDefault();
                if (user == null) return NotFound("کاربر فعال یافت نشد.");
                ViewBag.TargetUserId = user.Id;
                ViewBag.TargetPersonnelCode = user.PersonCode?.ToString() ?? user.Username;
            }

            if (!targetUserId.HasValue &&
                HttpContext.Session.GetString("VerifiedFaceLogin") == "true" &&
                (HttpContext.Session.GetString("FaceMealInitialVisit") == "1" ||
                 TempData.ContainsKey("FaceMealPrintAfterSave")) &&
                _constantManager.GetFoodTimingPolicy().FaceAutoPrintAfterLogin)
            {
                HttpContext.Session.Remove("FaceMealInitialVisit");
                TempData.Remove("FaceMealPrintAfterSave");
                return RedirectToAction("FaceDirectPrint", "ShowReserve", new { area = "ShowReserveManagment" });
            }

            if (!targetUserId.HasValue &&
                HttpContext.Session.GetString("VerifiedFaceLogin") == "true" &&
                _constantManager.GetFoodTimingPolicy().FaceCurrentMealEnabled)
            {
                var hasCurrent = Food.Areas.ShowReserveManagment.Controllers.ShowReserveController
                    .HasReservationForCurrentMeal(
                        _foodReserveManager, _constantManager, user.Id, out var currentMealCode);
                if (currentMealCode != 0 && !hasCurrent)
                    return RedirectToAction("FaceNoReservation", "ShowReserve",
                        new { area = "ShowReserveManagment" });
            }

            if (!targetUserId.HasValue && HttpContext.Session.GetString("VerifiedFaceLogin") == "true" &&
                _constantManager.GetFoodTimingPolicy().FaceCurrentMealEnabled)
            { week = 0; day = 0; }
            long currentUserId = user.Id;
            var reservationBlocked = !targetUserId.HasValue && _blacklist.IsBlocked(currentUserId);

            // --- محاسبه محدوده زمانی هفته جاری ---
            var now = FoodTimingRules.GetIranNow();
            // محاسبه شروع هفته (فرض: شروع هفته از شنبه)
            int diff = (7 + (now.DayOfWeek - DayOfWeek.Saturday)) % 7;
            DateTime weekStartDate = now.AddDays(-1 * diff + week * 7).Date;
            DateTime weekEndDate = weekStartDate.AddDays(6).Date;
            var isDailyReservation = true;
            var todayCode = diff + 1;
            var selectedDay = week == 0 ? todayCode : 1;
            if (day >= 1 && day <= 7 && (targetUserId.HasValue || weekStartDate.AddDays(day - 1).Date >= now.Date))
                selectedDay = day;
            ViewBag.IsDailyReservation = isDailyReservation;
            ViewBag.ReservationUserName = !string.IsNullOrWhiteSpace(user.FullName) ? user.FullName : user.Username;
            ViewBag.SelectedDay = selectedDay;

            var personalCode =
                user.PersonCode?.ToString() ??
                user.Username;

            var nationalCode =
                user.NationalCode?.ToString();

            var freeReservationEnabled = targetUserId.HasValue ||
                _constantManager.IsFreeFoodReservationEnabled();

            var firstBrowsableWeek = weekStartDate.AddDays(-week * 7);
            var allQuotaSlots = freeReservationEnabled
                ? null
                : _unitQuotaManager.GetReservableSlots(
                    user.PersonId, personalCode, nationalCode, user.OmdOrgId,
                    firstBrowsableWeek, firstBrowsableWeek.AddDays(13)).ToHashSet();

            var reservableSlots = freeReservationEnabled
                ? GetOpenReservableSlots(weekStartDate)
                : allQuotaSlots!.Where(slot =>
                    slot.Date.Date >= weekStartDate && slot.Date.Date <= weekEndDate).ToHashSet();

            // The target identity is resolved only after a live PersonnelReservations permission check.
            // Use an unrestricted policy for this request; never persist it as the system policy.
            var timingPolicy = targetUserId.HasValue
                ? new DTO.Base.FoodTimingPolicyDTO()
                : _constantManager.GetFoodTimingPolicy();
            var faceLogin = HttpContext.Session.GetString("VerifiedFaceLogin") == "true";
            HttpContext.Session.Remove("FaceMealInitialVisit");
            TempData.Remove("FaceMealPrintAfterSave");
            var faceMode = !targetUserId.HasValue && faceLogin && timingPolicy.FaceCurrentMealEnabled;
            var currentMeal = faceMode ? timingPolicy.CurrentMealCode(now.TimeOfDay) : 0;
            if (faceMode)
            {
                week = 0;
                selectedDay = todayCode;
                ViewBag.SelectedDay = selectedDay;
                ViewBag.FaceCurrentMeal = currentMeal;
            }
            var selectedDayDate = weekStartDate.AddDays(selectedDay - 1).Date;
            var selectedDayDeadlineClosed = isDailyReservation &&
                timingPolicy.ReservationDeadlineEnabled &&
                reservableSlots.Any(slot => slot.Date.Date == selectedDayDate &&
                    !FoodTimingRules.CanReserve(timingPolicy, slot.Date, now, out _));
            var slotsBeforeTiming = reservableSlots.Count;
            reservableSlots.RemoveWhere(slot =>
                !FoodTimingRules.CanReserve(
                    timingPolicy, slot.Date, now, out _));
            var slotsAfterTiming = reservableSlots.Count;

            var meals = _mealManager.GetAll().ToList();
            var mealCodes = meals.ToDictionary(x => x.Id, x => x.Code);
            reservableSlots.RemoveWhere(slot =>
                !mealCodes.TryGetValue(slot.MealId, out var code) ||
                !timingPolicy.IsMealVisible(code) ||
                !timingPolicy.IsMealReservable(code));

            // بازه نمایش‌داده‌شده به کاربر هر دو هفته قابل پیمایش را پوشش می‌دهد.
            // فقط روزهایی که اکنون حداقل یک وعده مجاز دارند در بازه لحاظ می‌شوند.
            if (isDailyReservation)
            {
                var otherWeekStart = weekStartDate.AddDays(week == 0 ? 7 : -7);
                var otherWeekEnd = otherWeekStart.AddDays(6);
                var otherSlots = freeReservationEnabled
                    ? GetOpenReservableSlots(otherWeekStart)
                    : allQuotaSlots!.Where(slot =>
                        slot.Date.Date >= otherWeekStart && slot.Date.Date <= otherWeekEnd).ToHashSet();

                var openDates = reservableSlots
                    .Concat(otherSlots.Where(slot =>
                        slot.Date.Date >= now.Date &&
                        FoodTimingRules.CanReserve(timingPolicy, slot.Date, now, out _) &&
                        mealCodes.TryGetValue(slot.MealId, out var code) &&
                        timingPolicy.IsMealVisible(code) &&
                        timingPolicy.IsMealReservable(code)))
                    .Select(slot => slot.Date.Date)
                    .Where(date => date >= now.Date)
                    .ToList();

                ViewBag.ReservationOpenFrom = openDates.Count > 0 ? (DateTime?)openDates.Min() : null;
                ViewBag.ReservationOpenTo = openDates.Count > 0 ? (DateTime?)openDates.Max() : null;
            }

            if (reservationBlocked)
                reservableSlots.Clear();

            ViewBag.FoodPolicy = timingPolicy;
            ViewBag.TodayIranDate = now.Date;
            ViewBag.ReservationDeadlineEnabled = timingPolicy.ReservationDeadlineEnabled;
            ViewBag.SelectedDayDeadlineClosed = selectedDayDeadlineClosed;
            ViewBag.ClosedReservationSlotsCount =
                slotsBeforeTiming - slotsAfterTiming;

            ViewBag.FreeReservationEnabled = freeReservationEnabled;
            ViewBag.WeekOffset = week;
            ViewBag.WeekStartDate = weekStartDate;
            ViewBag.AllowedReservationSlots = reservableSlots
                .Select(x => $"{x.Date:yyyyMMdd}_{x.MealId}")
                .ToHashSet();
            ViewBag.HasReservationQuota = reservableSlots.Count > 0;

            if (reservableSlots.Count == 0)
            {
                ViewBag.QuotaError = reservationBlocked
                    ? "به علت رزروهای دریافت‌نشده، ثبت رزرو جدید غیرفعال است. رزروهای قبلی همچنان قابل مشاهده و چاپ هستند."
                    : selectedDayDeadlineClosed
                    ? null
                    : slotsAfterTiming > 0
                    ? "رزرو وعده‌های این هفته غیرفعال است."
                    : ((timingPolicy.ReservationDeadlineEnabled || timingPolicy.BlockPastDays) &&
                       slotsBeforeTiming > 0)
                    ? "مهلت رزرو روزهای مجاز این هفته به پایان رسیده است."
                    : freeReservationEnabled
                        ? "برای این هفته برنامه غذایی قابل رزرو تعریف نشده است."
                        : "سهمیه‌ای برای شما ثبت نشده است.";
            }

            // --- جستجوی رزرو قبلی کاربر در این هفته ---
            var existingHeaders = _reservationDb.FoodReserves.AsNoTracking()
                .Where(r => r.UserId == currentUserId && r.WeekStartDate == weekStartDate &&
                    r.WeekEndDate == weekEndDate).OrderByDescending(r => r.Id).ToList();
            var existingReserve = existingHeaders.FirstOrDefault();

            FoodReserve existingFoodReserve = null;
            List<FoodReserveDetail> existingReserveDetails = null;

            if (existingReserve != null)
            {
                existingFoodReserve = existingReserve;
                // فرض: متد یا خاصیتی برای گرفتن جزئیات رزرو بر اساس FoodReserveId دارید
                var headerIds = existingHeaders.Select(r => r.Id).ToList();
                existingReserveDetails = _reservationDb.FoodReserveDetails.AsNoTracking()
                    .Where(d => headerIds.Contains(d.FoodReserveId)).ToList()
                    .GroupBy(d => (d.DayId, d.MealId))
                    .Select(g => g.OrderByDescending(d => d.PrintCount > 0 || d.TicketDate.HasValue)
                        .ThenByDescending(d => d.Id).First()).ToList();
            }
            var printPolicy = timingPolicy;
            var dayCodes = ((List<Days>)_foodPlanDayManager.GetAllDay().Model)
                .ToDictionary(x => x.Id, x => x.Code);
            ViewBag.MaxPrintCount = printPolicy.MaxPrintCount;
            ViewBag.UnrestrictedTicketPrint = TicketPrintPrivilege.IsUnrestricted(user);
            ViewBag.PrintableDetailIds = (!isDailyReservation ? new List<FoodReserveDetail>() :
                existingReserveDetails ?? new List<FoodReserveDetail>())
                .Where(d => dayCodes.TryGetValue(d.DayId, out var code) && code >= 1 && code <= 7 &&
                    (TicketPrintPrivilege.IsUnrestricted(user) || d.PrintCount < printPolicy.MaxPrintCount) &&
                    (faceMode
                        ? currentMeal != 0 && weekStartDate.AddDays(code - 1).Date == now.Date &&
                          _mealManager.GetAll().Any(m => m.Id == d.MealId && m.Code == currentMeal)
                        : FoodTimingRules.CanPrint(printPolicy, weekStartDate.AddDays(code - 1), now, out _)))
                .Select(d => d.Id).ToHashSet();
            ViewBag.CancellableDetailIds = (existingReserveDetails ?? new List<FoodReserveDetail>())
                .Where(d => dayCodes.TryGetValue(d.DayId, out var code) && code >= 1 && code <= 7 &&
                    d.PrintCount == 0 && !d.TicketDate.HasValue &&
                    weekStartDate.AddDays(code - 1).Date >= now.Date &&
                    FoodTimingRules.CanReserve(timingPolicy, weekStartDate.AddDays(code - 1), now, out _))
                .Select(d => d.Id).ToHashSet();
            // --------------------------------------

            if (TempData["FaceAlreadyReceived"] as string == "1")
                ViewBag.FaceAlreadyReceived = true;
            if (ViewBag.FaceAlreadyReceived is true)
                ViewBag.FaceAlreadyReceivedMessage = _constantManager.GetFaceAlreadyReceivedTicketMessage();

            var foodRecords = _foodManager.GetAll().ToList();
            var allFoods = foodRecords.Where(x => x.IsDeleted == false).ToList();
            ViewBag.FoodTitles = foodRecords.ToDictionary(x => x.Id, x => x.Title);
            var allFoodPlanDays = _foodPlanDayManager.GetAll().Where(x => x.IsDeleted == false);

            // ... (بقیه منطق ساخت دیکشنری‌های غذاها که قبلا داشتید) ...
            var mainFoodsDict = new Dictionary<(long, long), List<Foods>>();
            var dessertDict = new Dictionary<(long, long), List<Foods>>();
            var sideDishDict = new Dictionary<(long, long), List<Foods>>();

            var grouped = allFoodPlanDays.GroupBy(x => new { x.DayId, x.MealId });

            foreach (var group in grouped)
            {
                var key = (group.Key.DayId, group.Key.MealId);
                // ... (منطق پر کردن دیکشنری‌ها) ...
                mainFoodsDict[key] = group
                    .Where(x => x.Food != null && x.Food.FoodTypesId == 3)
                    .Select(x => x.Food)
                    .Distinct()
                    .ToList();

                dessertDict[key] = group
                    .Where(x => x.FoodDesserId.HasValue)
                    .Select(x => allFoods.FirstOrDefault(f => f.Id == x.FoodDesserId.Value))
                    .Where(x => x != null)
                    .Distinct()
                    .ToList();

                sideDishDict[key] = group
                    .Where(x => x.FoodDorchinId.HasValue)
                    .Select(x => allFoods.FirstOrDefault(f => f.Id == x.FoodDorchinId.Value))
                    .Where(x => x != null)
                    .Distinct()
                    .ToList();
            }

            var model = new FoodPlanReserveDTO
            {
                Days = (List<Days>)_foodPlanDayManager.GetAllDay().Model,
                Meals = meals,
                MainFoods = mainFoodsDict,
                Desserts = dessertDict,
                SideDishes = sideDishDict,

                // تخصیص مقادیر جدید
                ExistingFoodReserve = existingFoodReserve,
                ExistingReserveDetails = existingReserveDetails
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Index(IFormCollection form, int week = 0, int selectedDay = 0, long? targetUserId = null)
        {
            if (week < 0 || week > 1)
                return BadRequest("بازه هفته انتخاب‌شده معتبر نیست.");

            var user = HttpContext.Session.GetUser();
            if (user == null)
                return RedirectToAction("IndexZP", "Authentication", new { area = "" });
            if (targetUserId.HasValue)
            {
                if (!PersonnelReservationAccess.Allowed(_reservationDb, HttpContext))
                    return StatusCode(403, "دسترسی رزرو غذا برای پرسنل را ندارید.");
                user = _reservationDb.Users.AsNoTracking()
                    .Where(x => x.Id == targetUserId.Value && x.IsEnabled && x.IsDeleted == false)
                    .Select(UserSessionDTO.Selector).SingleOrDefault();
                if (user == null) return NotFound("کاربر فعال یافت نشد.");
                ViewBag.TargetUserId = user.Id;
                ViewBag.TargetPersonnelCode = user.PersonCode?.ToString() ?? user.Username;
            }


            long userId = user.Id;
            if (!targetUserId.HasValue && _blacklist.IsBlocked(userId))
                return StatusCode(403, "رزرو جدید به علت رزروهای بدون چاپ ژتون غیرفعال است؛ برای رفع محدودیت به مدیر سامانه مراجعه کنید.");
            var isDailyReservation = true;

            try
            {
                var now = FoodTimingRules.GetIranNow();
                int diff = (7 + (now.DayOfWeek - DayOfWeek.Saturday)) % 7;
                DateTime weekStartDate = now.AddDays(-1 * diff + week * 7).Date;
                DateTime weekEndDate = weekStartDate.AddDays(6).Date;
                if (isDailyReservation && (selectedDay < 1 || selectedDay > 7 ||
                    (!targetUserId.HasValue && weekStartDate.AddDays(selectedDay - 1).Date < now.Date)))
                    return BadRequest("روز انتخاب‌شده برای رزرو معتبر نیست.");

                if (!string.Equals(form["reservationWeekStart"].ToString(),
                    weekStartDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                    StringComparison.Ordinal))
                {
                    TempData["Error"] = "هفته تغییر کرده است؛ تاریخ را دوباره انتخاب و رزرو را ثبت کنید.";
                    return RedirectToAction("Index", new { week = 0, targetUserId });
                }

                var personalCode =
                    user.PersonCode?.ToString() ??
                    user.Username;

                var nationalCode =
                    user.NationalCode?.ToString();

                // وضعیت در هر درخواست ثبت دوباره از دیتابیس خوانده می‌شود.
                // با خاموش شدن رزرو آزاد، امکان دورزدن سهمیه از سمت کلاینت وجود ندارد.
                var freeReservationEnabled = targetUserId.HasValue ||
                    _constantManager.IsFreeFoodReservationEnabled();

                var reservableSlots = freeReservationEnabled
                    ? GetOpenReservableSlots(weekStartDate)
                    : _unitQuotaManager
                        .GetReservableSlots(
                            user.PersonId,
                            personalCode,
                            nationalCode,
                            user.OmdOrgId,
                            weekStartDate,
                            weekEndDate)
                        .ToHashSet();

                // The target identity is resolved only after a live PersonnelReservations permission check.
            // Use an unrestricted policy for this request; never persist it as the system policy.
            var timingPolicy = targetUserId.HasValue
                ? new DTO.Base.FoodTimingPolicyDTO()
                : _constantManager.GetFoodTimingPolicy();
                if (HttpContext.Session.GetString("VerifiedFaceLogin") == "true" && timingPolicy.FaceCurrentMealEnabled)
                {
                    var code = timingPolicy.CurrentMealCode(now.TimeOfDay);
                    if (code == 0 || week != 0 || selectedDay != diff + 1)
                        return BadRequest("در حال حاضر وعده‌ای برای رزرو باز نیست.");
                    var allowedMealIds = _mealManager.GetAll().Where(x => x.Code == code).Select(x => x.Id).ToHashSet();
                    reservableSlots.RemoveWhere(slot => slot.Date.Date != now.Date || !allowedMealIds.Contains(slot.MealId));
                }
                var slotsBeforeTiming = reservableSlots.Count;
                reservableSlots.RemoveWhere(slot =>
                    !FoodTimingRules.CanReserve(
                        timingPolicy, slot.Date, now, out _));
                var slotsAfterTiming = reservableSlots.Count;

                var mealCodes = _mealManager.GetAll().ToDictionary(x => x.Id, x => x.Code);
                reservableSlots.RemoveWhere(slot =>
                    !mealCodes.TryGetValue(slot.MealId, out var code) ||
                    !timingPolicy.IsMealVisible(code) ||
                    !timingPolicy.IsMealReservable(code));

                if (reservableSlots.Count == 0)
                {
                    TempData["Error"] =
                        slotsAfterTiming > 0
                            ? "رزرو وعده‌های این هفته غیرفعال است."
                            : (timingPolicy.ReservationDeadlineEnabled || timingPolicy.BlockPastDays) && slotsBeforeTiming > 0
                            ? "مهلت رزرو روزهای مجاز این هفته پایان یافته است."
                            : freeReservationEnabled
                                ? "برنامه غذایی قابل رزرو یافت نشد."
                                : "سهمیه‌ای برای شما ثبت نشده است و امکان رزرو غذا ندارید.";
                    return RedirectToAction("Index", new { week, day = isDailyReservation ? selectedDay : 0, targetUserId });
                }

                // جستجوی رزرو قبلی برای هفته جاری
                //var existingReserve0 = _foodReserveManager.GetAll()
                //    .FirstOrDefault(r => r.UserId == userId &&
                //                        r.WeekStartDate == weekStartDate &&
                //                        r.WeekEndDate == weekEndDate);

                // ایجاد شی برنامه غذایی
                var plan = new FoodReserveDTO
                {
                    UserId = userId,
                    CreatedAt = DateTime.Now,
                    WeekStartDate = weekStartDate,
                    WeekEndDate = weekEndDate,
                    Details = new List<FoodReserveDetailDTO>()
                };

                // گرفتن روزها و وعده‌ها
                List<Days> days = (List<Days>)_foodPlanDayManager.GetAllDay().Model;
                var meals = _mealManager.GetAll().ToList();
                var plannedFoodItems = _foodPlanDayManager.GetAll()
                    .Where(x => x.IsDeleted == false)
                    .ToList();
                var headerIds = _reservationDb.FoodReserves.AsNoTracking()
                    .Where(x => x.UserId == userId && x.WeekStartDate == weekStartDate &&
                        x.WeekEndDate == weekEndDate).Select(x => x.Id).ToList();
                var existingDetails = _reservationDb.FoodReserveDetails.AsNoTracking()
                    .Where(x => headerIds.Contains(x.FoodReserveId)).ToList()
                    .GroupBy(x => (x.DayId, x.MealId))
                    .Select(g => g.OrderByDescending(x => x.PrintCount > 0 || x.TicketDate.HasValue)
                        .ThenByDescending(x => x.Id).First()).ToList();

                var unauthorizedSelection = false;
                var invalidFoodSelection = false;
                string cutoffViolationMessage = null;

                // فقط روز و وعده‌ای پذیرفته می‌شود که برای کد پرسنلی سهمیه داشته باشد.
                foreach (var day in days)
                {
                    if (isDailyReservation && day.Code != selectedDay)
                    {
                        if (meals.Any(meal =>
                            !string.IsNullOrEmpty(form[$"MainFood_{day.Id}_{meal.Id}"]) ||
                            !string.IsNullOrEmpty(form[$"Dessert_{day.Id}_{meal.Id}"]) ||
                            !string.IsNullOrEmpty(form[$"SideDish_{day.Id}_{meal.Id}"])))
                        {
                            return BadRequest("در نمای روزانه فقط وعده‌های روز انتخاب‌شده قابل ثبت هستند.");
                        }
                        continue;
                    }
                    var dayDate = weekStartDate.AddDays(day.Code - 1).Date;

                    foreach (var meal in meals)
                    {
                        var key = $"{day.Id}_{meal.Id}";

                        var mainFood = form[$"MainFood_{key}"];
                        var dessert = form[$"Dessert_{key}"];
                        var sideDish = form[$"SideDish_{key}"];

                        if (string.IsNullOrEmpty(mainFood) &&
                            string.IsNullOrEmpty(dessert) &&
                            string.IsNullOrEmpty(sideDish))
                            continue;

                        if (!reservableSlots.Contains((dayDate, meal.Id)))
                        {
                            unauthorizedSelection = true;
                            if (!FoodTimingRules.CanReserve(
                                    timingPolicy, dayDate, now, out string cutoffReason))
                            {
                                cutoffViolationMessage ??= cutoffReason;
                            }
                            continue;
                        }

                        long.TryParse(mainFood, out var mainFoodId);
                        long.TryParse(dessert, out var dessertId);
                        long.TryParse(sideDish, out var sideDishId);

                        var canChooseDessert = timingPolicy.DessertVisible && timingPolicy.DessertReservable;
                        var canChooseSide = timingPolicy.SideDishVisible && timingPolicy.SideDishReservable;
                        if ((!canChooseDessert && !string.IsNullOrEmpty(dessert)) ||
                            (!canChooseSide && !string.IsNullOrEmpty(sideDish)))
                        {
                            invalidFoodSelection = true;
                            continue;
                        }

                        var oldDetail = existingDetails.FirstOrDefault(x =>
                            x.DayId == day.Id && x.MealId == meal.Id);
                        if (!canChooseDessert)
                            dessertId = oldDetail?.DessertId ?? 0;
                        if (!canChooseSide)
                            sideDishId = oldDetail?.SideDishId ?? 0;

                        // شناسه غذاها باید از برنامه ثبت‌شده همین روز و وعده باشند.
                        // این کنترل در هر دو حالت آزاد و سهمیه‌ای الزامی است.
                        var dayId = Convert.ToInt64(day.Id);
                        var mealId = Convert.ToInt64(meal.Id);
                        var plannedForMeal = plannedFoodItems
                            .Where(x => x.DayId == dayId && x.MealId == mealId)
                            .ToList();

                        if (mainFoodId <= 0 ||
                            !plannedForMeal.Any(x => x.FoodId == mainFoodId) ||
                            (canChooseDessert && dessertId > 0 &&
                             !plannedForMeal.Any(x => x.FoodDesserId == dessertId)) ||
                            (canChooseSide && sideDishId > 0 &&
                             !plannedForMeal.Any(x => x.FoodDorchinId == sideDishId)))
                        {
                            invalidFoodSelection = true;
                            continue;
                        }

                        plan.Details.Add(new FoodReserveDetailDTO
                        {
                            DayId = day.Id,
                            MealId = meal.Id,
                            MainFoodId = mainFoodId != 0 ? mainFoodId : (long?)null,
                            DessertId = dessertId != 0 ? dessertId : (long?)null,
                            SideDishId = sideDishId != 0 ? sideDishId : (long?)null
                        });
                    }
                }

                if (unauthorizedSelection)
                {
                    TempData["Error"] = cutoffViolationMessage ??
                        (freeReservationEnabled
                            ? "فقط روزها و وعده‌های موجود در برنامه غذایی قابل رزرو هستند."
                            : "امکان ثبت غذا برای روز یا وعده‌ای که سهمیه ندارید وجود ندارد.");
                    return RedirectToAction("Index", new { week, day = isDailyReservation ? selectedDay : 0, targetUserId });
                }

                if (invalidFoodSelection)
                {
                    TempData["Error"] =
                        "غذا، دسر یا دورچین انتخاب‌شده با برنامه غذایی این روز و وعده مطابقت ندارد.";
                    return RedirectToAction("Index", new { week, day = isDailyReservation ? selectedDay : 0, targetUserId });
                }

                // فقط روز و وعده‌های واقعاً مجاز در این درخواست تغییر می‌کنند.
                // بقیه رکوردها (مهلت‌گذشته، بدون سهمیه یا برنامه قبلی)
                // همان شماره ژتون را حفظ می‌کنند.
                Dictionary<int, long> dayCodes = days
                    .ToDictionary(x => x.Code, x => x.Id);

                var editableSlots = new HashSet<(long DayId, long MealId)>();
                foreach (var slot in reservableSlots)
                {
                    var dayCode = (int)(slot.Date.Date - weekStartDate).TotalDays + 1;
                    if (isDailyReservation && dayCode != selectedDay) continue;
                    if (dayCodes.TryGetValue(dayCode, out long dayId))
                    {
                        editableSlots.Add((dayId, slot.MealId));
                    }
                }

                var result = _foodReserveManager.SaveWeeklyReservation(
                    plan, editableSlots);

                if (result.Status)
                {
                    TempData["Success"] = targetUserId.HasValue
                        ? $"رزرو غذا برای {user.FullName} ثبت شد." : "برنامه غذایی با موفقیت ثبت شد.";
                    if (targetUserId.HasValue)
                        _logger.LogInformation("Personnel reservation saved. ActorId: {ActorId}, TargetUserId: {TargetUserId}, WeekStart: {WeekStart}, Day: {Day}",
                            HttpContext.Session.GetUser().Id, user.Id, weekStartDate, selectedDay);
                    try
                    {
                        if (!targetUserId.HasValue) await _redis.db.RefreshUserSession(user.Id, 1, 3);
                    }
                    catch (Exception redisException)
                    {
                        // رزرو در DB ثبت شده و خطای تمدید Redis نباید
                        // به اشتباه به‌عنوان خطای ثبت غذا نمایش داده شود.
                        _logger.LogWarning(redisException,
                            "خطا در تمدید نشست Redis پس از ثبت رزرو غذا. UserId: {UserId}",
                            user.Id);
                    }

                    if (!targetUserId.HasValue &&
                        HttpContext.Session.GetString("VerifiedFaceLogin") == "true" &&
                        timingPolicy.FaceCurrentMealEnabled &&
                        timingPolicy.FaceAutoPrintAfterLogin)
                        return RedirectToAction("FaceDirectPrint", "ShowReserve", new { area = "ShowReserveManagment" });

                    return RedirectToAction("Index", new { week, day = isDailyReservation ? selectedDay : 0, targetUserId });
                }
                else
                {
                    TempData["Error"] = "خطا در ثبت برنامه غذایی: " + result.Message;
                    return RedirectToAction("Index", new { week, day = isDailyReservation ? selectedDay : 0, targetUserId });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "خطای ثبت برنامه غذایی هفتگی. UserId: {UserId}", userId);
                TempData["Error"] =
                    "خطا در ثبت برنامه غذایی رخ داد. لطفاً دوباره تلاش کنید یا با پشتیبانی تماس بگیرید.";
                return RedirectToAction("Index", new { week, day = isDailyReservation ? selectedDay : 0, targetUserId });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CancelReservation(int week, int selectedDay, long? mealId = null, string reservationWeekStart = null)
        {
            var user = HttpContext.Session.GetUser();
            if (user == null)
                return RedirectToAction("IndexZP", "Authentication", new { area = "" });

            if (week < 0 || week > 1 || selectedDay < 1 || selectedDay > 7 ||
                (mealId.HasValue && mealId.Value <= 0))
                return BadRequest("روز یا وعده انتخاب‌شده معتبر نیست.");

            var now = FoodTimingRules.GetIranNow();
            var daysFromSaturday = (7 + (now.DayOfWeek - DayOfWeek.Saturday)) % 7;
            var weekStartDate = now.AddDays(-daysFromSaturday + week * 7).Date;
            if (!string.Equals(reservationWeekStart,
                weekStartDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
            {
                TempData["Error"] = "هفته تغییر کرده است؛ تاریخ لغو را دوباره انتخاب کنید.";
                return RedirectToAction("Index");
            }
            var mealDate = weekStartDate.AddDays(selectedDay - 1).Date;
            if (mealDate < now.Date)
            {
                TempData["Error"] = "رزرو روزهای گذشته قابل لغو نیست.";
                return RedirectToAction("Index", new { week, day = selectedDay });
            }

            var policy = _constantManager.GetFoodTimingPolicy();
            if (!FoodTimingRules.CanReserve(policy, mealDate, now, out var reason))
            {
                TempData["Error"] = reason ?? "مهلت لغو رزرو این روز به پایان رسیده است.";
                return RedirectToAction("Index", new { week, day = selectedDay });
            }

            if (mealId.HasValue && !_mealManager.GetAll().Any(x => x.Id == mealId.Value))
                return BadRequest("وعده انتخاب‌شده در سامانه معتبر نیست.");

            var day = ((List<Days>)_foodPlanDayManager.GetAllDay().Model)
                .FirstOrDefault(x => x.Code == selectedDay);
            if (day == null)
                return BadRequest("روز انتخاب‌شده در برنامه غذایی تعریف نشده است.");

            var result = _foodReserveManager.CancelReservation(user.Id, weekStartDate, day.Id, mealId);
            TempData[result.Status ? "Success" : "Error"] = result.Message;
            return RedirectToAction("Index", new { week, day = selectedDay });
        }

        /// <summary>
        /// روزها و وعده‌های دارای برنامه غذایی برای حالت رزرو آزاد.
        /// از تعریف برنامه غذا استفاده می‌شود؛ این حالت به معنای
        /// مجاز شدن وعده یا غذای تعریف‌نشده نیست.
        /// </summary>
        private HashSet<(DateTime Date, long MealId)> GetOpenReservableSlots(
            DateTime weekStartDate)
        {
            List<Days> days = (List<Days>)_foodPlanDayManager.GetAllDay().Model;
            var plannedPairs = _foodPlanDayManager.GetAll()
                .Where(x => x.IsDeleted == false)
                .Select(x => (x.DayId, x.MealId))
                .ToHashSet();

            var mealIds = _mealManager.GetAll()
                .Select(x => x.Id)
                .ToHashSet();

            var slots = new HashSet<(DateTime Date, long MealId)>();
            foreach (var day in days)
            {
                var dayCode = Convert.ToInt32(day.Code);
                var dayId = Convert.ToInt64(day.Id);
                if (dayCode < 1 || dayCode > 7)
                    continue;

                var date = weekStartDate.AddDays(dayCode - 1).Date;
                foreach (var mealId in mealIds)
                {
                    if (plannedPairs.Contains((dayId, mealId)))
                        slots.Add((date, mealId));
                }
            }

            return slots;
        }

    }
}
