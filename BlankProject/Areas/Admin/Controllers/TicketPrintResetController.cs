using System.Data;
using BLL;
using Domain.Constants;
using Filters;
using Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Services.SessionServices;
using Utilities.Extentions;

namespace Food.Areas.Admin.Controllers;

[Area("Admin")]
[UserAuthorize(IsPublic: true)]
[AutoValidateAntiforgeryToken]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class TicketPrintResetController(ApplicationContext db, ILogger<TicketPrintResetController> logger) : Controller
{
    public sealed record PersonRow(long Id, string Name, string Code);
    public sealed record TicketRow(long Id, DateTime Date, string Meal, string Food, int PrintCount, long? TicketNumber);
    public sealed class PageModel
    {
        public string Search { get; set; } = "";
        public int Page { get; set; } = 1;
        public int Pages { get; set; } = 1;
        public long? UserId { get; set; }
        public string Name { get; set; } = "";
        public List<PersonRow> People { get; set; } = new();
        public List<TicketRow> Tickets { get; set; } = new();
    }

    private bool Allowed()
    {
        var user = HttpContext.Session.GetUser();
        if (user?.IsEnabled != true || HttpContext.Session.GetString("VerifiedFaceLogin") == "true" ||
            HttpContext.Session.GetInt32("ImpersonationAdminId").HasValue) return false;
        return user.RoleId == RoleConstant.Admin || (user.RoleId.HasValue &&
            db.RoleMenus.AsNoTracking().Any(x => x.RoleId == user.RoleId.Value &&
                x.Menu.IsEnabled && x.Menu.IsDeleted == false && x.Menu.HasLink &&
                x.Menu.Area != null && x.Menu.Area.ToLower() == "admin" &&
                x.Menu.Controller != null && x.Menu.Controller.ToLower() == "ticketprintreset" &&
                x.Menu.Action != null && x.Menu.Action.ToLower() == "index"));
    }

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (!Allowed()) context.Result = StatusCode(403, "دسترسی ریست شمارنده چاپ را ندارید.");
        base.OnActionExecuting(context);
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? search, long? userId = null, int page = 1)
    {
        search = (search ?? "").ToEnglishNumber().ToPersianCharacter() ?? "";
        if (search.Length > 100) search = search[..100];
        var model = new PageModel { Search = search, UserId = userId };
        var users = db.Users.AsNoTracking().Where(x => x.IsDeleted == false);
        if (search.Length > 0) users = users.Where(x => x.Name.Contains(search) || x.Username.Contains(search) ||
            (x.PersonCode.HasValue && x.PersonCode.Value.ToString().Contains(search)));
        var count = await users.CountAsync(HttpContext.RequestAborted);
        model.Pages = Math.Max(1, (count + 49) / 50); model.Page = Math.Clamp(page, 1, model.Pages);
        model.People = await users.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((model.Page - 1) * 50).Take(50)
            .Select(x => new PersonRow(x.Id, x.Name, x.PersonCode.HasValue ? x.PersonCode.Value.ToString() : x.Username))
            .ToListAsync(HttpContext.RequestAborted);
        if (userId.HasValue)
        {
            var person = await db.Users.AsNoTracking().Where(x => x.Id == userId.Value && x.IsDeleted == false)
                .Select(x => new { x.Name, x.Username }).SingleOrDefaultAsync(HttpContext.RequestAborted);
            if (person == null) return NotFound("کاربر یافت نشد.");
            model.Name = person.Name + " (" + person.Username + ")";
            model.Tickets = await db.FoodReserveDetails.AsNoTracking()
                .Where(x => x.FoodReserve.UserId == userId.Value && x.Day.Code >= 1 && x.Day.Code <= 7 &&
                    (x.PrintCount > 0 || x.TicketDate.HasValue))
                .OrderByDescending(x => x.FoodReserve.WeekStartDate).ThenByDescending(x => x.Day.Code)
                .ThenBy(x => x.MealId)
                .Select(x => new TicketRow(x.Id,
                    x.TicketDate ?? x.FoodReserve.WeekStartDate.AddDays(x.Day.Code - 1),
                    x.Meal.Title, x.MainFood != null ? x.MainFood.Title : "بدون غذای اصلی", x.PrintCount, x.TicketNumber))
                .ToListAsync(HttpContext.RequestAborted);
        }
        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Reset(long id, long userId, int expectedCount, string? reason)
    {
        reason = reason?.Trim();
        if (!ModelState.IsValid || id <= 0 || userId <= 0 || expectedCount <= 0 ||
            string.IsNullOrWhiteSpace(reason) || reason.Length > 300)
            return BadRequest("ژتون و علت ریست (حداکثر ۳۰۰ نویسه) را مشخص کنید.");
        var strategy = db.Database.CreateExecutionStrategy();
        var changed = await strategy.ExecuteAsync(async () =>
        {
            await db.Database.OpenConnectionAsync(HttpContext.RequestAborted);
            try
            {
                await using var command = db.Database.GetDbConnection().CreateCommand();
                command.CommandText = """
                    UPDATE d SET PrintCount=0,
                        TicketDate=COALESCE(d.TicketDate,CONVERT(date,DATEADD(day,day.Code-1,r.WeekStartDate)))
                    FROM dbo.FoodReserveDetails d
                    JOIN dbo.FoodReserves r ON r.Id=d.FoodReserveId
                    JOIN dbo.Days day ON day.Id=d.DayId
                    WHERE d.Id=@id AND r.UserId=@user AND d.PrintCount=@expected AND d.PrintCount>0;
                    SELECT @@ROWCOUNT;
                    """;
                foreach (var item in new[] { ("@id", id), ("@user", userId), ("@expected", (long)expectedCount) })
                {
                    var parameter = command.CreateParameter();
                    parameter.ParameterName = item.Item1; parameter.DbType = DbType.Int64; parameter.Value = item.Item2;
                    command.Parameters.Add(parameter);
                }
                return Convert.ToInt32(await command.ExecuteScalarAsync(HttpContext.RequestAborted));
            }
            finally { await db.Database.CloseConnectionAsync(); }
        });
        if (changed == 1)
        {
            logger.LogWarning("Ticket print count reset. ActorId: {ActorId}, UserId: {UserId}, DetailId: {DetailId}, PreviousCount: {PreviousCount}, Reason: {Reason}",
                HttpContext.Session.GetUser()!.Id, userId, id, expectedCount, reason);
            TempData["PrintResetSuccess"] = "شمارنده چاپ این ژتون صفر شد؛ کاربر می‌تواند همان ژتون را دوباره چاپ کند.";
        }
        else TempData["PrintResetError"] = "شمارنده تغییر کرده یا ژتون پیدا نشد؛ فهرست را بررسی و دوباره اقدام کنید.";
        return RedirectToAction(nameof(Index), new { userId });
    }
}
