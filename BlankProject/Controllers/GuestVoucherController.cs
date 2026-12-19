using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Domain.Constants;
using Domain.Entities;
using Food.Hubs.ZP;
using Food.Services;
using Filters;
using Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Services.SessionServices;
using Utilities.Extentions;

namespace Food.Controllers;

[Route("GuestVoucher")]
public sealed class GuestVoucherController : Controller
{
    private readonly GuestVoucherService vouchers;
    private readonly ApplicationContext db;
    private readonly FaceKioskIdentity kioskIdentity;
    private static readonly ConcurrentDictionary<string, (int Count, DateTime Until)> Failures = new();

    public GuestVoucherController(GuestVoucherService vouchers, ApplicationContext db, FaceKioskIdentity kioskIdentity)
    {
        this.vouchers = vouchers;
        this.db = db;
        this.kioskIdentity = kioskIdentity;
    }

    [HttpGet("Prefixes")]
    [UserAuthorize(Area: "AuthSystem", Controller: "Roles", Action: "Index")]
    public IActionResult Prefixes()
    {
        if (HttpContext.Session.GetUser()?.RoleId != RoleConstant.Admin) return Forbid();
        var known = db.GuestExtraFoodRequests.AsNoTracking().Where(r => r.IsDeleted != true)
            .Select(r => new { r.OrgId, r.OrgTitle }).ToList()
            .GroupBy(r => r.OrgId).Select(g => (OrgId: g.Key, OrgTitle: g.First().OrgTitle)).ToList();
        ViewBag.Organizations = known;
        ViewBag.Prefixes = db.GuestVoucherOrgPrefixes.AsNoTracking().ToDictionary(x => x.OrgId, x => x.Prefix);
        return View();
    }

    [HttpPost("Prefixes")]
    [ValidateAntiForgeryToken]
    [UserAuthorize(Area: "AuthSystem", Controller: "Roles", Action: "Index")]
    public IActionResult SavePrefix(int orgId, string prefix)
    {
        if (HttpContext.Session.GetUser()?.RoleId != RoleConstant.Admin) return Forbid();
        if (orgId <= 0 || !Regex.IsMatch(prefix ?? "", "^[0-9]{2}$"))
            return Json(new { status = false, message = "شناسهٔ معاونت و کد دو رقمی معتبر وارد کنید." });
        if (!db.GuestExtraFoodRequests.Any(r => r.OrgId == orgId && r.IsDeleted != true))
            return Json(new { status = false, message = "برای این شناسه درخواست مهمان یافت نشد؛ شناسهٔ معاونت را بررسی کنید." });
        if (db.GuestVoucherOrgPrefixes.Any(x => x.Prefix == prefix && x.OrgId != orgId))
            return Json(new { status = false, message = "این دو رقم قبلاً برای معاونت دیگری ثبت شده است." });
        var existing = db.GuestVoucherOrgPrefixes.Find(orgId);
        if (existing == null) db.GuestVoucherOrgPrefixes.Add(new GuestVoucherOrgPrefix { OrgId = orgId, Prefix = prefix });
        else
        {
            if (existing.Prefix != prefix && db.GuestVoucherCodes
                .Join(db.GuestExtraFoodRequests, x => x.RequestId, r => r.Id,
                    (x, r) => new { x.ExpiresAtUtc, x.RedeemedAtUtc, r.OrgId })
                .Any(x => x.OrgId == orgId && x.RedeemedAtUtc == null && x.ExpiresAtUtc > DateTime.UtcNow))
                return Json(new { status = false, message = "تا زمانی که کد معتبر و استفاده‌نشده وجود دارد، پیش‌شمارهٔ این معاونت قابل تغییر نیست." });
            existing.Prefix = prefix;
        }
        try { db.SaveChanges(); }
        catch (DbUpdateException)
        {
            return Json(new { status = false, message = "پیش‌شمارهٔ تکراری است یا ذخیره با خطا همراه شد." });
        }
        return Json(new { status = true, message = "پیش‌شمارهٔ معاونت ذخیره شد." });
    }

    [HttpGet("Codes/{id:long}")]
    [UserAuthorize(Area: "FoodPlan", Controller: "GuestExtraFoodRequest", Action: "Index")]
    public IActionResult Codes(long id)
    {
        var result = vouchers.GetCodes(id);
        return Json(new { status = result.Ok, message = result.Message, codes = result.Codes, serviceDateFa = BLL.FoodTimingRules.GetIranNow().ToPersianDateTime() });
    }

    [HttpPost("Codes/{id:long}")]
    [ValidateAntiForgeryToken]
    [UserAuthorize(Area: "FoodPlan", Controller: "GuestExtraFoodRequest", Action: "Index")]
    public IActionResult IssueCodes(long id)
    {
        var result = vouchers.IssueCodes(id);
        return Json(new { status = result.Ok, message = result.Message, codes = result.Codes });
    }

    [HttpPost("Bulk/{id:long}")]
    [ValidateAntiForgeryToken]
    [UserAuthorize(Area: "FoodPlan", Controller: "GuestExtraFoodRequest", Action: "Index")]
    public IActionResult PrintBulk(long id, string paperSize = "A5")
    {
        var result = vouchers.PrintBulk(id, paperSize);
        return result.Ok ? View("Ticket", result.Ticket) :
            Conflict(new { status = false, message = result.Message });
    }

    // دسترسی مهمان بدون نشست کاربری فقط در مرورگر جفت‌شده با همان کیوسک مجاز است.
    [HttpPost("Redeem")]
    [ValidateAntiForgeryToken]
    public IActionResult Redeem(string code)
    {
        if (!kioskIdentity.TryGet(HttpContext, out var kioskId) ||
            HttpContext.Session.GetInt32("FaceLoginKioskId") != kioskId)
            return StatusCode(403, new { status = false, message = "این مرورگر به کیوسک معتبر وصل نیست؛ از مسئول دستگاه کمک بگیرید." });

        var key = $"{kioskId}:{HttpContext.Connection.RemoteIpAddress}";
        var now = DateTime.UtcNow;
        if (Failures.TryGetValue(key, out var attempts) && attempts.Until > now && attempts.Count >= 5)
            return StatusCode(429, new { status = false, message = "تلاش‌های ناموفق زیاد بود. چاپ با کد در این کیوسک تا ۲۴ ساعت پس از اولین تلاش ناموفق غیرفعال است." });

        var result = vouchers.Redeem(code, kioskId);
        if (result.Ok)
        {
            return View("Ticket", result.Ticket);
        }
        Failures.AddOrUpdate(key, _ => (1, now.AddHours(24)), (_, previous) =>
            previous.Until < now ? (1, now.AddHours(24)) : (previous.Count + 1, previous.Until));
        return BadRequest(new { status = false, message = result.Message });
    }

    [HttpGet("Scan")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Scan(string kind, long id, string key)
    {
        var result = vouchers.ConsumeQr(kind, id, key);
        return View("ScanResult", result);
    }
}
