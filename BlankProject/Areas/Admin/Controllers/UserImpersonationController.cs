using System.Security.Cryptography;
using System.Text;
using BLL.Interface;
using Domain.Constants;
using DTO.User;
using Filters;
using Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Services.SessionServices;
using Utilities;
using Utilities.Extentions;

namespace Food.Areas.Admin.Controllers;

[Area("Admin")]
[UserAuthorize(IsPublic: true)]
public sealed class UserImpersonationController(
    ApplicationContext db, IAuthManager auth, ILogger<UserImpersonationController> logger) : Controller
{
    private const string OriginalAdminKey = "ImpersonationAdminId";
    private const string FailedAttemptsKey = "ImpersonationFailedAttempts";

    [HttpGet]
    public IActionResult Index()
    {
        var current = HttpContext.Session.GetUser();
        if (current?.RoleId != RoleConstant.Admin || !current.IsEnabled ||
            HttpContext.Session.GetInt32(OriginalAdminKey).HasValue)
            return Forbid();
        return View();
    }

    [HttpGet]
    public async Task<IActionResult> Users(string? search, int page = 1)
    {
        var current = HttpContext.Session.GetUser();
        if (current?.RoleId != RoleConstant.Admin || !current.IsEnabled ||
            HttpContext.Session.GetInt32(OriginalAdminKey).HasValue)
            return Forbid();

        page = Math.Clamp(page, 1, 100000);
        search = search?.Trim().ToEnglishNumber().ToPersianCharacter();
        if (search?.Length > 100) return BadRequest();
        var query = db.Users.AsNoTracking().Where(x => x.IsDeleted != true && x.RoleId != RoleConstant.Admin);
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(x => x.Name.Contains(search) || x.Username.Contains(search) ||
                (x.PersonCode.HasValue && x.PersonCode.Value.ToString().Contains(search)));
        var count = await query.CountAsync();
        var users = await query.OrderBy(x => x.Name).ThenBy(x => x.Id)
            .Skip((page - 1) * 20).Take(20)
            .Select(x => new { x.Id, fullName = x.Name, x.Username, x.PersonCode,
                role = x.Role.Title, x.IsEnabled }).ToListAsync();
        return Json(new { users, count, page, pageSize = 20 });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Start(long targetId, string adminPassword)
    {
        var current = HttpContext.Session.GetUser();
        if (current?.RoleId != RoleConstant.Admin || !current.IsEnabled ||
            HttpContext.Session.GetInt32(OriginalAdminKey).HasValue)
            return Forbid();

        if (targetId <= 0 || string.IsNullOrWhiteSpace(adminPassword))
        {
            ModelState.AddModelError("", "کاربر مقصد و رمز مدیر را وارد کنید.");
            return View("Index");
        }
        if (HttpContext.Session.GetInt32(FailedAttemptsKey) >= 5)
        {
            ModelState.AddModelError("", "تلاش‌های ناموفق بیش از حد است. از حساب خارج شوید و دوباره وارد شوید.");
            return View("Index");
        }

        var admin = db.Users.AsNoTracking().SingleOrDefault(x =>
            x.Id == current.Id && x.RoleId == RoleConstant.Admin && x.IsEnabled && x.IsDeleted != true);
        var calculated = adminPassword.GetHash();
        if (admin == null || string.IsNullOrEmpty(admin.Password) ||
            !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(calculated), Encoding.UTF8.GetBytes(admin.Password)))
        {
            HttpContext.Session.SetInt32(FailedAttemptsKey,
                (HttpContext.Session.GetInt32(FailedAttemptsKey) ?? 0) + 1);
            logger.LogWarning("Impersonation rejected for AdminId {AdminId}", current.Id);
            ModelState.AddModelError("", "رمز مدیر صحیح نیست.");
            return View("Index");
        }

        var target = db.Users.AsNoTracking()
            .Where(x => x.Id == targetId && x.IsEnabled && x.IsDeleted != true &&
                x.RoleId != RoleConstant.Admin)
            .Select(UserSessionDTO.Selector).SingleOrDefault();
        if (target == null)
        {
            ModelState.AddModelError("", "کاربر مقصد یافت نشد یا حساب او فعال نیست.");
            return View("Index");
        }
        HttpContext.Session.Remove(FailedAttemptsKey);

        if (current.Id > int.MaxValue) return BadRequest("شناسه مدیر معتبر نیست.");
        HttpContext.Session.SetInt32(OriginalAdminKey, (int)current.Id);
        HttpContext.Session.SetUser(target);
        HttpContext.Session.Remove("VerifiedFaceLogin");
        HttpContext.Session.SetString("LoginMethod", "Impersonation");
        logger.LogWarning("Admin impersonation started. AdminId: {AdminId}, TargetId: {TargetId}",
            current.Id, target.Id);
        return RedirectToAction("Index", "Dashboard", new { area = "Admin" });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Return()
    {
        var originalId = HttpContext.Session.GetInt32(OriginalAdminKey);
        if (!originalId.HasValue) return Forbid();
        var admin = auth.GetSessionDTO(originalId.Value);
        if (admin?.RoleId != RoleConstant.Admin || !admin.IsEnabled)
        {
            HttpContext.Session.RemoveUser();
            HttpContext.Session.Remove(OriginalAdminKey);
            return RedirectToAction("IndexZP", "Authentication", new { area = "" });
        }
        var targetId = HttpContext.Session.GetUser()?.Id;
        HttpContext.Session.SetUser(admin);
        HttpContext.Session.Remove(OriginalAdminKey);
        HttpContext.Session.SetString("LoginMethod", "Password");
        logger.LogWarning("Admin impersonation ended. AdminId: {AdminId}, TargetId: {TargetId}",
            admin.Id, targetId);
        return RedirectToAction("Index", "Dashboard", new { area = "Admin" });
    }
}
