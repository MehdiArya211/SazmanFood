using System.Globalization;
using BLL;
using Filters;
using Food.Services;
using Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Utilities.Extentions;

namespace Food.Areas.Admin.Controllers;

[Area("Admin")]
[UserAuthorize(IsPublic: true)]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class PersonnelReservationsController(ApplicationContext db) : Controller
{
    public sealed record PersonRow(long Id, string Name, string Username, string PersonnelCode, string Role);
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (!PersonnelReservationAccess.Allowed(db, HttpContext))
            context.Result = StatusCode(403, "دسترسی رزرو غذا برای پرسنل را ندارید.");
        base.OnActionExecuting(context);
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? search, int page = 1, string? date = null)
    {
        search = (search ?? "").Trim().ToEnglishNumber().ToPersianCharacter() ?? string.Empty;
        if (search.Length > 100) search = search[..100];
        var today = FoodTimingRules.GetIranNow().Date;
        var start = today.AddDays(-((7 + (today.DayOfWeek - DayOfWeek.Saturday)) % 7));
        ViewBag.Dates = Enumerable.Range(0, (int)(start.AddDays(13) - today).TotalDays + 1)
            .Select(i => today.AddDays(i)).ToList();
        ViewBag.Date = date ?? today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var query = db.Users.AsNoTracking().Where(x => x.IsEnabled && x.IsDeleted == false);
        if (search.Length > 0)
            query = query.Where(x => x.Name.Contains(search) || x.Username.Contains(search) ||
                (x.PersonCode.HasValue && x.PersonCode.Value.ToString().Contains(search)));
        var count = await query.CountAsync(HttpContext.RequestAborted);
        var pages = Math.Max(1, (count + 49) / 50);
        page = Math.Clamp(page, 1, pages);
        ViewBag.Search = search; ViewBag.Page = page; ViewBag.Pages = pages;
        return View(await query.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((page - 1) * 50).Take(50)
            .Select(x => new PersonRow(x.Id, x.Name, x.Username,
                x.PersonCode.HasValue ? x.PersonCode.Value.ToString() : x.Username,
                x.Role != null ? x.Role.Title : "بدون نقش")).ToListAsync(HttpContext.RequestAborted));
    }

    [HttpGet]
    public IActionResult Open(long targetUserId, string date)
    {
        var today = FoodTimingRules.GetIranNow().Date;
        var start = today.AddDays(-((7 + (today.DayOfWeek - DayOfWeek.Saturday)) % 7));
        if (!DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var selected) || selected < today || selected > start.AddDays(13))
            return BadRequest("روز انتخاب‌شده خارج از بازه مجاز رزرو است.");
        if (!db.Users.Any(x => x.Id == targetUserId && x.IsEnabled && x.IsDeleted == false))
            return NotFound("کاربر فعال یافت نشد.");
        var offset = (int)(selected - start).TotalDays;
        return RedirectToAction("Index", "Reserve", new {
            area = "ReserveManagment", targetUserId, week = offset / 7, day = offset % 7 + 1
        });
    }
}
