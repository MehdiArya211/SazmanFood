using Domain.Entities.FoodReservation;
using DTO.Base;
using DTO.Entities.FoodReservation;
using BLL.Interface;
using Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using System.Collections.Concurrent;
using System.Data;
using System.Drawing;
using System.Drawing.Printing;
using QRCoder;
using Utilities.Extentions;

namespace BLL.ReserveManagment
{
    public class FoodReserveManager : Manager<FoodReserve, ApplicationContext>, IFoodReserveManager
    {
        protected readonly IHttpContextAccessor httpContextAccessor;
        protected readonly ISession Session;
        protected readonly IFoodReserveDetailManager _foodReserveDetailManager;
        private readonly ILogger<FoodReserveManager> _printLogger;
        private readonly string _configuredPrinterName;
        private readonly ApplicationContext _db;
        private readonly IWebHostEnvironment _webEnvironment;
        private readonly IConstantManager _constantManager;
        private static readonly object PrintDiagnosticLock = new();

        public FoodReserveManager(
            DbContexts context,
            IHttpContextAccessor httpContextAccessor,
            IFoodReserveDetailManager foodReserveDetailManager,
            IOptions<PrinterOptions> printerOptions,
            ILogger<FoodReserveManager> printLogger,
            IWebHostEnvironment webEnvironment,
            IConstantManager constantManager) : base(context, httpContextAccessor)
        {
            this.httpContextAccessor = httpContextAccessor;
            Session = httpContextAccessor.HttpContext?.Session;
            _foodReserveDetailManager = foodReserveDetailManager;
            _printLogger = printLogger;
            _webEnvironment = webEnvironment;
            _constantManager = constantManager;
            _db = (ApplicationContext)context["ApplicationContext"];

            // هرگز بدون پیکربندی صریح به یک نام چاپگر قدیمی و احتمالاً
            // متعلق به پورت یا دستگاه دیگر فرمان چاپ نفرست.
            _configuredPrinterName =
                printerOptions?.Value?.FoodTokenPrinterName?.Trim()
                ?? string.Empty;
        }

        public BaseResult AddToReserveAndReserveDetail(FoodReserveDTO model)
        {
            if (model == null || model.Details == null || model.Details.Count == 0)
                return new BaseResult(false, "اطلاعات رزرو برای ثبت کامل نیست.");

            // فراخوانی‌های قدیمی نیز از همان ذخیره‌سازی یک‌مرحله‌ای
            // استفاده می‌کنند تا ابتدا رکورد اصلی و سپس جزئیات جداگانه
            // Commit نشوند.
            var now = FoodTimingRules.GetIranNow();
            if (model.WeekStartDate == default)
            {
                model.WeekStartDate = FoodTimingRules.GetWeekStart(now);
            }

            if (model.WeekEndDate == default)
                model.WeekEndDate = model.WeekStartDate.Date.AddDays(6);

            var editableSlots = model.Details
                .Select(x => (x.DayId, x.MealId))
                .Distinct()
                .ToList();

            return SaveWeeklyReservation(model, editableSlots);
        }

