using BLL;
using BLL.ReserveManagment;
using BLL.Interface;
using DTO.User;
using DTO.Entities.FoodReservation;
using Domain.Constants;
using Filters;
using Food.Tickets;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Services.RedisService;
using Services.SessionServices;

namespace Food.Areas.ShowReserveManagment.Controllers
{
    /// <summary>
    /// مدیریت رزرو غذا - غذا
    /// </summary>
    [Area("ShowReserveManagment")]
    [UserAuthorize(IsPublic: true)]
    public class ShowReserveController : Controller
    {
        private const string FaceDirectPrintSessionKey = "FaceDirectPrintIds";
        private const string FaceClientPrintPendingKey = "FaceClientPrintPendingIds";
        private const string FaceClientPrintResultKey = "FaceClientPrintResultIds";
        private readonly IFoodReserveManager _foodReserveManager;
        private readonly IMealManager _mealManager;
        private readonly IRedisManager _redis;
        private readonly ILogger<ShowReserveController> _logger;
        private readonly IConstantManager _constantManager;
        private readonly IUnitQuotaManager _unitQuotaManager;


        public ShowReserveController(
            IFoodReserveManager foodReserveManager,
            IMealManager mealManager,
            IRedisManager redis,
            ILogger<ShowReserveController> logger,
            IConstantManager constantManager,
            IUnitQuotaManager unitQuotaManager)
        {
            _foodReserveManager = foodReserveManager;
            _mealManager = mealManager;
            _redis = redis;
            _logger = logger;
            _constantManager = constantManager;
            _unitQuotaManager = unitQuotaManager;
        }


        /// <summary>
        /// در حالت سهمیه‌ای، برای هر ژتون تاریخ و شناسه وعده کنترل می‌شود.
        /// این کنترل هم برای چاپ سرور و هم برای چاپ مرورگر استفاده می‌شود.
        /// </summary>
        private HashSet<long> GetPrintableIds(
            UserSessionDTO user,
            IReadOnlyCollection<WeeklyFoodReserveDTO> reservations)
        {
            if (reservations == null || reservations.Count == 0)
                return new HashSet<long>();

            var timingPolicy = _constantManager.GetFoodTimingPolicy();
            var nowIran = FoodTimingRules.GetIranNow();
            var faceMode = HttpContext.Session.GetString("VerifiedFaceLogin") == "true" &&
                timingPolicy.FaceCurrentMealEnabled;
            var currentCode = faceMode ? timingPolicy.CurrentMealCode(nowIran.TimeOfDay) : 0;
            var currentMealIds = faceMode
                ? _mealManager.GetAll().Where(x => x.Code == currentCode).Select(x => x.Id).ToHashSet()
                : null;

            // سیاست زمانی همیشه مستقل از آزاد یا سهمیه‌ای بودن غذا اعمال می‌شود.
            var timeEligible = reservations
                .Where(x => (faceMode
                    ? currentCode != 0 && x.Date.Date == nowIran.Date && currentMealIds!.Contains(x.MealId)
                    : FoodTimingRules.CanPrint(timingPolicy, x.Date, nowIran, out _)) &&
                    (TicketPrintPrivilege.IsUnrestricted(user) || x.PrintCount < timingPolicy.MaxPrintCount))
                .ToList();

            if (timeEligible.Count == 0)
                return new HashSet<long>();

            if (_constantManager.IsFreeFoodReservationEnabled())
                return timeEligible
                    .Select(x => x.FoodReserveDetaileId)
                    .ToHashSet();

            var first = timeEligible.Min(x => x.Date).Date;
            var last = timeEligible.Max(x => x.Date).Date;
            var personCode = user.PersonCode?.ToString() ?? user.Username;
            var nationalCode = user.NationalCode?.ToString();
            var allowed = _unitQuotaManager.GetReservableSlots(
                user.PersonId, personCode, nationalCode, user.OmdOrgId,
                first, last).ToHashSet();

            return timeEligible
                .Where(x => allowed.Contains((x.Date.Date, x.MealId)))
                .Select(x => x.FoodReserveDetaileId)
                .ToHashSet();
        }

