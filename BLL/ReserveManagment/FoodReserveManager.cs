using Domain.Entities.FoodReservation;
using DTO.Base;
using DTO.Entities.FoodReservation;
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
        private static readonly object PrintDiagnosticLock = new();

        public FoodReserveManager(
            DbContexts context,
            IHttpContextAccessor httpContextAccessor,
            IFoodReserveDetailManager foodReserveDetailManager,
            IOptions<PrinterOptions> printerOptions,
            ILogger<FoodReserveManager> printLogger,
            IWebHostEnvironment webEnvironment) : base(context, httpContextAccessor)
        {
            this.httpContextAccessor = httpContextAccessor;
            Session = httpContextAccessor.HttpContext?.Session;
            _foodReserveDetailManager = foodReserveDetailManager;
            _printLogger = printLogger;
            _webEnvironment = webEnvironment;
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
                int diff = (7 + (now.DayOfWeek - DayOfWeek.Saturday)) % 7;
                model.WeekStartDate = now.AddDays(-diff).Date;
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

            var slots = editableSlots.ToHashSet();
            if (model.Details.Any(x => !slots.Contains((x.DayId, x.MealId))) ||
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
                         x.WeekStartDate == model.WeekStartDate.Date &&
                         x.WeekEndDate == model.WeekEndDate.Date)
                    .FirstOrDefault();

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
                    var allExisting = UOW.FoodReserveDetail.Get(
                        x => x.FoodReserveId == existing.Id)
                        .ToList();
                    var editableExisting = allExisting
                        .Where(x => slots.Contains((x.DayId, x.MealId)) && x.PrintCount == 0)
                        .ToList();

                    // ژتون چاپ‌شده هرگز با حذف انتخاب از فرم یا تغییر غذا جایگزین نمی‌شود.
                    if (allExisting.Any(x => x.PrintCount > 0 &&
                        slots.Contains((x.DayId, x.MealId)) &&
                         newDetails.Any(d => d.DayId == x.DayId && d.MealId == x.MealId &&
                             (d.MainFoodId != x.MainFoodId || d.DessertId != x.DessertId ||
                              d.SideDishId != x.SideDishId))))
                        return new BaseResult(false, "ژتون این وعده قبلاً چاپ شده و غذای آن قابل تغییر یا حذف نیست.");

                    if (newDetails.Count == 0 && editableExisting.Count == 0)
                        return new BaseResult(false, "غذایی برای تغییر انتخاب نشده است.");

                    var incoming = newDetails.ToDictionary(
                        x => (x.DayId, x.MealId));

                    // مقدار یکسانِ ارسالی برای ژتون چاپ‌شده نیز نباید دوباره درج شود.
                    foreach (var printed in allExisting.Where(x => x.PrintCount > 0))
                        incoming.Remove((printed.DayId, printed.MealId));

                    foreach (var oldDetail in editableExisting)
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
                        else
                        {
                            // صرفاً وعده حذف‌شده از فرم و هنوز قابل‌ویرایش.
                            UOW.FoodReserveDetail.Remove(oldDetail);
                        }
                    }

                    foreach (var newDetail in incoming.Values)
                    {
                        newDetail.FoodReserveId = existing.Id;
                        UOW.FoodReserveDetail.Add(newDetail);
                    }

                    if (newDetails.Count == 0 && allExisting.Count == editableExisting.Count)
                        UOW.FoodReserve.Remove(existing);
                }

                // همه حذف‌ها و درج‌ها در یک SaveChanges دیتابیس انجام می‌شوند.
                // EF Core تغییرات یک SaveChanges را به صورت تراکنشی ذخیره می‌کند.
                var success = UOW.Commit();
                if (success) transaction.Commit();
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
            if (userId <= 0 || dayId <= 0 || (mealId.HasValue && mealId.Value <= 0))
                return new BaseResult(false, "اطلاعات لغو رزرو معتبر نیست.");

            try
            {
                var strategy = _db.Database.CreateExecutionStrategy();
                return strategy.Execute(() =>
                {
                    using var transaction = _db.Database.BeginTransaction(IsolationLevel.Serializable);
                    var reserve = _db.FoodReserves.FirstOrDefault(x =>
                        x.UserId == userId &&
                        x.WeekStartDate == weekStartDate.Date &&
                        x.WeekEndDate == weekStartDate.Date.AddDays(6));
                    if (reserve == null)
                        return new BaseResult(false, "رزروی برای لغو پیدا نشد.");

                    var matchingDetails = _db.FoodReserveDetails
                        .Where(x => x.FoodReserveId == reserve.Id && x.DayId == dayId &&
                                    (!mealId.HasValue || x.MealId == mealId.Value))
                        .ToList();
                    if (matchingDetails.Count == 0)
                        return new BaseResult(false, "برای این وعده یا روز رزروی ثبت نشده است.");
                    if (mealId.HasValue && matchingDetails.Any(x => x.PrintCount > 0))
                        return new BaseResult(false, "رزروی که ژتون آن چاپ شده قابل لغو نیست.");

                    // در لغو روز، وعده‌هایی که ژتون‌شان چاپ شده حفظ می‌شوند و
                    // باقی وعده‌های قابل لغو حذف می‌شوند.
                    var details = matchingDetails.Where(x => x.PrintCount == 0).ToList();
                    if (details.Count == 0)
                        return new BaseResult(false, "همه ژتون‌های این روز چاپ شده‌اند و قابل لغو نیستند.");

                    var dayCode = _db.Days.AsNoTracking()
                        .Where(x => x.Id == dayId)
                        .Select(x => (int?)x.Code)
                        .FirstOrDefault();
                    if (!dayCode.HasValue || dayCode.Value < 1 || dayCode.Value > 7)
                        return new BaseResult(false, "روز رزرو معتبر نیست.");

                    var cancelledDetailIds = details.Select(d => d.Id).ToArray();
                    var hasRemainingDetails = _db.FoodReserveDetails.Any(x =>
                        x.FoodReserveId == reserve.Id && !cancelledDetailIds.Contains(x.Id));
                    _db.FoodReserveDetails.RemoveRange(details);
                    if (!hasRemainingDetails)
                        _db.FoodReserves.Remove(reserve);

                    _db.SaveChanges();
                    transaction.Commit();
                    return new BaseResult(true, mealId.HasValue
                        ? "رزرو این وعده لغو شد."
                        : matchingDetails.Any(x => x.PrintCount > 0)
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

        public List<FoodReserveDetail> GetFoodReserveDetail(long userId)
        {
            var today = FoodTimingRules.GetIranNow().Date;

            // گرفتن رزرو هفته جاری با متد GetDTO
            var reserve = UOW.FoodReserve.GetDTO<FoodReserveDTO>(
                selector: f => new FoodReserveDTO
                {
                    Id = f.Id,
                    UserId = f.UserId,
                    WeekStartDate = f.WeekStartDate,
                    WeekEndDate = f.WeekEndDate
                },
                filter: f => f.UserId == userId
                            && f.WeekStartDate <= today
                            && f.WeekEndDate >= today
            ).FirstOrDefault();

            if (reserve == null)
                return new List<FoodReserveDetail>();

            // گرفتن جزئیات رزرو مربوط به این رزرو
            var reservDetail = UOW.FoodReserveDetail.Get(
                filter: x => x.FoodReserveId == reserve.Id,
                includeExpressions: q => q
                    .Include(x => x.Day)
                    .Include(x => x.Meal)
                    .Include(x => x.MainFood)
                    .Include(x => x.Dessert)
            ).ToList();



            return reservDetail;
        }

        public async Task<List<WeeklyFoodReserveDTO>> GetWeeklyFoodReserve(long userId)
        {
            var today = FoodTimingRules.GetIranNow().Date;

            // گرفتن رزرو هفته جاری با متد GetDTO
            var reserve = UOW.FoodReserve.GetDTO<FoodReserveDTO>(
                selector: f => new FoodReserveDTO
                {
                    Id = f.Id,
                    UserId = f.UserId,
                    WeekStartDate = f.WeekStartDate,
                    WeekEndDate = f.WeekEndDate
                },
                filter: f => f.UserId == userId
                            && f.WeekStartDate <= today
                            && f.WeekEndDate >= today
            ).FirstOrDefault();

            if (reserve == null)
                return new List<WeeklyFoodReserveDTO>();

            // گرفتن جزئیات رزرو مربوط به این رزرو
            var reservDetail = UOW.FoodReserveDetail.Get(
                filter: x => x.FoodReserveId == reserve.Id,
                includeExpressions: q => q
                    .Include(x => x.Day)
                    .Include(x => x.Meal)
                    .Include(x => x.MainFood)
                    .Include(x => x.Dessert)
                    .Include(x => x.SideDish)
            ).ToList();

            // ساخت لیست خروجی بر اساس جزئیات
            var list = reservDetail.Select(d => new WeeklyFoodReserveDTO
            {
                Date = reserve.WeekStartDate.AddDays(d.Day.Code - 1),
                DayTitle = d.Day?.Title ?? "-",
                FoodReserveDetaileId = d.Id,
                PrintCount = d.PrintCount,
                TicketNumber = d.TicketNumber,
                MealId = d.MealId,
                MealTitle = d.Meal?.Title ?? "-",
                MainFood = d.MainFood?.Title ?? "-",
                Dessert = d.Dessert?.Title ?? "-",
                SideDish = d.SideDish?.Title ?? "-"
            }).ToList();

            return list;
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

UPDATE d SET d.PrintCount = d.PrintCount + 1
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

        private static readonly ConcurrentDictionary<long, byte> _printedFoodReserveDetailIds = new();

        public async Task<BaseResult> PrintFoodReserveAsync(
            List<long> foodReserveDetaileIds,
            long userId,
            string fullName
        )
        {
            if (foodReserveDetaileIds == null ||
                !foodReserveDetaileIds.Any())
            {
                return new BaseResult(
                    false,
                    "هیچ ژتونی برای چاپ انتخاب نشده است.");
            }

            var printerName = _configuredPrinterName;
            var hostName = Environment.MachineName;
            var hostUser = Environment.UserName;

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

                    var title =
                        "ژتون غذا";

                    var printDate =
                        "تاریخ چاپ: " +
                        DateTime.Now
                            .ToPersianDateTime();

                    var userInfo =
                        "کاربر: " +
                        (fullName ?? "-");

                    var mealType =
                        "وعده: " +
                        (detail.Meal?.Title ??
                         "-");

                    var mealDetails =
                        $"جزئیات: {detail.Day?.Title ?? "-"} | " +
                        $"{detail.MainFood?.Title ?? "-"} | " +
                        $"{detail.Dessert?.Title ?? "-"} | " +
                        $"{detail.SideDish?.Title ?? "-"}";

                    var tokenNo =
                        "شماره ژتون: " +
                        (detail.TicketNumber?.ToString() ?? "-") +
                        " | نوبت چاپ: " + detail.PrintCount;

                    Action<object, PrintPageEventArgs>
                        printerPage =
                            (sender, e) =>
                            {
                                var g =
                                    e.Graphics;

                                using var font =
                                    new System.Drawing.Font(
                                        "Tahoma",
                                        10);

                                using var boldFont =
                                    new System.Drawing.Font(
                                        "Tahoma",
                                        11,
                                        FontStyle.Bold);

                                using var titleFont =
                                    new System.Drawing.Font(
                                        "Tahoma",
                                        14,
                                        FontStyle.Bold);

                                var pageWidth =
                                    e.PageBounds.Width;

                                const int margin = 1;

                                var contentWidth =
                                    pageWidth -
                                    2 * margin;

                                using var rightAlign =
                                    new StringFormat(
                                        StringFormatFlags
                                            .DirectionRightToLeft);

                                using var centerAlign =
                                    new StringFormat
                                    {
                                        Alignment =
                                            StringAlignment
                                                .Center,
                                        LineAlignment =
                                            StringAlignment
                                                .Center
                                    };

                                var startY =
                                    margin;

                                var offset =
                                    0;

                                g.DrawString(
                                    title,
                                    titleFont,
                                    Brushes.Black,
                                    new RectangleF(
                                        margin,
                                        startY + offset,
                                        contentWidth,
                                        35),
                                    centerAlign);

                                offset += 35;

                                g.DrawLine(
                                    Pens.Black,
                                    margin,
                                    startY + offset,
                                    pageWidth - margin,
                                    startY + offset);

                                offset += 10;

                                g.DrawString(
                                    tokenNo,
                                    boldFont,
                                    Brushes.Black,
                                    new RectangleF(
                                        margin,
                                        startY + offset,
                                        contentWidth,
                                        20),
                                    rightAlign);

                                offset += 20;

                                g.DrawString(
                                    printDate,
                                    font,
                                    Brushes.Black,
                                    new RectangleF(
                                        margin,
                                        startY + offset,
                                        contentWidth,
                                        20),
                                    rightAlign);

                                offset += 20;

                                g.DrawString(
                                    userInfo,
                                    font,
                                    Brushes.Black,
                                    new RectangleF(
                                        margin,
                                        startY + offset,
                                        contentWidth,
                                        20),
                                    rightAlign);

                                offset += 20;

                                g.DrawString(
                                    mealType,
                                    font,
                                    Brushes.Black,
                                    new RectangleF(
                                        margin,
                                        startY + offset,
                                        contentWidth,
                                        20),
                                    rightAlign);

                                offset += 20;

                                g.DrawString(
                                    mealDetails,
                                    font,
                                    Brushes.Black,
                                    new RectangleF(
                                        margin,
                                        startY + offset,
                                        contentWidth,
                                        60),
                                    rightAlign);

                                offset += 55;

                                if (qrBitmap != null)
                                {
                                    const int qrSize =
                                        120;

                                    var qrX =
                                        margin +
                                        Math.Max(
                                            0,
                                            (contentWidth -
                                             qrSize) / 2);

                                    g.DrawImage(
                                        qrBitmap,
                                        new Rectangle(
                                            qrX,
                                            startY + offset,
                                            qrSize,
                                            qrSize));

                                    offset +=
                                        qrSize + 4;

                                    g.DrawString(
                                        "برای تحویل غذا اسکن شود",
                                        font,
                                        Brushes.Black,
                                        new RectangleF(
                                            margin,
                                            startY + offset,
                                            contentWidth,
                                            22),
                                        centerAlign);

                                    offset += 25;
                                }

                                g.DrawLine(
                                    Pens.Black,
                                    margin,
                                    startY + offset,
                                    pageWidth - margin,
                                    startY + offset);

                                offset += 10;

                                g.DrawString(
                                    "نوش جان!",
                                    boldFont,
                                    Brushes.Black,
                                    new RectangleF(
                                        margin,
                                        startY + offset,
                                        contentWidth,
                                        25),
                                    centerAlign);

                                offset += 25;

                                g.DrawRectangle(
                                    Pens.Black,
                                    margin,
                                    margin,
                                    pageWidth -
                                    2 * margin,
                                    offset);
                            };

                    using var pd = new PrintDocument();
                    pd.PrinterSettings.PrinterName = printerName;
                    pd.PrinterSettings.PrintToFile = false;
                    pd.PrintController = new StandardPrintController();
                    pd.DocumentName = $"FoodTicket-{foodReserveDetaileId}";

                    // اندازه کاغذ از درایور تنظیم‌شده روی سرور خوانده می‌شود.
                    // اگر درایور روی A4 باشد، خروجی حرارتی ممکن است
                    // بریده، بسیار بلند یا به مقصد اشتباه ارسال شود.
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