        /// <summary>
        /// ثبت یا ویرایش رزرو هفتگی با یک SaveChanges در Context اصلی.
        /// رکوردهای روزهایی که از مهلت رزرو گذشته‌اند اصلاً در ChangeTracker
        /// برای حذف/ویرایش قرار نمی‌گیرند و شماره ژتونشان حفظ می‌شود.
        /// </summary>
        public BaseResult SaveWeeklyReservation(
            FoodReserveDTO model,
            IReadOnlyCollection<(long DayId, long MealId)> editableSlots)
        {
            if (model == null || model.UserId <= 0 ||
                model.Details == null ||
                editableSlots == null || editableSlots.Count == 0)
            {
                return new BaseResult(false, "اطلاعات روزهای قابل رزرو کامل نیست.");
            }

            if (model.Details.Count == 0)
                return new BaseResult(false, "غذایی انتخاب نشده است؛ برای حذف رزرو از دکمه لغو استفاده کنید.");

            if (model.WeekStartDate == default ||
                model.WeekStartDate.Date != FoodTimingRules.GetWeekStart(model.WeekStartDate) ||
                model.WeekEndDate.Date != model.WeekStartDate.Date.AddDays(6))
                return new BaseResult(false, "بازه هفته رزرو معتبر نیست.");

            var weekStart = model.WeekStartDate.Date;
            var nextDay = weekStart.AddDays(1);
            var slots = editableSlots.ToHashSet();
            if (model.Details.Any(x => x.DayId <= 0 || x.MealId <= 0 ||
                    !x.MainFoodId.HasValue || x.MainFoodId.Value <= 0 || !slots.Contains((x.DayId, x.MealId))) ||
                model.Details
                    .GroupBy(x => new { x.DayId, x.MealId })
                    .Any(x => x.Count() > 1))
            {
                return new BaseResult(
                    false, "رزرو شامل روز غیرمجاز یا وعده تکراری است.");
            }

            try
            {
                // تراکنش دستی باید داخل execution strategy اجرا شود؛ در غیر این صورت
                // SqlServerRetryingExecutionStrategy بلافاصله عملیات را متوقف می‌کند.
                var strategy = _db.Database.CreateExecutionStrategy();
                return strategy.Execute(() =>
                {
                using var transaction = _db.Database.BeginTransaction(IsolationLevel.Serializable);
                var existing = UOW.FoodReserve.Get(
                    x => x.UserId == model.UserId &&
                         x.WeekStartDate >= weekStart && x.WeekStartDate < nextDay)
                    .OrderByDescending(x => x.Id).FirstOrDefault();

                var newDetails = model.Details.Select(item => new FoodReserveDetail
                {
                    DayId = item.DayId,
                    MealId = item.MealId,
                    MainFoodId = item.MainFoodId,
                    DessertId = item.DessertId,
                    SideDishId = item.SideDishId
                }).ToList();

                if (existing == null)
                {
                    if (newDetails.Count == 0)
                        return new BaseResult(false, "لطفاً حداقل یک غذا را انتخاب کنید.");

                    var now = FoodTimingRules.GetIranNow();
                    UOW.FoodReserve.Add(new FoodReserve
                    {
                        UserId = model.UserId,
                        WeekStartDate = model.WeekStartDate.Date,
                        WeekEndDate = model.WeekEndDate.Date,
                        Year = now.Year,
                        Month = now.Month,
                        CreatedAt = now,
                        Details = newDetails
                    });
                }
                else
                {
                    // برخلاف حذف رزرو اصلی و ایجاد مجدد آن، فقط جزئیات روزها و وعده‌های
                    // قابل‌ویرایش تغییر می‌کنند. موارد قفل‌شده همان شناسه را دارند.
                    var weekIds = _db.FoodReserves.Where(x => x.UserId == model.UserId &&
                        x.WeekStartDate >= weekStart && x.WeekStartDate < nextDay)
                        .Select(x => x.Id).ToList();
                    var allExisting = UOW.FoodReserveDetail.Get(x => weekIds.Contains(x.FoodReserveId))
                        .OrderByDescending(x => x.PrintCount > 0 || x.TicketDate.HasValue)
                        .ThenByDescending(x => x.Id).ToList();
                    var editableExisting = allExisting
                        .Where(x => slots.Contains((x.DayId, x.MealId)) && (x.PrintCount == 0 && !x.TicketDate.HasValue))
                        .ToList();

                    // ژتون چاپ‌شده هرگز با حذف انتخاب از فرم یا تغییر غذا جایگزین نمی‌شود.
                    if (allExisting.Any(x => (x.PrintCount > 0 || x.TicketDate.HasValue) &&
                        slots.Contains((x.DayId, x.MealId)) &&
                         newDetails.Any(d => d.DayId == x.DayId && d.MealId == x.MealId &&
                             (d.MainFoodId != x.MainFoodId || d.DessertId != x.DessertId ||
                              d.SideDishId != x.SideDishId))))
                        return new BaseResult(false, "ژتون این وعده قبلاً چاپ شده و غذای آن قابل تغییر یا حذف نیست.");

                    var incoming = newDetails.ToDictionary(
                        x => (x.DayId, x.MealId));

                    // مقدار یکسانِ ارسالی برای ژتون چاپ‌شده نیز نباید دوباره درج شود.
                    foreach (var printed in allExisting.Where(x => (x.PrintCount > 0 || x.TicketDate.HasValue)))
                        incoming.Remove((printed.DayId, printed.MealId));

                    foreach (var oldDetail in editableExisting.GroupBy(x => (x.DayId, x.MealId)).Select(g => g.First()))
                    {
                        var key = (oldDetail.DayId, oldDetail.MealId);
                        if (incoming.TryGetValue(key, out var incomingDetail))
                        {
                            // در صورت ویرایش فقط محتوای غذا به‌روزرسانی شود؛
                            // شناسه ژتون برای همان روز/وعده ثابت می‌ماند.
                            if (oldDetail.MainFoodId != incomingDetail.MainFoodId ||
                                oldDetail.DessertId != incomingDetail.DessertId ||
                                oldDetail.SideDishId != incomingDetail.SideDishId)
                            {
                                oldDetail.MainFoodId = incomingDetail.MainFoodId;
                                oldDetail.DessertId = incomingDetail.DessertId;
                                oldDetail.SideDishId = incomingDetail.SideDishId;
                                UOW.FoodReserveDetail.Update(oldDetail);
                            }

                            incoming.Remove(key);
                        }
                        // حذف فقط از مسیر صریح لغو رزرو انجام می‌شود.
                        // فیلدهای غایب (مثلاً غذای حذف‌شده از برنامه) رزرو قبلی را تغییر نمی‌دهند.
                    }

                    foreach (var newDetail in incoming.Values)
                    {
                        newDetail.FoodReserveId = existing.Id;
                        UOW.FoodReserveDetail.Add(newDetail);
                    }

                    // رکوردهای قبلی تا زمان لغو صریح حفظ می‌شوند.
                }

                // همه حذف‌ها و درج‌ها در یک SaveChanges دیتابیس انجام می‌شوند.
                // EF Core تغییرات یک SaveChanges را به صورت تراکنشی ذخیره می‌کند.
                var success = UOW.Commit();
                if (success)
                {
                    transaction.Commit();
                    _printLogger.LogInformation("Food reservation saved. UserId: {UserId}, WeekStart: {WeekStart}, Slots: {Slots}",
                        model.UserId, weekStart, string.Join(",", newDetails.Select(d => $"{d.DayId}/{d.MealId}")));
                }
                return new BaseResult(
                    success,
                    success
                        ? "برنامه غذایی با موفقیت ثبت شد."
                        : "ذخیره رزرو انجام نشد؛ رزرو قبلی را بررسی کنید.");
                });
            }
            catch (Exception ex)
            {
                _printLogger.LogError(
                    ex,
                    "خطا در ذخیره اتمیک رزرو هفتگی. UserId: {UserId}, Week: {Week}",
                    model.UserId, model.WeekStartDate);
                return new BaseResult(false,
                    "ثبت رزرو با خطا همراه بود؛ لطفاً دوباره بررسی کنید.");
            }
        }

        public BaseResult CancelReservation(long userId, DateTime weekStartDate, long dayId, long? mealId = null)
        {
            if (userId <= 0 || dayId <= 0 || weekStartDate == default ||
                weekStartDate.Date != FoodTimingRules.GetWeekStart(weekStartDate) ||
                (mealId.HasValue && mealId.Value <= 0))
                return new BaseResult(false, "اطلاعات لغو رزرو معتبر نیست.");

            try
            {
                var strategy = _db.Database.CreateExecutionStrategy();
                return strategy.Execute(() =>
                {
                    using var transaction = _db.Database.BeginTransaction(IsolationLevel.Serializable);
                    var reserveIds = _db.FoodReserves.Where(x =>
                        x.UserId == userId &&
                        x.WeekStartDate >= weekStartDate.Date &&
                        x.WeekStartDate < weekStartDate.Date.AddDays(1)).Select(x => x.Id).ToList();
                    if (reserveIds.Count == 0)
                        return new BaseResult(false, "رزروی برای لغو پیدا نشد.");

                    var matchingDetails = _db.FoodReserveDetails
                        .Where(x => reserveIds.Contains(x.FoodReserveId) && x.DayId == dayId &&
                                    (!mealId.HasValue || x.MealId == mealId.Value))
                        .ToList();
                    if (matchingDetails.Count == 0)
                        return new BaseResult(false, "برای این وعده یا روز رزروی ثبت نشده است.");
                    if (mealId.HasValue && matchingDetails.Any(x => (x.PrintCount > 0 || x.TicketDate.HasValue)))
                        return new BaseResult(false, "رزروی که ژتون آن چاپ شده قابل لغو نیست.");

                    // در لغو روز، وعده‌هایی که ژتون‌شان چاپ شده حفظ می‌شوند و
                    // باقی وعده‌های قابل لغو حذف می‌شوند.
                    var details = matchingDetails.Where(x => (x.PrintCount == 0 && !x.TicketDate.HasValue)).ToList();
                    if (details.Count == 0)
                        return new BaseResult(false, "همه ژتون‌های این روز چاپ شده‌اند و قابل لغو نیستند.");

                    var dayCode = _db.Days.AsNoTracking()
                        .Where(x => x.Id == dayId)
                        .Select(x => (int?)x.Code)
                        .FirstOrDefault();
                    if (!dayCode.HasValue || dayCode.Value < 1 || dayCode.Value > 7)
                        return new BaseResult(false, "روز رزرو معتبر نیست.");

                    var cancelledDetailIds = details.Select(d => d.Id).ToArray();
                    var emptyHeaders = _db.FoodReserves.Where(r => reserveIds.Contains(r.Id) &&
                        !_db.FoodReserveDetails.Any(d => d.FoodReserveId == r.Id && !cancelledDetailIds.Contains(d.Id))).ToList();
                    _db.FoodReserveDetails.RemoveRange(details);
                    _db.FoodReserves.RemoveRange(emptyHeaders);

                    _db.SaveChanges();
                    transaction.Commit();
                    _printLogger.LogInformation("Food reservation cancelled. UserId: {UserId}, WeekStart: {WeekStart}, DayId: {DayId}, MealId: {MealId}, Details: {Details}",
                        userId, weekStartDate.Date, dayId, mealId, string.Join(",", cancelledDetailIds));
                    return new BaseResult(true, mealId.HasValue
                        ? "رزرو این وعده لغو شد."
                        : matchingDetails.Any(x => (x.PrintCount > 0 || x.TicketDate.HasValue))
                            ? "رزروهای چاپ‌نشده این روز لغو شدند؛ ژتون‌های چاپ‌شده باقی ماندند."
                            : "رزروهای این روز لغو شدند.");
                });
            }
            catch (Exception ex)
            {
                _printLogger.LogError(ex,
                    "لغو رزرو غذا ناموفق بود. UserId: {UserId}, WeekStart: {WeekStart}, DayId: {DayId}, MealId: {MealId}",
                    userId, weekStartDate, dayId, mealId);
                return new BaseResult(false, "لغو رزرو انجام نشد؛ دوباره تلاش کنید.");
            }
        }