        public async Task<IActionResult> Index0()
        {
            var user = HttpContext.Session.GetUser();
            //await _foodReserveManager.PrintFoodReserveAsync(user.Id);

            if (user == null)
                return RedirectToAction("Login", "FaceAuth");

            if (!FoodInvoiceAccess.CanViewPage(user))
                return StatusCode(StatusCodes.Status403Forbidden, "دسترسی به صفحهٔ پرینت فاکتور برای نقش شما فعال نیست.");

            var weeklyMeals = await _foodReserveManager.GetWeeklyFoodReserve(user.Id);
            return View(weeklyMeals);
        }

        public async Task<IActionResult> Index()
        {
            var user = HttpContext.Session.GetUser();
            if (user == null)
                return RedirectToAction("Login", "FaceAuth");

            if (!FoodInvoiceAccess.CanViewPage(user))
                return StatusCode(StatusCodes.Status403Forbidden, "دسترسی به صفحهٔ پرینت فاکتور برای نقش شما فعال نیست.");

            var weeklyMeals = await _foodReserveManager.GetWeeklyFoodReserve(user.Id);
            var canPrintTicket = HttpContext.Session.GetString("VerifiedFaceLogin") == "true" ||
                TicketPrintPrivilege.IsUnrestricted(user);
            ViewBag.AllowedPrintIds = canPrintTicket ? GetPrintableIds(user, weeklyMeals) : new HashSet<long>();
            ViewBag.CanPrintTicket = canPrintTicket;
            var timingPolicy = _constantManager.GetFoodTimingPolicy();
            ViewBag.PrintRestrictionEnabled = timingPolicy.PrintTimeEnabled;
            ViewBag.PrintStartTime = timingPolicy.PrintStartTime;
            ViewBag.MaxPrintCount = timingPolicy.MaxPrintCount;
            ViewBag.UnrestrictedTicketPrint = TicketPrintPrivilege.IsUnrestricted(user);
            ViewBag.IranToday = FoodTimingRules.GetIranNow().ToString("yyyy-MM-dd");

            // نبودن Redis نباید دسترسی کاربر به رسید رزرو و چاپ را قطع کند.
            try
            {
                await _redis.db.RefreshUserSession(user.Id, /*DeviceId*/ 1, 3);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "تمدید نشست Redis هنگام نمایش ژتون ناموفق بود. UserId: {UserId}",
                    user.Id);
            }

            return View(weeklyMeals);
        }


        /// <summary>
        /// رسیدهای رزرو متعلق به کاربر جاری را برای چاپ در مرورگر آماده می‌کند.
        /// از این مسیر، چاپگر رایانه کاربر (نه چاپگر نصب‌شده روی سرور) استفاده می‌شود.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
        public async Task<IActionResult> PrintPreview(string foodReserveDetaileIds)
        {
            var stage = "بررسی نشست و مجوز چاپ";
            try
            {
                var user = HttpContext.Session.GetUser();
                if (user == null)
                    return Unauthorized("نشست کاربری منقضی شده است.");
                var faceLogin = HttpContext.Session.GetString("VerifiedFaceLogin") == "true";
                var unrestrictedTicketPrint = TicketPrintPrivilege.IsUnrestricted(user);
                if (!faceLogin && !unrestrictedTicketPrint)
                    return StatusCode(StatusCodes.Status403Forbidden, "چاپ ژتون فقط پس از ورود با چهره مجاز است.");

                var facePolicy = _constantManager.GetFoodTimingPolicy();

                var ids = (foodReserveDetaileIds ?? string.Empty)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(value => long.TryParse(value, out var id) ? id : 0)
                    .Where(id => id > 0)
                    .Distinct()
                    .ToHashSet();

                if (ids.Count == 0 || ids.Count > 30)
                    return BadRequest("شناسه ژتون‌های انتخاب‌شده معتبر نیست.");

                // داده‌ها فقط از رزروهای همین کاربر خوانده می‌شوند؛
                // شناسه‌های ارسالی مرورگر به تنهایی مجوز چاپ ایجاد نمی‌کنند.
                stage = "خواندن رزرو از بانک اطلاعاتی";
                var userReservations =
                    await _foodReserveManager.GetFoodReservesForPrint(user.Id, ids);

                var printableItems = userReservations
                    .Where(item => ids.Contains(item.FoodReserveDetaileId))
                    .OrderBy(item => item.Date)
                    .ThenBy(item => item.MealTitle)
                    .ToList();

                if (printableItems.Count == 0 ||
                    printableItems.Count != ids.Count)
                {
                    _logger.LogWarning(
                        "درخواست چاپ مرورگری با شناسه نامعتبر یا متعلق به کاربر دیگر. UserId: {UserId}, Ids: {Ids}",
                        user.Id,
                        string.Join(",", ids));
                    return NotFound("ژتون‌های انتخاب‌شده برای این کاربر یافت نشد.");
                }

                var maxPrintCount = unrestrictedTicketPrint ? int.MaxValue : facePolicy.MaxPrintCount;
                if (!unrestrictedTicketPrint && printableItems.Any(x => x.PrintCount >= maxPrintCount))
                    return StatusCode(StatusCodes.Status409Conflict,
                        $"سقف {maxPrintCount} نوبت چاپ برای این ژتون پر شده است.");

                var permittedIds = GetPrintableIds(user, printableItems);
                if (!ids.IsSubsetOf(permittedIds))
                {
                    var policy = _constantManager.GetFoodTimingPolicy();
                    var nowIran = FoodTimingRules.GetIranNow();
                    var timingError = printableItems
                        .Select(item =>
                        {
                            FoodTimingRules.CanPrint(policy, item.Date, nowIran, out var message);
                            return message;
                        })
                        .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message));

                    _logger.LogWarning(
                        "چاپ مرورگری بدون سهمیه یا خارج از ساعت مجاز رد شد. UserId: {UserId}, Ids: {Ids}",
                        user.Id, string.Join(",", ids));
                    return StatusCode(StatusCodes.Status403Forbidden,
                        timingError ?? "برای چاپ این ژتون سهمیه فعال ندارید.");
                }

