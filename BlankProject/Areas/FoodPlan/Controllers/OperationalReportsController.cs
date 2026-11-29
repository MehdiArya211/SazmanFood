using System.Globalization;
using Domain.Constants;
using Domain.Entities.Garrison;
using Filters;
using Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Services.SessionServices;
using BLL;

namespace Food.Areas.FoodPlan.Controllers
{
    [Area("FoodPlan")]
    public class OperationalReportsController : Controller
    {
        private readonly ApplicationContext _db;
        private readonly ISession _session;
        private static readonly PersianCalendar Persian = new();

        public OperationalReportsController(ApplicationContext db, IHttpContextAccessor accessor)
        {
            _db = db;
            _session = accessor.HttpContext!.Session;
        }

        public sealed class ReportRow
        {
            public DateTime? Date { get; init; }
            public string Name { get; init; } = "";
            public string PersonCode { get; init; } = "";
            public string Meal { get; init; } = "";
            public string Food { get; init; } = "";
            public int PrintCount { get; init; }
            public string Message { get; init; } = "";
            public string Level { get; init; } = "";
        }

        public sealed class ReportModel
        {
            public string Kind { get; init; } = "dashboard";
            public string Title { get; init; } = "";
            public DateTime FromDate { get; init; }
            public DateTime ToDate { get; init; }
            public int Reservations { get; init; }
            public int PrintedDetails { get; init; }
            public int UnprintedDetails { get; init; }
            public int Reprints { get; init; }
            public int Errors { get; init; }
            public int Delivered { get; init; }
            public int NotDelivered { get; init; }
            public int MissingPersonCodes { get; init; }
            public int InvalidDayCodes { get; init; }
            public List<ReportRow> Rows { get; init; } = new();
        }

        [HttpGet]
        [UserAuthorize(Area: "FoodPlan", Controller: "OperationalReports", Action: "Dashboard")]
        public IActionResult Dashboard(DateTime? fromDate, DateTime? toDate)
            => Build("dashboard", "داشبورد مدیریتی روزانه", fromDate, toDate);

        [HttpGet]
        [UserAuthorize(Area: "FoodPlan", Controller: "OperationalReports", Action: "Prints")]
        public IActionResult Prints(DateTime? fromDate, DateTime? toDate)
            => Build("prints", "گزارش ژتون و چاپ", fromDate, toDate);

        [HttpGet]
        [UserAuthorize(Area: "FoodPlan", Controller: "OperationalReports", Action: "Quality")]
        public IActionResult Quality(DateTime? fromDate, DateTime? toDate)
            => Build("quality", "گزارش کیفیت اطلاعات", fromDate, toDate);

        [HttpGet]
        [UserAuthorize(Area: "FoodPlan", Controller: "OperationalReports", Action: "Errors")]
        public IActionResult Errors(DateTime? fromDate, DateTime? toDate)
            => Build("errors", "گزارش خطاهای سامانه", fromDate, toDate);

        [HttpGet]
        [UserAuthorize(Area: "FoodPlan", Controller: "OperationalReports", Action: "Deliveries")]
        public IActionResult Deliveries(DateTime? fromDate, DateTime? toDate)
            => Build("deliveries", "گزارش تحویل ژتون‌های سهمیه‌ای", fromDate, toDate);