        public List<FoodReserveDetail> GetFoodReserveDetail(long userId, DateTime? serviceDate = null)
        {
            var weekStart = FoodTimingRules.GetWeekStart(serviceDate ?? FoodTimingRules.GetIranNow());
            var nextDay = weekStart.AddDays(1);
            return _db.FoodReserveDetails.AsNoTracking()
                .Where(d => d.FoodReserve.UserId == userId &&
                    d.FoodReserve.WeekStartDate >= weekStart &&
                    d.FoodReserve.WeekStartDate < nextDay)
                .Include(d => d.Day).Include(d => d.Meal).Include(d => d.MainFood)
                .Include(d => d.Dessert).Include(d => d.SideDish)
                .ToList()
                .GroupBy(d => (d.DayId, d.MealId))
                .Select(g => g.OrderByDescending(d => d.PrintCount > 0 || d.TicketDate.HasValue)
                    .ThenByDescending(d => d.Id).First()).ToList();
        }

        public Task<List<WeeklyFoodReserveDTO>> GetWeeklyFoodReserve(long userId)
        {
            var today = FoodTimingRules.GetIranNow().Date;
            var weekStart = FoodTimingRules.GetWeekStart(today);
            return Task.FromResult(GetFoodReserveDetail(userId, today)
                .Where(d => d.Day != null)
                .Select(d => new WeeklyFoodReserveDTO
                {
                    Date = weekStart.AddDays(d.Day.Code - 1),
                    DayTitle = d.Day.Title,
                    FoodReserveDetaileId = d.Id,
                    PrintCount = d.PrintCount,
                    TicketNumber = d.TicketNumber,
                    MealId = d.MealId,
                    MealTitle = d.Meal?.Title ?? "-",
                    MainFood = d.MainFood?.Title ?? "-",
                    Dessert = d.Dessert?.Title ?? "-",
                    SideDish = d.SideDish?.Title ?? "-"
                }).ToList());
        }

        public Task<List<WeeklyFoodReserveDTO>> GetFoodReservesForPrint(long userId, IReadOnlyCollection<long> detailIds)
        {
            var ids = detailIds.Distinct().ToArray();
            if (ids.Length == 0)
                return Task.FromResult(new List<WeeklyFoodReserveDTO>());

            var items = _db.FoodReserveDetails.AsNoTracking()
                .Where(d => ids.Contains(d.Id) && d.FoodReserve.UserId == userId)
                .Select(d => new WeeklyFoodReserveDTO
                {
                    Date = d.FoodReserve.WeekStartDate.AddDays(d.Day.Code - 1),
                    DayTitle = d.Day.Title,
                    FoodReserveDetaileId = d.Id,
                    PrintCount = d.PrintCount,
                    TicketNumber = d.TicketNumber,
                    MealId = d.MealId,
                    MealTitle = d.Meal.Title,
                    MainFood = d.MainFood != null ? d.MainFood.Title : "-",
                    Dessert = d.Dessert != null ? d.Dessert.Title : "-",
                    SideDish = d.SideDish != null ? d.SideDish.Title : "-"
                }).ToList();
            return Task.FromResult(items);
        }