                stage = "ثبت شمارنده و شمارهٔ ژتون";
                var printAttempt = _foodReserveManager.RecordPrintAttempt(
                    ids, user.Id, maxPrintCount);
                if (!printAttempt.Status)
                    return StatusCode(StatusCodes.Status409Conflict, printAttempt.Message);

                if (printAttempt.Model is not Dictionary<long, int> printCounts || ids.Any(id => !printCounts.ContainsKey(id)))
                    throw new InvalidOperationException("Print counter result is incomplete.");
                // بعد از تخصیص شماره، رسید را دوباره می‌خوانیم تا شماره دائمی ژتون نمایش داده شود.
                stage = "خواندن شمارهٔ نهایی ژتون";
                var numberedItems = await _foodReserveManager.GetFoodReservesForPrint(user.Id, ids);
                var numberedById = numberedItems.ToDictionary(x => x.FoodReserveDetaileId);
                foreach (var item in printableItems)
                {
                    item.PrintCount = printCounts![item.FoodReserveDetaileId];
                    item.TicketNumber = numberedById[item.FoodReserveDetaileId].TicketNumber;
                }

                ViewBag.PrintUserName = user.FullName;
                var qrPolicy = _constantManager.GetFoodTimingPolicy();
                ViewBag.DeliveryQrImages = qrPolicy.QrForPersonalTickets
                    ? _foodReserveManager.GetLegacyDeliveryQrImages(
                        ids, user.Id,
                        $"{Request.Scheme}://{Request.Host}{Request.PathBase}")
                    : new Dictionary<long, string>();
                ViewBag.FaceLoginLogoutAfterPrint = true;
                ViewBag.FaceLoginLogoutDelaySeconds =
                    Math.Clamp(facePolicy.FaceLogoutDelaySeconds, 0, 300);
                _logger.LogInformation(
                    "پیش‌نمایش چاپ ژتون در مرورگر ایجاد شد. UserId: {UserId}, DetailIds: {DetailIds}",
                    user.Id,
                    string.Join(",", ids));

