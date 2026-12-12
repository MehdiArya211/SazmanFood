using Domain.Constants;
using Domain.Entities.FoodReservation;
using Food.Services;
using Infrastructure.Data;
using Filters;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Services.SessionServices;

namespace Food.Areas.Admin.Controllers;

[Area("Admin")]
[UserAuthorize(IsPublic: true)]
public sealed class FoodBlacklistController(ApplicationContext db, FoodBlacklistService service) : Controller
{
    private bool IsAdmin() => HttpContext.Session.GetUser() is { IsEnabled: true, RoleId: RoleConstant.Admin };

    [HttpGet]
    public IActionResult Index()
    {
        if (!IsAdmin()) return Forbid();
        // هر بار باز شدن صفحه، افراد تازه‌رسیده به آستانه نیز شناسایی می‌شوند.
        var users = service.IsEnabled
            ? db.FoodReserveDetails.AsNoTracking().Where(d => d.PrintCount == 0)
                .Select(d => d.FoodReserve.UserId).Distinct().ToList()
            : new List<long>();
        foreach (var id in users) service.IsBlocked(id);
        var rows = db.FoodReservationBlacklists.AsNoTracking().Where(x => x.BlockedAtUtc != null)
            .Join(db.Users.AsNoTracking(), x => x.UserId, u => u.Id,
                (x, u) => new { x.UserId, u.Name, u.Username, x.BlockedAtUtc, x.ResetAfterDetailId }).ToList()
            .Select(x => new FoodBlacklistRow(x.UserId, x.Name, x.Username,
                service.MissedCount(x.UserId, x.ResetAfterDetailId), x.BlockedAtUtc)).ToList();
        ViewBag.Threshold = service.Threshold;
        ViewBag.IsEnabled = service.IsEnabled;
        return View(rows);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult SaveSettings(int threshold, bool isEnabled)
    {
        if (!IsAdmin()) return Forbid();
        if (threshold is < 1 or > 100) return BadRequest("آستانه باید بین ۱ تا ۱۰۰ باشد.");
        var setting = db.FoodBlacklistSettings.Find(1);
        if (setting == null) db.FoodBlacklistSettings.Add(new FoodBlacklistSetting { Id = 1, Threshold = threshold, IsEnabled = isEnabled });
        else
        {
            setting.Threshold = threshold;
            setting.IsEnabled = isEnabled;
        }
        db.SaveChanges();
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Remove(long userId)
    {
        if (!IsAdmin()) return Forbid();
        service.Remove(userId);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult RemoveMany(long[] userIds, bool removeAll = false)
    {
        if (!IsAdmin()) return Forbid();
        var ids = removeAll
            ? db.FoodReservationBlacklists.Where(x => x.BlockedAtUtc != null).Select(x => x.UserId).ToList()
            : (userIds ?? Array.Empty<long>()).Where(x => x > 0).Distinct().ToList();
        foreach (var id in ids) service.Remove(id);
        TempData["Success"] = ids.Count == 0 ? "موردی برای حذف انتخاب نشده است." : $"{ids.Count} نفر از فهرست سیاه حذف شدند.";
        return RedirectToAction(nameof(Index));
    }

    public record FoodBlacklistRow(long UserId, string Name, string Username, int Missed, DateTime? BlockedAtUtc);
}