        public BaseResult RecordPrintAttempt(IReadOnlyCollection<long> detailIds, long userId, int maxPrintCount)
        {
            var ids = detailIds?.Distinct().OrderBy(x => x).ToList();
            if (ids == null || ids.Count == 0 || ids.Count > 30 || maxPrintCount < 1)
                return new BaseResult(false, "درخواست چاپ معتبر نیست.");

            try
            {
                var strategy = _db.Database.CreateExecutionStrategy();
                return strategy.Execute(() =>
                {
                using var transaction = _db.Database.BeginTransaction(IsolationLevel.Serializable);
                var counts = new Dictionary<long, int>();
                foreach (var id in ids)
                {
                    // ExecuteUpdate روی SQL Server ممکن است به‌خاطر OUTPUT و triggerهای
                    // قدیمی جدول شکست بخورد. این UPDATE پارامتری همان کنترل مالکیت و
                    // سقف چاپ را در تراکنش Serializable به‌صورت اتمیک انجام می‌دهد.
                    using var command = _db.Database.GetDbConnection().CreateCommand();
                    command.Transaction = transaction.GetDbTransaction();
                    command.CommandText = @"
DECLARE @ticketDate date;
DECLARE @mealId bigint;
DECLARE @ticketNumber bigint;

SELECT
    @ticketDate = COALESCE(d.TicketDate, CONVERT(date, DATEADD(day, day.Code - 1, r.WeekStartDate))),
    @mealId = d.MealId,
    @ticketNumber = d.TicketNumber
FROM [dbo].[FoodReserveDetails] AS d
INNER JOIN [dbo].[FoodReserves] AS r ON r.Id = d.FoodReserveId
INNER JOIN [dbo].[Days] AS [day] ON [day].Id = d.DayId
WHERE d.Id = @detailId AND r.UserId = @userId
  AND d.PrintCount < @maxPrintCount;

IF @ticketDate IS NULL
BEGIN
    SELECT CAST(0 AS int);
    RETURN;
END;

-- شمارنده به‌ازای هر تاریخ و وعده نگهداری می‌شود؛ چاپ مجدد شماره را تغییر نمی‌دهد.
IF @ticketNumber IS NULL
BEGIN
    IF EXISTS (
        SELECT 1
        FROM [dbo].[FoodTicketNumberCounters] WITH (UPDLOCK, HOLDLOCK)
        WHERE TicketDate = @ticketDate AND MealId = @mealId
    )
    BEGIN
        UPDATE [dbo].[FoodTicketNumberCounters]
        SET LastNumber = LastNumber + 1
        WHERE TicketDate = @ticketDate AND MealId = @mealId;

        SELECT @ticketNumber = LastNumber
        FROM [dbo].[FoodTicketNumberCounters]
        WHERE TicketDate = @ticketDate AND MealId = @mealId;
    END
    ELSE
    BEGIN
        INSERT INTO [dbo].[FoodTicketNumberCounters] (TicketDate, MealId, LastNumber)
        VALUES (@ticketDate, @mealId, 1);
        SET @ticketNumber = 1;
    END;

    UPDATE [dbo].[FoodReserveDetails]
    SET TicketNumber = @ticketNumber, TicketDate = @ticketDate
    WHERE Id = @detailId AND TicketNumber IS NULL;
END;

UPDATE d SET d.PrintCount = d.PrintCount + 1,
    TicketDate = COALESCE(d.TicketDate, @ticketDate)
FROM [dbo].[FoodReserveDetails] AS d
INNER JOIN [dbo].[FoodReserves] AS r ON r.Id = d.FoodReserveId
WHERE d.Id = @detailId AND r.UserId = @userId AND d.PrintCount < @maxPrintCount;
SELECT @@ROWCOUNT;";
                    var detailParameter = command.CreateParameter();
                    detailParameter.ParameterName = "@detailId";
                    detailParameter.DbType = DbType.Int64;
                    detailParameter.Value = id;
                    command.Parameters.Add(detailParameter);
                    var userParameter = command.CreateParameter();
                    userParameter.ParameterName = "@userId";
                    userParameter.DbType = DbType.Int64;
                    userParameter.Value = userId;
                    command.Parameters.Add(userParameter);
                    var limitParameter = command.CreateParameter();
                    limitParameter.ParameterName = "@maxPrintCount";
                    limitParameter.DbType = DbType.Int32;
                    limitParameter.Value = maxPrintCount;
                    command.Parameters.Add(limitParameter);
                    var changed = Convert.ToInt32(command.ExecuteScalar());
                    if (changed != 1)
                        return new BaseResult(false,
                            $"ژتون شماره {id} پیدا نشد یا سقف {maxPrintCount} نوبت چاپ آن پر شده است.");

                    // پرس‌وجوی EF داخل تراکنش دستی با SqlServerRetryingExecutionStrategy
                    // ناسازگار است؛ شمارنده را با همان اتصال و تراکنش بخوان.
                    using var countCommand = _db.Database.GetDbConnection().CreateCommand();
                    countCommand.Transaction = transaction.GetDbTransaction();
                    countCommand.CommandText = "SELECT [PrintCount] FROM [dbo].[FoodReserveDetails] WHERE [Id] = @detailId";
                    var countIdParameter = countCommand.CreateParameter();
                    countIdParameter.ParameterName = "@detailId";
                    countIdParameter.DbType = DbType.Int64;
                    countIdParameter.Value = id;
                    countCommand.Parameters.Add(countIdParameter);
                    counts[id] = Convert.ToInt32(countCommand.ExecuteScalar());
                }

                transaction.Commit();
                _db.ChangeTracker.Clear();
                return new BaseResult(true, "درخواست چاپ ثبت شد.", counts);
                });
            }
            catch (Exception ex)
            {
                _printLogger.LogError(ex,
                    "ثبت نوبت چاپ ژتون ناموفق بود. UserId: {UserId}, DetailIds: {DetailIds}",
                    userId, string.Join(",", ids));
                WriteLocalPrintDiagnostic(ex);
                if (ex is Microsoft.Data.SqlClient.SqlException sql && sql.Number == 207)
                    return new BaseResult(false,
                        "ستون شمارنده چاپ در بانک فعلی وجود ندارد. اتصال بانک و اجرای migration مربوط به PrintCount را بررسی کنید.");
                return new BaseResult(false, "ثبت نوبت چاپ انجام نشد. جزئیات خطا در لاگ سرور ثبت شد.");
            }
        }

        private void WriteLocalPrintDiagnostic(Exception exception)
        {
            if (!_webEnvironment.IsDevelopment()) return;

            try
            {
                var root = _webEnvironment.WebRootPath
                    ?? Path.Combine(_webEnvironment.ContentRootPath, "wwwroot");
                var directory = Path.Combine(root, "diagnostics");
                Directory.CreateDirectory(directory);
                var sql = exception as Microsoft.Data.SqlClient.SqlException;
                var entry = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] RecordPrintAttempt\n" +
                    $"Type: {exception.GetType().FullName}\n" +
                    $"SQL Number: {(sql?.Number.ToString() ?? "-")}\n" +
                    $"Message: {exception.Message}\n" +
                    $"Inner: {exception.InnerException?.Message ?? "-"}\n" +
                    $"Stack: {exception.StackTrace}\n\n";
                lock (PrintDiagnosticLock)
                    File.AppendAllText(Path.Combine(directory, "food-ticket-print.txt"), entry);
            }
            catch (Exception logError)
            {
                _printLogger.LogWarning(logError, "نوشتن لاگ چاپ در wwwroot ناموفق بود.");
            }
        }