        private IActionResult Build(string kind, string title, DateTime? fromDate, DateTime? toDate)
        {
            var user = _session.GetUser();
            if (user?.IsEnabled != true || user.RoleId != RoleConstant.Admin)
                return Forbid();

            var today = FoodTimingRules.GetIranNow().Date;
            var from = (fromDate ?? today).Date;
            var to = (toDate ?? today).Date;
            if (to < from || (to - from).TotalDays > 366)
            {
                ModelState.AddModelError("", "بازه تاریخ نامعتبر است؛ حداکثر بازه مجاز ۳۶۷ روز است.");
                from = today;
                to = today;
            }

            var details = _db.FoodReserveDetails.AsNoTracking()
                .Join(
                    _db.FoodReserves.AsNoTracking(),
                    detail => detail.FoodReserveId,
                    reserve => reserve.Id,
                    (detail, reserve) => new { detail, reserve })
                .GroupJoin(
                    _db.Users.AsNoTracking(),
                    item => item.reserve.UserId,
                    account => account.Id,
                    (item, accounts) => new { item.detail, item.reserve, accounts })
                .SelectMany(
                    item => item.accounts.DefaultIfEmpty(),
                    (item, account) => new { item.detail, item.reserve, account })
                .Where(item => item.reserve.WeekStartDate < to.AddDays(1) &&
                               item.reserve.WeekEndDate >= from)
                .Select(item => new
                {
                    item.reserve.WeekStartDate,
                    DayCode = item.detail.Day.Code,
                    item.detail.PrintCount,
                    Meal = item.detail.Meal.Title,
                    Food = item.detail.MainFood != null ? item.detail.MainFood.Title : null,
                    Name = item.account != null ? item.account.Name : null,
                    PersonCode = item.account != null ? item.account.PersonCode : null
                })
                .ToList();

            var dated = details.Select(x => new
            {
                Date = x.DayCode >= 1 && x.DayCode <= 7
                    ? x.WeekStartDate.Date.AddDays(x.DayCode - 1)
                    : DateTime.MinValue,
                x.DayCode, x.PrintCount, x.Meal, x.Food, x.Name, x.PersonCode
            }).Where(x => x.Date >= from && x.Date <= to).ToList();

            var fromUtc = IranLocalToUtc(from);
            var toUtc = IranLocalToUtc(to.AddDays(1));
            var logsQuery = _db.SeriLog.AsNoTracking()
                .Where(x => x.TimeStamp >= fromUtc && x.TimeStamp < toUtc &&
                            (x.Level == "Error" || x.Level == "Fatal"));
            var deliveryRows = _db.QoutaPersons.AsNoTracking()
                .Where(token => token.IsDeleted == false &&
                                token.QoutaAllocation.QoutaAllocationDate >= from &&
                                token.QoutaAllocation.QoutaAllocationDate < to.AddDays(1))
                .Select(token => new
                {
                    QoutaAllocationDate = token.QoutaAllocation.QoutaAllocationDate,
                    MealTitle = token.QoutaAllocation.MealTitle,
                    token.FName,
                    token.LName,
                    token.PersonalCode,
                    FoodTitle = token.MainFood != null ? token.MainFood.Title : null,
                    token.IsDelivered,
                    token.DeliveredDate
                }).ToList();

            var model = new ReportModel
            {
                Kind = kind, Title = title, FromDate = from, ToDate = to,
                Delivered = deliveryRows.Count(x => x.IsDelivered),
                NotDelivered = deliveryRows.Count(x => !x.IsDelivered),
                Reservations = dated.Count,
                PrintedDetails = dated.Count(x => x.PrintCount > 0),
                UnprintedDetails = dated.Count(x => x.PrintCount == 0),
                Reprints = dated.Sum(x => Math.Max(0, x.PrintCount - 1)),
                Errors = logsQuery.Count(),
                MissingPersonCodes = dated.Count(x => !x.PersonCode.HasValue || x.PersonCode == 0),
                InvalidDayCodes = details.Count(x => x.DayCode < 1 || x.DayCode > 7)
            };

            if (kind == "prints")
                model = CopyWithRows(model, dated.OrderByDescending(x => x.Date).Select(x => new ReportRow
                {
                    Date = x.Date,
                    Name = x.Name ?? "نامشخص",
                    PersonCode = x.PersonCode?.ToString() ?? "ندارد",
                    Meal = x.Meal ?? "نامشخص",
                    Food = x.Food ?? "بدون غذای اصلی",
                    PrintCount = x.PrintCount
                }).ToList());

            if (kind == "quality")
                model = CopyWithRows(model, dated.Where(x => string.IsNullOrWhiteSpace(x.Name) || !x.PersonCode.HasValue || x.PersonCode == 0)
                    .Select(x => new ReportRow
                    {
                        Date = x.Date, Name = x.Name ?? "حساب کاربری پیدا نشد",
                        PersonCode = x.PersonCode?.ToString() ?? "ندارد", Meal = x.Meal ?? "نامشخص",
                        Food = x.Food ?? "بدون غذای اصلی"
                    }).ToList());

            if (kind == "deliveries")
                model = CopyWithRows(model, deliveryRows
                    .OrderByDescending(x => x.QoutaAllocationDate)
                    .Select(x => new ReportRow
                    {
                        Date = x.QoutaAllocationDate,
                        Name = (x.FName + " " + x.LName).Trim(),
                        PersonCode = x.PersonalCode ?? "ندارد",
                        Meal = x.MealTitle ?? "نامشخص",
                        Food = x.FoodTitle ?? "بدون غذای اصلی",
                        Message = x.IsDelivered
                            ? "تحویل‌شده" + (x.DeliveredDate.HasValue ? " - " + x.DeliveredDate.Value.ToString("HH:mm") : "")
                            : "تحویل‌نشده"
                    }).ToList());

            if (kind == "errors")
            {
                var errorLogs = logsQuery.OrderByDescending(x => x.TimeStamp).Take(500).ToList()
                    .Select(x => new ReportRow
                    {
                        Date = UtcToIranLocal(x.TimeStamp),
                        Level = x.Level ?? "Error",
                        Message = x.Exception ?? x.Message ?? "شرحی ثبت نشده است"
                    }).ToList();
                model = CopyWithRows(model, errorLogs);
            }

            if (kind == "dashboard")
                model = CopyWithRows(model, dated.GroupBy(x => new { x.Date, x.Meal, x.Food })
                    .OrderBy(x => x.Key.Date).ThenBy(x => x.Key.Meal)
                    .Select(x => new ReportRow
                    {
                        Date = x.Key.Date, Meal = x.Key.Meal ?? "نامشخص",
                        Food = x.Key.Food ?? "بدون غذای اصلی", PrintCount = x.Count()
                    }).ToList());

            return View("Index", model);
        }

        private static ReportModel CopyWithRows(ReportModel m, List<ReportRow> rows) => new()
        {
            Kind = m.Kind, Title = m.Title, FromDate = m.FromDate, ToDate = m.ToDate,
            Reservations = m.Reservations, PrintedDetails = m.PrintedDetails,
            UnprintedDetails = m.UnprintedDetails, Reprints = m.Reprints,
            Errors = m.Errors, Delivered = m.Delivered, NotDelivered = m.NotDelivered,
            MissingPersonCodes = m.MissingPersonCodes,
            InvalidDayCodes = m.InvalidDayCodes, Rows = rows
        };

        private static DateTime IranLocalToUtc(DateTime value)
        {
            var local = DateTime.SpecifyKind(value, DateTimeKind.Unspecified);
            var zone = TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");
            return TimeZoneInfo.ConvertTimeToUtc(local, zone);
        }

        private static DateTime UtcToIranLocal(DateTime value)
        {
            var utc = DateTime.SpecifyKind(value, DateTimeKind.Utc);
            var zone = TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");
            return TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
        }

        public static string PersianDate(DateTime? value)
        {
            if (!value.HasValue) return "—";
            var d = value.Value;
            return $"{Persian.GetYear(d):0000}/{Persian.GetMonth(d):00}/{Persian.GetDayOfMonth(d):00}";
        }
    }
}
