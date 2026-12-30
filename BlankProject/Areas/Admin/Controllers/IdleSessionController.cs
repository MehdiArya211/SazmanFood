using Domain.Constants;
using Filters;
using Food.Services.IdleSessions;
using Microsoft.AspNetCore.Mvc;
using Services.SessionServices;

namespace Food.Areas.Admin.Controllers;

[Area("Admin")]
[UserAuthorize(IsPublic: true, CheckPasswordChange: false)]
[AutoValidateAntiforgeryToken]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class IdleSessionController(IdleSessionService service) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Status()
    {
        if (HttpContext.Session.GetUser()?.IsEnabled != true) return Unauthorized();
        if (!IdleSessionService.AppliesTo(HttpContext))
            return Json(new { enabled = false, seconds = 0, remainingMs = 0L });
        var policy = await service.Policy(HttpContext.RequestAborted);
        var remaining = Math.Max(0, policy.Seconds * 1000L -
            (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - service.LastActivity(HttpContext)));
        return Json(new { enabled = policy.Enabled, seconds = policy.Seconds, remainingMs = remaining });
    }

    [HttpPost]
    public async Task<IActionResult> Activity()
    {
        if (HttpContext.Session.GetUser()?.IsEnabled != true) return Unauthorized();
        if (!IdleSessionService.AppliesTo(HttpContext))
            return Json(new { enabled = false, seconds = 0, remainingMs = 0L });
        service.Touch(HttpContext);
        var policy = await service.Policy(HttpContext.RequestAborted);
        return Json(new { enabled = policy.Enabled, seconds = policy.Seconds, remainingMs = policy.Seconds * 1000L });
    }

    [HttpPost]
    public async Task<IActionResult> Save(bool enabled, int seconds = 60)
    {
        var user = HttpContext.Session.GetUser();
        if (user?.RoleId != RoleConstant.Admin || !user.IsEnabled ||
            HttpContext.Session.GetInt32("ImpersonationAdminId").HasValue) return StatusCode(403);
        if (!ModelState.IsValid || seconds < 10 || seconds > 86400)
            return BadRequest("زمان خروج باید بین ۱۰ تا ۸۶۴۰۰ ثانیه باشد.");
        await service.Save(enabled, seconds, HttpContext.RequestAborted);
        if (IdleSessionService.AppliesTo(HttpContext)) service.Touch(HttpContext);
        TempData["IdleSessionSaved"] = "تنظیمات خروج خودکار ورود با چهره ذخیره شد.";
        return Redirect(Url.Action("Index", "QuotaControl", new { area = "Admin" }) + "#general-system-settings");
    }
}