        /// <summary>
        /// QR همان ژتون قدیمی را برای چاپ روی دستگاه کاربر آماده می‌کند.
        /// تنها برای رزروهای متعلق به کاربر و سهمیه قدیمی موجود تولید می‌شود.
        /// </summary>
        public IReadOnlyDictionary<long, string> GetLegacyDeliveryQrImages(
            IReadOnlyCollection<long> detailIds, long userId, string siteBaseUrl)
        {
            var images = new Dictionary<long, string>();
            var user = UOW.Users.FirstOrDefault(x =>
                x.Id == userId && x.IsDeleted == false && x.IsEnabled);
            if (user == null || detailIds == null || detailIds.Count == 0 ||
                string.IsNullOrWhiteSpace(siteBaseUrl))
                return images;

            var personalCode = user.PersonCode?.ToString() ?? user.Username;
            foreach (var detailId in detailIds.Distinct())
            {
                try
                {
                    var detail = UOW.FoodReserveDetail.Get(
                        filter: x => x.Id == detailId,
                        includeExpressions: q => q.Include(x => x.Day))
                        .FirstOrDefault();
                    if (detail?.Day == null)
                        continue;

                    var reserve = UOW.FoodReserve.FirstOrDefault(x =>
                        x.Id == detail.FoodReserveId && x.UserId == userId);
                    if (reserve == null)
                        continue;

                    var reserveDate = reserve.WeekStartDate
                        .AddDays(detail.Day.Code - 1).Date;
                    var nextDate = reserveDate.AddDays(1);
                    var quotaToken = UOW.QoutaPerson.Get(
                        x => x.PersonalCode == personalCode &&
                             x.IsDeleted == false &&
                             x.QoutaAllocation != null &&
                             x.QoutaAllocation.IsDeleted == false &&
                             x.QoutaAllocation.QoutaAllocationDate >= reserveDate &&
                             x.QoutaAllocation.QoutaAllocationDate < nextDate &&
                             x.QoutaAllocation.MealId == detail.MealId,
                        null, null, null,
                        x => x.Include(i => i.QoutaAllocation))
                        .SingleOrDefault();
                    if (quotaToken == null)
                        continue;

                    var changed = false;
                    if (string.IsNullOrWhiteSpace(quotaToken.DeliveryCode))
                    {
                        string deliveryCode;
                        do
                        {
                            deliveryCode = Random.Shared.Next(100000, 1000000)
                                .ToString();
                        }
                        while (UOW.QoutaPerson.Any(x =>
                            x.DeliveryCode == deliveryCode && x.IsDeleted == false));
                        quotaToken.DeliveryCode = deliveryCode;
                        changed = true;
                    }

                    if (string.IsNullOrWhiteSpace(quotaToken.DeliveryHash))
                    {
                        quotaToken.DeliveryHash = Guid.NewGuid().ToString("N");
                        changed = true;
                    }

                    if (changed)
                    {
                        UOW.QoutaPerson.Update(quotaToken);
                        if (!UOW.Commit())
                            throw new InvalidOperationException(
                                "ثبت اطلاعات QR ژتون انجام نشد.");
                    }

                    var scanUrl = siteBaseUrl.TrimEnd('/') +
                        "/ReserveManagment/TokenScan/Use" +
                        $"?code={Uri.EscapeDataString(quotaToken.DeliveryCode)}" +
                        $"&key={Uri.EscapeDataString(quotaToken.DeliveryHash)}" +
                        $"&mealId={detail.MealId}";

                    using var qrGenerator = new QRCodeGenerator();
                    using var qrData = qrGenerator.CreateQrCode(
                        scanUrl, QRCodeGenerator.ECCLevel.Q);
                    using var qrCode = new PngByteQRCode(qrData);
                    images[detailId] = Convert.ToBase64String(qrCode.GetGraphic(5));
                }
                catch (Exception ex)
                {
                    _printLogger.LogWarning(ex,
                        "آماده‌سازی QR ژتون برای چاپ محلی ناموفق بود. DetailId: {DetailId}, UserId: {UserId}",
                        detailId, userId);
                }
            }

            return images;
        }

        public string GetPersonalTicketQrImage(long detailId, long userId, string siteBaseUrl)
        {
            if (detailId <= 0 || userId <= 0 || string.IsNullOrWhiteSpace(siteBaseUrl) ||
                !_constantManager.GetFoodTimingPolicy().QrForPersonalTickets)
                return null;

            var legacy = GetLegacyDeliveryQrImages(new[] { detailId }, userId, siteBaseUrl);
            if (legacy.TryGetValue(detailId, out var image) && !string.IsNullOrWhiteSpace(image))
                return image;

            var detail = _db.FoodReserveDetails.AsNoTracking()
                .FirstOrDefault(x => x.Id == detailId && x.FoodReserve.UserId == userId);
            if (detail?.TicketNumber is not > 0)
                return null;

            return CreateQrPngBase64(BuildTicketQrUrl(siteBaseUrl, detail.TicketNumber.Value, detail.Id));
        }

        public BaseResult ConfirmPrintedTicket(long detailId, long ticketNumber)
        {
            if (detailId <= 0 || ticketNumber <= 0)
                return new BaseResult(false, "اطلاعات QR ژتون معتبر نیست");

            var detail = _db.FoodReserveDetails.AsNoTracking()
                .Include(x => x.Day)
                .Include(x => x.Meal)
                .Include(x => x.MainFood)
                .Include(x => x.FoodReserve)
                .FirstOrDefault(x => x.Id == detailId && x.TicketNumber == ticketNumber);
            if (detail?.Day == null || detail.FoodReserve == null)
                return new BaseResult(false, "ژتون مورد نظر یافت نشد یا QR معتبر نیست");

            var foodDate = detail.TicketDate?.Date
                ?? detail.FoodReserve.WeekStartDate.Date.AddDays(detail.Day.Code - 1);
            if (foodDate != FoodTimingRules.GetIranNow().Date)
                return new BaseResult(false, "این ژتون مربوط به امروز نیست");

            var fullName = _db.Users.AsNoTracking()
                .Where(x => x.Id == detail.FoodReserve.UserId)
                .Select(x => x.Name)
                .FirstOrDefault();
            return new BaseResult(true, "ژتون معتبر است")
            {
                Model = new
                {
                    FullName = string.IsNullOrWhiteSpace(fullName) ? "-" : fullName,
                    FoodTitle = detail.MainFood?.Title ?? "-",
                    MealTitle = detail.Meal?.Title ?? "-"
                }
            };
        }

        private static string BuildTicketQrUrl(string siteBaseUrl, long ticketNumber, long detailId) =>
            siteBaseUrl.TrimEnd('/') +
            "/ReserveManagment/TokenScan/Ticket" +
            $"?number={ticketNumber}&id={detailId}";