                stage = "ساخت قالب چاپ ژتون";
                var engine = HttpContext.RequestServices.GetRequiredService<IRazorViewEngine>();
                var view = engine.FindView(ControllerContext, "PrintPreview", isMainPage: false);
                if (!view.Success) throw new InvalidOperationException("PrintPreview view was not found.");
                ViewData.Model = printableItems;
                using var writer = new System.IO.StringWriter();
                var viewContext = new ViewContext(ControllerContext, view.View, ViewData, TempData,
                    writer, new HtmlHelperOptions());
                await view.View.RenderAsync(viewContext);
                return Content(writer.ToString(), "text/html; charset=utf-8");
            }
            catch (Exception ex)
            {
                var trackingId = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
                _logger.LogError(ex,
                    "Ticket print preparation failed. TrackingId: {TrackingId}, Stage: {Stage}, UserId: {UserId}, Path: {Path}",
                    trackingId, stage, HttpContext.Session.GetUser()?.Id, Request.Path.Value);
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    status = false,
                    message = $"آماده‌سازی ژتون در مرحلهٔ «{stage}» انجام نشد. شناسهٔ پیگیری: {trackingId}. جزئیات در گزارش خطاها ثبت شد."
                });
            }
        }

        /// <summary>
        /// آماده‌سازی چاپ خودکار ژتون ورود با چهره روی چاپگر همین دستگاه.
        /// سرور فقط مجوز و شمارهٔ ژتون را ثبت می‌کند؛ چاپ با window.print مرورگر کلاینت انجام می‌شود.
        /// </summary>
        [HttpGet]
        [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
        public async Task<IActionResult> FaceDirectPrint()
        {
            if (HttpContext.Session.GetString("VerifiedFaceLogin") != "true")
                return RedirectToAction("Index", "Reserve", new { area = "ReserveManagment" });

            var user = HttpContext.Session.GetUser();
            if (user == null)
                return RedirectToAction("IndexZP", "Authentication", new { area = "" });

            var pendingIds = ReadIdSet(HttpContext.Session.GetString(FaceClientPrintPendingKey));
            HashSet<long> ids;
            var alreadyRecorded = pendingIds.Count > 0;
            if (alreadyRecorded)
            {
                ids = pendingIds;
            }
            else
            {
                var rawIds = HttpContext.Session.GetString(FaceDirectPrintSessionKey);
                HttpContext.Session.Remove(FaceDirectPrintSessionKey);
                HttpContext.Session.Remove("FaceMealInitialVisit");
                ids = ReadIdSet(rawIds);
                if (ids.Count == 0)
                {
                    var resolved = ResolveFaceAutoPrint(user);
                    if (resolved.AlreadyReceived)
                        return ReceivedTicketView();
                    if (resolved.Ids.Count == 0)
                    {
                        if (!HasReservationForCurrentMeal(
                                _foodReserveManager, _constantManager, user.Id, out var mealCode) &&
                            mealCode != 0)
                            return NoCurrentMealReservationView();
                        return RedirectToAction("Index", "Reserve", new { area = "ReserveManagment" });
                    }
                    ids = resolved.Ids;
                }
            }

            var reservations = await _foodReserveManager.GetFoodReservesForPrint(user.Id, ids);
            var printableItems = reservations
                .Where(item => ids.Contains(item.FoodReserveDetaileId))
                .OrderBy(item => item.Date)
                .ThenBy(item => item.MealTitle)
                .ToList();
            if (printableItems.Count != ids.Count)
            {
                TempData["Error"] = "ژتون این وعده برای چاپ پیدا نشد.";
                return RedirectToAction("Index", "Reserve", new { area = "ReserveManagment" });
            }

            var policy = _constantManager.GetFoodTimingPolicy();
            var maxPrintCount = TicketPrintPrivilege.IsUnrestricted(user) ? int.MaxValue : policy.MaxPrintCount;
            if (!alreadyRecorded)
            {
                // هم‌تراز با سقف چاپ عادی: فقط وقتی همهٔ ژتون‌ها به سقف رسیده‌اند «قبلاً دریافت شده» است.
                if (!TicketPrintPrivilege.IsUnrestricted(user) &&
                    printableItems.All(item => item.PrintCount >= maxPrintCount))
                    return ReceivedTicketView();

                var permittedIds = GetPrintableIds(user, printableItems);
                if (!ids.IsSubsetOf(permittedIds))
                {
                    TempData["Error"] = "چاپ این ژتون اکنون مجاز نیست.";
                    return RedirectToAction("Index", "Reserve", new { area = "ReserveManagment" });
                }
                var printAttempt = _foodReserveManager.RecordPrintAttempt(ids, user.Id, maxPrintCount);
                if (!printAttempt.Status || printAttempt.Model is not Dictionary<long, int> printCounts ||
                    ids.Any(id => !printCounts.ContainsKey(id)))
                {
                    TempData["Error"] = printAttempt.Message ?? "آماده‌سازی ژتون انجام نشد.";
                    return RedirectToAction("Index", "Reserve", new { area = "ReserveManagment" });
                }

                var numberedItems = await _foodReserveManager.GetFoodReservesForPrint(user.Id, ids);
                var numberedById = numberedItems.ToDictionary(x => x.FoodReserveDetaileId);
                foreach (var item in printableItems)
                {
                    item.PrintCount = printCounts[item.FoodReserveDetaileId];
                    item.TicketNumber = numberedById[item.FoodReserveDetaileId].TicketNumber;
                }

                var idText = string.Join(",", ids);
                HttpContext.Session.SetString(FaceClientPrintPendingKey, idText);
                HttpContext.Session.SetString(FaceClientPrintResultKey, idText);
            }

            ViewBag.PrintUserName = user.FullName;
            ViewBag.FaceLoginLogoutAfterPrint = false;
            ViewBag.FaceLoginLogoutDelaySeconds = 0;
            var siteBase = $"{Request.Scheme}://{Request.Host}{Request.PathBase}";
            ViewBag.DeliveryQrImages = policy.QrForPersonalTickets
                ? _foodReserveManager.GetLegacyDeliveryQrImages(ids, user.Id, siteBase)
                : new Dictionary<long, string>();

            string printHtml;
            try
            {
                printHtml = await RenderPrintPreviewHtmlAsync(printableItems);
            }
            catch (Exception ex)
            {
                var trackingId = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
                _logger.LogError(ex,
                    "Face client print HTML failed. TrackingId: {TrackingId}, UserId: {UserId}",
                    trackingId, user.Id);
                TempData["Error"] = $"آماده‌سازی ژتون برای چاپ انجام نشد. شناسهٔ پیگیری: {trackingId}.";
                return RedirectToAction("Index", "Reserve", new { area = "ReserveManagment" });
            }

            _logger.LogInformation(
                "ژتون ورود چهره برای چاپ روی چاپگر همین دستگاه آماده شد. UserId: {UserId}, DetailIds: {DetailIds}",
                user.Id, string.Join(",", ids));

            ViewBag.PrintHtml = printHtml;
            ViewBag.NextUrl = Url.Action(nameof(FacePrintFinished), "ShowReserve", new { area = "ShowReserveManagment" });
            return View("FaceClientPrint");
        }

        /// <summary>
        /// پس از چاپ مرورگر کیوسک، همان مودال نمایش ژتون یا خروج را ادامه می‌دهد.
        /// </summary>
        [HttpGet]
        [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
        public async Task<IActionResult> FacePrintFinished()
        {
            if (HttpContext.Session.GetString("VerifiedFaceLogin") != "true")
                return RedirectToAction("Index", "Reserve", new { area = "ReserveManagment" });

            var user = HttpContext.Session.GetUser();
            if (user == null)
                return RedirectToAction("IndexZP", "Authentication", new { area = "" });

            HttpContext.Session.Remove(FaceClientPrintPendingKey);
            var ids = ReadIdSet(HttpContext.Session.GetString(FaceClientPrintResultKey));
            if (ids.Count == 0)
                return RedirectToAction("Index", "Reserve", new { area = "ReserveManagment" });

            var policy = _constantManager.GetFoodTimingPolicy();
            var previewSeconds = Math.Clamp(policy.FaceLogoutDelaySeconds, 0, 300);
            if (policy.ShowPrintPreviewModal && previewSeconds > 0)
            {
                var numberedItems = await _foodReserveManager.GetFoodReservesForPrint(user.Id, ids);
                ViewBag.PrintUserName = user.FullName;
                ViewBag.PreviewSeconds = previewSeconds;
                ViewBag.LogoutUrl = Url.Action("Logout", "Authentication", new { area = "" });
                var siteBase = $"{Request.Scheme}://{Request.Host}{Request.PathBase}";
                ViewBag.DeliveryQrImages = policy.QrForPersonalTickets
                    ? ids.ToDictionary(
                        id => id,
                        id => _foodReserveManager.GetPersonalTicketQrImage(id, user.Id, siteBase))
                    : new Dictionary<long, string>();
                return View("FaceDirectPrint", numberedItems
                    .OrderBy(item => item.Date)
                    .ThenBy(item => item.MealTitle)
                    .ToList());
            }

            HttpContext.Session.Remove(FaceClientPrintResultKey);
            if (policy.LogoutFaceUserAfterPrint || policy.ShowPrintPreviewModal)
                return RedirectToAction("Logout", "Authentication", new { area = "" });
            return RedirectToAction("Index", "Reserve", new { area = "ReserveManagment" });
        }

        private static HashSet<long> ReadIdSet(string? raw) =>
            (raw ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(value => long.TryParse(value, out var id) ? id : 0)
                .Where(id => id > 0)
                .Distinct()
                .ToHashSet();

        private async Task<string> RenderPrintPreviewHtmlAsync(List<WeeklyFoodReserveDTO> items)
        {
            var engine = HttpContext.RequestServices.GetRequiredService<IRazorViewEngine>();
            var view = engine.FindView(ControllerContext, "PrintPreview", isMainPage: false);
            if (!view.Success)
                throw new InvalidOperationException("PrintPreview view was not found.");

            ViewData.Model = items;
            using var writer = new System.IO.StringWriter();
            var viewContext = new ViewContext(ControllerContext, view.View, ViewData, TempData,
                writer, new HtmlHelperOptions());
            await view.View.RenderAsync(viewContext);
            return writer.ToString();
        }

        private (HashSet<long> Ids, bool AlreadyReceived) ResolveFaceAutoPrint(UserSessionDTO user)
        {
            var policy = _constantManager.GetFoodTimingPolicy();
            if (!policy.FaceAutoPrintAfterLogin)
                return (new HashSet<long>(), false);

            var now = FoodTimingRules.GetIranNow();
            var mealCode = policy.CurrentMealCode(now.TimeOfDay);
            if (mealCode == 0)
                return (new HashSet<long>(), false);

            var daysFromSaturday = (7 + (now.DayOfWeek - DayOfWeek.Saturday)) % 7;
            var todayCode = daysFromSaturday + 1;
            var weekStart = now.Date.AddDays(-daysFromSaturday);
            var details = _foodReserveManager.GetFoodReserveDetail(user.Id)
                .Where(detail => detail.Day != null && detail.Meal != null &&
                    detail.Day.Code == todayCode && detail.Meal.Code == mealCode)
                .ToList();
            if (details.Count == 0)
                return (new HashSet<long>(), false);

            var reservations = details.Select(detail => new WeeklyFoodReserveDTO
            {
                FoodReserveDetaileId = detail.Id,
                PrintCount = detail.PrintCount,
                MealId = detail.MealId,
                Date = weekStart.AddDays(detail.Day.Code - 1)
            }).ToList();
            var permitted = GetPrintableIds(user, reservations);
            // هم‌تراز با MaxPrintCount: هر ژتونی که هنوز زیر سقف و در بازهٔ مجاز چاپ باشد.
            var printable = details
                .Where(detail => permitted.Contains(detail.Id))
                .Select(detail => detail.Id)
                .ToHashSet();
            if (printable.Count > 0)
                return (printable, false);

            var maxPrintCount = TicketPrintPrivilege.IsUnrestricted(user) ? int.MaxValue : policy.MaxPrintCount;
            var exhausted = details.Count(detail => detail.PrintCount >= maxPrintCount);
            return (new HashSet<long>(), exhausted == details.Count);
        }

        private IActionResult ReceivedTicketView()
        {
            var policy = _constantManager.GetFoodTimingPolicy();
            var user = HttpContext.Session.GetUser();
            ViewBag.Message = _constantManager.GetFaceAlreadyReceivedTicketMessage();
            ViewBag.PersonName = user?.FullName;
            ViewBag.PersonCode = user?.PersonCode?.ToString() ?? user?.Username;
            ViewBag.PreviewSeconds = Math.Clamp(policy.FaceLogoutDelaySeconds, 0, 300);
            ViewBag.LogoutUrl = Url.Action("Logout", "Authentication", new { area = "" });
            return View("FaceAlreadyReceived");
        }

        /// <summary>
        /// ورود با چهره وقتی برای وعده جاری رزروی نیست — فقط مودال، بدون صفحه رزرو.
        /// </summary>
        [HttpGet]
        public IActionResult FaceNoReservation()
        {
            if (HttpContext.Session.GetString("VerifiedFaceLogin") != "true")
                return RedirectToAction("Index", "Reserve", new { area = "ReserveManagment" });

            var user = HttpContext.Session.GetUser();
            if (user == null)
                return RedirectToAction("IndexZP", "Authentication", new { area = "" });

            return NoCurrentMealReservationView();
        }

        private IActionResult NoCurrentMealReservationView()
        {
            HttpContext.Session.Remove("FaceMealInitialVisit");
            HttpContext.Session.Remove(FaceDirectPrintSessionKey);
            HttpContext.Session.Remove(FaceClientPrintPendingKey);
            HttpContext.Session.Remove(FaceClientPrintResultKey);
            var policy = _constantManager.GetFoodTimingPolicy();
            var user = HttpContext.Session.GetUser();
            ViewBag.Message = _constantManager.GetFaceNoCurrentMealReservationMessage();
            ViewBag.PersonName = user?.FullName;
            ViewBag.PersonCode = user?.PersonCode?.ToString() ?? user?.Username;
            ViewBag.PreviewSeconds = Math.Clamp(policy.FaceLogoutDelaySeconds, 0, 300);
            ViewBag.LogoutUrl = Url.Action("Logout", "Authentication", new { area = "" });
            return View("FaceNoReservation");
        }

        /// <summary>
        /// آیا برای وعدهٔ جاری امروز رزروی دارد؟ mealCode=0 یعنی خارج از ساعت وعده.
        /// </summary>
        internal static bool HasReservationForCurrentMeal(
            IFoodReserveManager foodReserveManager,
            IConstantManager constantManager,
            long userId,
            out int mealCode)
        {
            var policy = constantManager.GetFoodTimingPolicy();
            var now = FoodTimingRules.GetIranNow();
            mealCode = policy.CurrentMealCode(now.TimeOfDay);
            if (mealCode == 0)
                return false;

            var daysFromSaturday = (7 + (now.DayOfWeek - DayOfWeek.Saturday)) % 7;
            var todayCode = daysFromSaturday + 1;
            var currentMeal = mealCode;
            return foodReserveManager.GetFoodReserveDetail(userId)
                .Any(detail => detail.Day != null && detail.Meal != null &&
                    detail.Day.Code == todayCode && detail.Meal.Code == currentMeal);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PrintMealMaxa(
            string foodReserveDetaileIds)
        {
            return await PrintMeal(
                foodReserveDetaileIds);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PrintMeal(
            string foodReserveDetaileIds)
        {
            var user =
                HttpContext.Session.GetUser();

            if (user == null)
            {
                return Unauthorized(new
                {
                    Status = false,
                    Message =
                        "نشست کاربری منقضی شده است."
                });
            }

            var ids =
                (foodReserveDetaileIds ??
                 string.Empty)
                    .Split(
                        ',',
                        StringSplitOptions
                            .RemoveEmptyEntries)
                    .Select(x =>
                        long.TryParse(
                            x,
                            out var id)
                            ? id
                            : 0)
                    .Where(x => x > 0)
                    .Distinct()
                    .ToList();

            if (!ids.Any())
            {
                _logger.LogWarning(
                    "درخواست چاپ ژتون بدون شناسه معتبر ارسال شد. UserId: {UserId}",
                    user.Id);

                return BadRequest(new
                {
                    Status = false,
                    Message =
                        "شناسه ژتون برای چاپ معتبر نیست."
                });
            }

            try
            {
                var faceLogin = HttpContext.Session.GetString("VerifiedFaceLogin") == "true";
                var unrestrictedTicketPrint = TicketPrintPrivilege.IsUnrestricted(user);
                if (!faceLogin && !unrestrictedTicketPrint)
                    return StatusCode(StatusCodes.Status403Forbidden,
                        new { Status = false, Message = "چاپ ژتون فقط پس از ورود با چهره مجاز است." });

                var reservations =
                    await _foodReserveManager.GetFoodReservesForPrint(user.Id, ids);
                var owned = reservations
                    .Where(x => ids.Contains(x.FoodReserveDetaileId))
                    .ToList();

                var permittedIds = GetPrintableIds(user, owned);
                var facePolicy = _constantManager.GetFoodTimingPolicy();
                var maxPrintCount = unrestrictedTicketPrint ? int.MaxValue : facePolicy.MaxPrintCount;
                if (!unrestrictedTicketPrint && owned.Any(x => x.PrintCount >= maxPrintCount))
                    return StatusCode(StatusCodes.Status409Conflict,
                        new { Status = false, Message = $"سقف {maxPrintCount} نوبت چاپ برای ژتون پر شده است." });
                if (owned.Count != ids.Count ||
                    !ids.All(permittedIds.Contains))
                {
                    var policy = _constantManager.GetFoodTimingPolicy();
                    var nowIran = FoodTimingRules.GetIranNow();
                    var timingError = owned
                        .Select(item =>
                        {
                            FoodTimingRules.CanPrint(policy, item.Date, nowIran, out var message);
                            return message;
                        })
                        .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message));

                    _logger.LogWarning(
                        "چاپ سرور بدون سهمیه یا خارج از ساعت مجاز رد شد. UserId: {UserId}, Ids: {Ids}",
                        user.Id, string.Join(",", ids));
                    return StatusCode(StatusCodes.Status403Forbidden,
                        new
                        {
                            Status = false,
                            Message = timingError ??
                                "رزرو یا سهمیه معتبر برای چاپ ژتون انتخاب‌شده یافت نشد."
                        });
                }

                var printAttempt = _foodReserveManager.RecordPrintAttempt(
                    ids, user.Id, maxPrintCount);
                if (!printAttempt.Status)
                    return StatusCode(StatusCodes.Status409Conflict,
                        new { Status = false, Message = printAttempt.Message });

                var result =
                    await _foodReserveManager
                        .PrintFoodReserveAsync(
                            ids,
                            user.Id,
                            user.FullName);

                if (result.Status)
                {
                    _logger.LogInformation(
                        "درخواست ژتون به صف چاپ سرور ارسال شد. UserId: {UserId}, DetailIds: {DetailIds}, Message: {Message}",
                        user.Id,
                        string.Join(",", ids),
                        result.Message);
                }
                else
                {
                    _logger.LogWarning(
                        "چاپ ژتون غذا ناموفق بود. UserId: {UserId}, DetailIds: {DetailIds}, Message: {Message}",
                        user.Id,
                        string.Join(",", ids),
                        result.Message);
                }

                if (result.Status)
                {
                    try
                    {
                        await _redis.db.RefreshUserSession(user.Id, 1, 3);
                    }
                    catch (Exception refreshException)
                    {
                        // خطای تمدید نشست، وضعیت ارسال چاپ را تغییر نمی‌دهد.
                        _logger.LogWarning(
                            refreshException,
                            "تمدید نشست پس از ارسال چاپ ناموفق بود. UserId: {UserId}",
                            user.Id);
                    }

                    var logoutAfterPrint = faceLogin && facePolicy.LogoutFaceUserAfterPrint;
                    if (logoutAfterPrint)
                    {
                        try
                        {
                            await _redis.db.RemoveLoginToken(user.Id);
                        }
                        catch (Exception logoutException)
                        {
                            // حذف کوکی و نشست محلی را انجام می‌دهیم حتی اگر Redis در دسترس نباشد.
                            _logger.LogError(logoutException,
                                "حذف توکن Redis پس از چاپ ناموفق بود. UserId: {UserId}", user.Id);
                        }
                        finally
                        {
                            HttpContext.Session.RemoveUser();
                            HttpContext.Session.Remove("VerifiedFaceLogin");
                            HttpContext.Response.Cookies.Delete("_session.cookie");
                        }
                    }

                    return Json(new
                    {
                        Status = true,
                        Message = result.Message,
                        Model = result.Model,
                        Logout = logoutAfterPrint
                    });
                }

                return Json(new
                {
                    Status = result.Status,
                    Message = result.Message,
                    Model = result.Model
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "خطای پیش‌بینی‌نشده هنگام چاپ ژتون غذا. UserId: {UserId}, DetailIds: {DetailIds}",
                    user.Id,
                    string.Join(",", ids));

                return StatusCode(
                    StatusCodes
                        .Status500InternalServerError,
                    new
                    {
                        Status = false,
                        Message =
                            "چاپ ژتون با خطای پیش‌بینی‌نشده همراه بود."
                    });
            }
        }


    }
}