        private static string CreateQrPngBase64(string payload)
        {
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q);
            using var qr = new PngByteQRCode(data);
            return Convert.ToBase64String(qr.GetGraphic(5));
        }

        private static Bitmap CreateQrBitmap(string payload)
        {
            var bytes = Convert.FromBase64String(CreateQrPngBase64(payload));
            using var stream = new MemoryStream(bytes);
            using var image = Image.FromStream(stream);
            return new Bitmap(image);
        }

        private static readonly ConcurrentDictionary<long, byte> _printedFoodReserveDetailIds = new();
        private sealed class QrDisabledException : Exception { }

        public async Task<BaseResult> PrintFoodReserveAsync(
            List<long> foodReserveDetaileIds,
            long userId,
            string fullName,
            bool useMachineDefaultPrinter = false
        )
        {
            if (foodReserveDetaileIds == null ||
                !foodReserveDetaileIds.Any())
            {
                return new BaseResult(
                    false,
                    "هیچ ژتونی برای چاپ انتخاب نشده است.");
            }

            var hostName = Environment.MachineName;
            var hostUser = Environment.UserName;
            string printerName;
            if (useMachineDefaultPrinter)
            {
                try
                {
                    printerName = ResolveDirectPrinterName(_configuredPrinterName);
                }
                catch (Exception ex)
                {
                    _printLogger.LogError(ex,
                        "چاپگر مستقیم ورود چهره پیدا نشد. Server: {Server}, ProcessUser: {ProcessUser}, UserId: {UserId}",
                        hostName, hostUser, userId);
                    return new BaseResult(false, ex.Message);
                }
            }
            else
            {
                printerName = _configuredPrinterName;
            }

            if (string.IsNullOrWhiteSpace(printerName))
            {
                _printLogger.LogError(
                    "چاپ سرور به علت تنظیم نشدن Printer:FoodTokenPrinterName رد شد. Server: {Server}, ProcessUser: {ProcessUser}, UserId: {UserId}",
                    hostName, hostUser, userId);

                return new BaseResult(false,
                    "پرینتر سرور در تنظیمات برنامه مشخص نشده است. مدیر باید Printer:FoodTokenPrinterName را برابر نام دقیق چاپگر نصب‌شده روی سرور تنظیم کند؛ اگر پرینتر به همین رایانه شما متصل است، از «چاپ با پرینتر این رایانه» استفاده کنید.");
            }

            _printLogger.LogInformation(
                "شروع ارسال ژتون به چاپگر سرور. Server: {Server}, ProcessUser: {ProcessUser}, Printer: {Printer}, UserId: {UserId}, DetailCount: {DetailCount}",
                hostName, hostUser, printerName, userId, foodReserveDetaileIds.Count);

            try
            {
                if (!OperatingSystem.IsWindows())
                    throw new PlatformNotSupportedException(
                        "چاپ مستقیم با PrintDocument فقط روی ویندوز پشتیبانی می‌شود؛ از چاپ مرورگر استفاده کنید.");

                EnsurePrinterIsValid(printerName);
            }
            catch (Exception ex)
            {
                _printLogger.LogError(
                    ex,
                    "چاپگر سرور آماده نیست. Server: {Server}, ProcessUser: {ProcessUser}, Printer: {Printer}",
                    hostName, hostUser, printerName);

                // فهرست قابل مشاهده از داخل خود فرآیند وب به تشخیص
                // اختلاف نصب پرینتر برای Administrator و IIS کمک می‌کند.
                try
                {
                    var installedNames = PrinterSettings.InstalledPrinters
                        .Cast<string>().ToArray();
                    _printLogger.LogWarning(
                        "پرینترهای قابل مشاهده برای IIS. Server: {Server}, ProcessUser: {ProcessUser}, InstalledPrinters: {InstalledPrinters}",
                        hostName, hostUser, string.Join(" | ", installedNames));
                }
                catch (Exception enumerateException)
                {
                    _printLogger.LogWarning(enumerateException,
                        "خواندن فهرست چاپگرهای سرور ناموفق بود.");
                }
                return new BaseResult(false, ex.Message);
            }

            var printedCount = 0;
            var failedCount = 0;
            var errors =
                new List<string>();

            foreach (var foodReserveDetaileId in
                     foodReserveDetaileIds.Distinct())
            {
                if (!_printedFoodReserveDetailIds.TryAdd(
                        foodReserveDetaileId,
                        0))
                {
                    failedCount++;
                    errors.Add(
                        $"ژتون {foodReserveDetaileId} در حال چاپ است.");
                    continue;
                }

                Bitmap qrBitmap = null;
                try
                {
                    var detail =
                        UOW.FoodReserveDetail.Get(
                            filter: x =>
                                x.Id ==
                                foodReserveDetaileId,
                            includeExpressions: q => q
                                .Include(x => x.Day)
                                .Include(x => x.Meal)
                                .Include(x => x.MainFood)
                                .Include(x => x.Dessert)
                                .Include(x => x.SideDish))
                        .FirstOrDefault();

                    if (detail == null)
                    {
                        failedCount++;
                        errors.Add(
                            $"جزئیات ژتون {foodReserveDetaileId} یافت نشد.");
                        continue;
                    }

                    var reserve =
                        UOW.FoodReserve.FirstOrDefault(
                            x =>
                                x.Id ==
                                detail.FoodReserveId &&
                                x.UserId == userId);

                    var user =
                        UOW.Users.FirstOrDefault(
                            x =>
                                x.Id == userId &&
                                x.IsDeleted == false &&
                                x.IsEnabled);

                    if (reserve == null ||
                        user == null ||
                        detail.Day == null)
                    {
                        failedCount++;
                        errors.Add(
                            $"اطلاعات رزرو ژتون {foodReserveDetaileId} کامل نیست.");
                        continue;
                    }

                    /*
                     * سیستم رزرو جدید از UnitQuotaPerson استفاده می‌کند.
                     * برای سازگاری با ژتون‌های قدیمی، اگر QoutaPerson وجود
                     * داشته باشد QR قدیمی نیز چاپ می‌شود؛ اما نبود آن دیگر
                     * مانع چاپ فیزیکی ژتون نیست.
                     */
                    try
                    {
                        if (!_constantManager.GetFoodTimingPolicy().QrForPersonalTickets)
                            throw new QrDisabledException();
                        var personalCode =
                            user.PersonCode?
                                .ToString() ??
                            user.Username;

                        var reserveDate =
                            reserve.WeekStartDate
                                .AddDays(
                                    detail.Day.Code - 1)
                                .Date;

                        var nextDate =
                            reserveDate.AddDays(1);

                        var quotaToken =
                            UOW.QoutaPerson
                                .Get(
                                    x =>
                                        x.PersonalCode ==
                                            personalCode &&
                                        x.IsDeleted == false &&
                                        x.QoutaAllocation != null &&
                                        x.QoutaAllocation
                                            .IsDeleted == false &&
                                        x.QoutaAllocation
                                            .QoutaAllocationDate >=
                                            reserveDate &&
                                        x.QoutaAllocation
                                            .QoutaAllocationDate <
                                            nextDate &&
                                        x.QoutaAllocation
                                            .MealId ==
                                            detail.MealId,
                                    null,
                                    null,
                                    null,
                                    x => x.Include(
                                        i =>
                                            i.QoutaAllocation))
                                .SingleOrDefault();

                        if (quotaToken != null)
                        {
                            if (string.IsNullOrWhiteSpace(
                                    quotaToken.DeliveryCode))
                            {
                                string deliveryCode;

                                do
                                {
                                    deliveryCode =
                                        Random.Shared
                                            .Next(
                                                100000,
                                                1000000)
                                            .ToString();
                                }
                                while (
                                    UOW.QoutaPerson.Any(
                                        x =>
                                            x.DeliveryCode ==
                                                deliveryCode &&
                                            x.IsDeleted ==
                                                false));

                                quotaToken.DeliveryCode =
                                    deliveryCode;
                            }

                            if (string.IsNullOrWhiteSpace(
                                    quotaToken.DeliveryHash))
                            {
                                quotaToken.DeliveryHash =
                                    Guid.NewGuid()
                                        .ToString("N");
                            }

                            UOW.QoutaPerson.Update(
                                quotaToken);

                            if (!UOW.Commit())
                            {
                                throw new
                                    InvalidOperationException(
                                        "ثبت اطلاعات امنیتی QR ژتون انجام نشد.");
                            }

                            var request =
                                httpContextAccessor
                                    .HttpContext?
                                    .Request;

                            if (request != null &&
                                request.Host.HasValue)
                            {
                                var scanUrl =
                                    $"{request.Scheme}://{request.Host}{request.PathBase}" +
                                    "/ReserveManagment/TokenScan/Use" +
                                    $"?code={Uri.EscapeDataString(quotaToken.DeliveryCode)}" +
                                    $"&key={Uri.EscapeDataString(quotaToken.DeliveryHash)}" +
                                    $"&mealId={detail.MealId}";

                                using var qrGenerator =
                                    new QRCodeGenerator();

                                using var qrData =
                                    qrGenerator.CreateQrCode(
                                        scanUrl,
                                        QRCodeGenerator
                                            .ECCLevel.Q);

                                using var qrCode =
                                    new PngByteQRCode(
                                        qrData);

                                var qrBytes =
                                    qrCode.GetGraphic(5);

                                using var qrStream =
                                    new MemoryStream(
                                        qrBytes);

                                using var image =
                                    Image.FromStream(
                                        qrStream);

                                qrBitmap =
                                    new Bitmap(image);
                            }
                        }
                    }
                    catch (QrDisabledException)
                    {
                        qrBitmap = null;
                    }
                    catch (Exception qrException)
                    {
                        // خطای QR قدیمی مانع چاپ رسید نمی‌شود، اما حتماً ثبت می‌شود.
                        _printLogger.LogWarning(
                            qrException,
                            "تولید QR قدیمی ژتون ناموفق بود. DetailId: {DetailId}, UserId: {UserId}",
                            foodReserveDetaileId, userId);
                        qrBitmap?.Dispose();
                        qrBitmap = null;
                    }

                    if (qrBitmap == null &&
                        _constantManager.GetFoodTimingPolicy().QrForPersonalTickets &&
                        detail.TicketNumber is > 0)
                    {
                        var request = httpContextAccessor.HttpContext?.Request;
                        if (request != null && request.Host.HasValue)
                        {
                            qrBitmap = CreateQrBitmap(BuildTicketQrUrl(
                                $"{request.Scheme}://{request.Host}{request.PathBase}",
                                detail.TicketNumber.Value,
                                detail.Id));
                        }
                    }

                    var foodDate = reserve.WeekStartDate.AddDays(detail.Day.Code - 1).Date;
                    var calendar = new System.Globalization.PersianCalendar();
                    var foodDateText =
                        $"{calendar.GetYear(foodDate):0000}/{calendar.GetMonth(foodDate):00}/{calendar.GetDayOfMonth(foodDate):00}";
                    var ticketRows = new[]
                    {
                        "نام: " + (fullName ?? "-"),
                        "تاریخ: " + foodDateText,
                        "روز هفته: " + (detail.Day.Title ?? "-"),
                        "وعده: " + (detail.Meal?.Title ?? "-"),
                        "غذا: " + (detail.MainFood?.Title ?? "-")
                    };

                    // درایور حرارتی ارتفاع صفحه را از PaperSize می‌خواند؛
                    // اندازهٔ متن را پیش از چاپ محاسبه می‌کنیم تا کاغذ اضافی بیرون نیاید.
                    using var rowFont = new System.Drawing.Font("Tahoma", 9, FontStyle.Regular);
                    using var numberFont = new System.Drawing.Font("Tahoma", 17, FontStyle.Bold);
                    using var measureFormat = new StringFormat(StringFormatFlags.DirectionRightToLeft);
                    using var measureBitmap = new Bitmap(1, 1);
                    measureBitmap.SetResolution(100, 100);
                    using var measureGraphics = Graphics.FromImage(measureBitmap);
                    const int paperWidth = 228; // ۵۸ میلی‌متر، در واحد صدم اینچ
                    const int horizontalMargin = 10;
                    var rowHeights = ticketRows.Select(text =>
                        Math.Max(20f, measureGraphics.MeasureString(text, rowFont,
                            paperWidth - 2 * horizontalMargin, measureFormat).Height + 3f)).ToArray();
                    var qrBlock = qrBitmap == null ? 0f : 108f;
                    var ticketHeight = (int)Math.Ceiling(16f + 16f + 30f + 8f + rowHeights.Sum() + qrBlock + 16f);

                    Action<object, PrintPageEventArgs>
                        printerPage =
                            (sender, e) =>
                            {
                                var g =
                                    e.Graphics;

                                var contentWidth = e.PageBounds.Width - 2 * horizontalMargin;
                                using var rightAlign = new StringFormat(StringFormatFlags.DirectionRightToLeft);
                                using var centerAlign = new StringFormat
                                {
                                    Alignment = StringAlignment.Center,
                                    LineAlignment = StringAlignment.Center
                                };
                                using var framePen = new Pen(Color.Black, 1.6f);

                                g.DrawRectangle(framePen, 4, 4, e.PageBounds.Width - 9, e.PageBounds.Height - 9);
                                g.DrawRectangle(Pens.Black, 8, 8, e.PageBounds.Width - 17, e.PageBounds.Height - 17);

                                var y = 14f;
                                g.DrawString("شماره ژتون", rowFont, Brushes.Black,
                                    new RectangleF(horizontalMargin, y, contentWidth, 16), centerAlign);
                                y += 16;
                                g.DrawString(detail.TicketNumber?.ToString() ?? "-", numberFont, Brushes.Black,
                                    new RectangleF(horizontalMargin, y, contentWidth, 30), centerAlign);
                                y += 32;
                                g.DrawLine(framePen, horizontalMargin, y,
                                    e.PageBounds.Width - horizontalMargin, y);
                                y += 6;
                                for (var index = 0; index < ticketRows.Length; index++)
                                {
                                    g.DrawString(ticketRows[index], rowFont, Brushes.Black,
                                        new RectangleF(horizontalMargin, y, contentWidth, rowHeights[index]), rightAlign);
                                    y += rowHeights[index];
                                }

                                if (qrBitmap != null)
                                {
                                    y += 4;
                                    g.DrawLine(Pens.Black, horizontalMargin, y,
                                        e.PageBounds.Width - horizontalMargin, y);
                                    y += 6;
                                    var qrSize = 78f;
                                    var qrX = (e.PageBounds.Width - qrSize) / 2f;
                                    g.DrawImage(qrBitmap, qrX, y, qrSize, qrSize);
                                    y += qrSize + 2;
                                    g.DrawString("اسکن تحویل", rowFont, Brushes.Black,
                                        new RectangleF(horizontalMargin, y, contentWidth, 16), centerAlign);
                                }
                            };

                    using var pd = new PrintDocument();
                    pd.PrinterSettings.PrinterName = printerName;
                    pd.PrinterSettings.PrintToFile = false;
                    pd.PrintController = new StandardPrintController();
                    pd.DocumentName = $"FoodTicket-{foodReserveDetaileId}";

                    // درایور ممکن است اندازهٔ سفارشی را نپذیرد؛ اندازهٔ اولیهٔ
                    // کاغذ نیز برای عیب‌یابی ثبت می‌شود.
                    try
                    {
                        var paper = pd.DefaultPageSettings.PaperSize;
                        if (paper != null)
                        {
                            _printLogger.LogInformation(
                                "تنظیم کاغذ ژتون. Printer: {Printer}, PaperName: {PaperName}, WidthHundredthsInch: {PaperWidth}, HeightHundredthsInch: {PaperHeight}",
                                printerName, paper.PaperName, paper.Width, paper.Height);

                            if (paper.Width > 330)
                            {
                                _printLogger.LogWarning(
                                    "عرض کاغذ چاپگر برای رسید ۵۸ میلی‌متری بزرگ است. Printer: {Printer}, PaperWidthHundredthsInch: {Width}. تنظیم درایور و Printing Preferences را بررسی کنید.",
                                    printerName, paper.Width);
                            }
                        }
                    }
                    catch (Exception paperException)
                    {
                        _printLogger.LogWarning(paperException,
                            "خواندن اندازه کاغذ از درایور پرینتر انجام نشد.");
                    }
                    pd.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);
                    pd.DefaultPageSettings.PaperSize = new PaperSize("FoodTicket58mm", paperWidth, ticketHeight);

                    var printPageExecuted = false;
                    pd.PrintPage += (s, e) =>
                    {
                        printPageExecuted = true;
                        printerPage(s, e);
                    };

                    pd.Print();

                    if (!printPageExecuted)
                        throw new InvalidOperationException(
                            "رویداد PrintPage اجرا نشد؛ هیچ محتوایی به صف چاپ تحویل داده نشد.");

                    // بازگشت Print() یعنی تحویل به چاپگر/Spooler؛
                    // چاپ فیزیکی کاغذ از داخل این API قابل تأیید نیست.
                    _printLogger.LogInformation(
                        "ژتون به صف چاپ ارسال شد (نه تأیید چاپ روی کاغذ). Server: {Server}, Printer: {Printer}, DetailId: {DetailId}, UserId: {UserId}",
                        hostName, printerName, foodReserveDetaileId, userId);

                    printedCount++;
                }
                catch (Exception ex)
                {
                    failedCount++;
                    _printLogger.LogError(
                        ex,
                        "ارسال ژتون به صف چاپ ناموفق بود. Server: {Server}, Printer: {Printer}, DetailId: {DetailId}, UserId: {UserId}",
                        hostName, printerName, foodReserveDetaileId, userId);
                    errors.Add(
                        $"ژتون {foodReserveDetaileId}: {ex.Message}");
                }
                finally
                {
                    qrBitmap?.Dispose();
                    /*
                     * این قفل فقط برای جلوگیری از چاپ هم‌زمان است؛
                     * پس بعد از پایان عملیات باید آزاد شود تا چاپ مجدد ممکن باشد.
                     */
                    _printedFoodReserveDetailIds
                        .TryRemove(
                            foodReserveDetaileId,
                            out _);
                }
            }

            if (printedCount <= 0)
            {
                return new BaseResult(
                    false,
                    errors.Any()
                        ? string.Join(
                            " | ",
                            errors)
                        : "هیچ ژتونی چاپ نشد.");
            }

            var queueMessage =
                $"{printedCount} ژتون به صف چاپ «{printerName}» روی سیستم «{hostName}» ارسال شد. " +
                "این پیام تأیید خروج کاغذ نیست؛ صف چاپ و دستگاه را بررسی کنید.";

            if (failedCount > 0)
                queueMessage += $" {failedCount} مورد نیز ناموفق بود.";

            return new BaseResult(true, queueMessage)
            {
                Model = new
                {
                    QueuedCount = printedCount,
                    FailedCount = failedCount,
                    PrinterName = printerName,
                    PrintHost = hostName,
                    PrintProcessUser = hostUser,
                    Errors = errors
                }
            };
        }

        private static string ResolveDirectPrinterName(string configured)
        {
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException(
                    "چاپ مستقیم فقط روی ویندوز پشتیبانی می‌شود.");

            var installed = PrinterSettings.InstalledPrinters.Cast<string>().ToList();
            bool IsPhysical(string name) =>
                !string.IsNullOrWhiteSpace(name) &&
                name.IndexOf("PDF", StringComparison.OrdinalIgnoreCase) < 0 &&
                name.IndexOf("XPS", StringComparison.OrdinalIgnoreCase) < 0 &&
                name.IndexOf("OneNote", StringComparison.OrdinalIgnoreCase) < 0 &&
                name.IndexOf("Fax", StringComparison.OrdinalIgnoreCase) < 0;

            if (!string.IsNullOrWhiteSpace(configured))
            {
                var match = installed.FirstOrDefault(name =>
                    string.Equals(name, configured, StringComparison.OrdinalIgnoreCase) && IsPhysical(name));
                if (match != null && new PrinterSettings { PrinterName = match }.IsValid)
                    return match;
            }

            var fallback = new PrinterSettings();
            if (fallback.IsValid && IsPhysical(fallback.PrinterName) &&
                installed.Any(name => string.Equals(name, fallback.PrinterName, StringComparison.OrdinalIgnoreCase)))
                return fallback.PrinterName;

            var physical = installed.FirstOrDefault(name =>
                IsPhysical(name) && new PrinterSettings { PrinterName = name }.IsValid);
            if (physical != null)
                return physical;

            throw new InvalidOperationException(
                "چاپگر فیزیکی برای چاپ مستقیم ژتون روی این رایانه پیدا نشد.");
        }

        private static void EnsurePrinterIsValid(string printerName)
        {
            var installed = PrinterSettings.InstalledPrinters
                .Cast<string>()
                .ToList();

            if (!installed.Any(p =>
                    string.Equals(p, printerName, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException(
                    $"چاپگر «{printerName}» برای حساب اجرای برنامه روی سرور «{Environment.MachineName}» نصب/قابل مشاهده نیست. " +
                    "نام چاپگر یا حساب IIS را بررسی کنید، یا از گزینه چاپ با پرینتر این رایانه استفاده کنید.");
            }

            var ps = new PrinterSettings { PrinterName = printerName };
            if (!ps.IsValid)
                throw new InvalidOperationException(
                    $"چاپگر «{printerName}» از دید فرایند وب معتبر نیست (IsValid=false). " +
                    "درایور، پورت و حساب اجرای برنامه را بررسی کنید.");
        }

        // public async Task PrintFoodReserveAsync(long userId, WeeklyFoodReserveDTO meal)
        //public async Task PrintFoodReserveAsync(long userId)
        //{
        //    var foodPrint = new Dima_Printer()
        //    {
        //        Id = Guid.NewGuid(),
        //        CorrelationId = Guid.NewGuid(),
        //        Employee_Id = userId,
        //        Full_Name = "مهدی آریانژاد", // می‌تونی از سشن بگیری
        //        //Full_Name = "کاربر", // می‌تونی از سشن بگیری
        //        Meal_Type = "ناهار",
        //        //Meal_Type = meal.MealTitle,
        //       // Meal_Details = $"{meal.DayTitle} | {meal.MainFood} | {meal.Dessert} | {meal.SideDish}",
        //        Meal_Details = $"سبزی پلو با ماهی",
        //        TimeStamp = DateTime.Now
        //    };

        //    await _publisher.Publish(foodPrint);
        //}
    }

}
