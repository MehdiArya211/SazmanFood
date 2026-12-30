using System.Globalization;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Services.RedisService;
using Services.SessionServices;

namespace Food.Services.IdleSessions;

public sealed record IdleSessionPolicy(bool Enabled = false, int Seconds = 60);

public sealed class IdleSessionService(ApplicationContext db, IMemoryCache cache,
    ILogger<IdleSessionService> logger)
{
    public const string ActivityKey = "IdleSession.LastActivityUtc";
    private const string CacheKey = "IdleSession.Policy";

    // The login method is set by AuthenticationController after successful authentication.
    // Unknown, password and impersonated sessions must never be expired by this policy.
    public static bool AppliesTo(HttpContext http)
    {
        if (http.Session.GetUser()?.IsEnabled != true ||
            http.Session.GetInt32("ImpersonationAdminId").HasValue)
            return false;

        var method = http.Session.GetString("LoginMethod");
        return method == "Face" ||
            (string.IsNullOrEmpty(method) && http.Session.GetString("VerifiedFaceLogin") == "true");
    }

    public async Task<IdleSessionPolicy> Policy(CancellationToken ct)
    {
        if (cache.TryGetValue(CacheKey, out IdleSessionPolicy? cached) && cached != null) return cached;
        var raw = await db.Constants.AsNoTracking()
            .Where(x => x.Type == ConstantType.IdleSessionPolicy && x.IsDeleted != true)
            .OrderByDescending(x => x.LastEditDate ?? x.CreateDate)
            .ThenByDescending(x => x.Id)
            .Select(x => x.Value).FirstOrDefaultAsync(ct);
        var parts = raw?.Split(',');
        var policy = parts?.Length == 2 && (parts[0] == "0" || parts[0] == "1") &&
            int.TryParse(parts[1], out var seconds) && seconds >= 10 && seconds <= 86400
                ? new IdleSessionPolicy(parts[0] == "1", seconds) : new IdleSessionPolicy();
        cache.Set(CacheKey, policy, TimeSpan.FromSeconds(5));
        return policy;
    }

    public async Task Save(bool enabled, int seconds, CancellationToken ct)
    {
        var row = await db.Constants
            .Where(x => x.Type == ConstantType.IdleSessionPolicy && x.IsDeleted != true)
            .OrderByDescending(x => x.LastEditDate ?? x.CreateDate)
            .ThenByDescending(x => x.Id).FirstOrDefaultAsync(ct);
        if (row == null)
        {
            row = new Constant { Title = "خروج خودکار پس از بی‌فعالیتی", Type = ConstantType.IdleSessionPolicy };
            db.Constants.Add(row);
        }
        row.Value = (enabled ? "1," : "0,") + seconds.ToString(CultureInfo.InvariantCulture);
        await db.SaveChangesAsync(ct);
        cache.Set(CacheKey, new IdleSessionPolicy(enabled, seconds), TimeSpan.FromSeconds(5));
    }

    public long LastActivity(HttpContext http)
    {
        if (long.TryParse(http.Session.GetString(ActivityKey), out var stamp)) return stamp;
        Touch(http);
        return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }

    public void Touch(HttpContext http) => http.Session.SetString(ActivityKey,
        DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture));

    public async Task Expire(HttpContext http)
    {
        var user = http.Session.GetUser();
        if (user != null)
        {
            try
            {
                var redis = http.RequestServices.GetRequiredService<IRedisManager>();
                await redis.db.RemoveLoginToken(http.Session.GetInt32("ImpersonationAdminId") ?? user.Id);
            }
            catch (Exception ex) { logger.LogWarning(ex, "Redis cleanup after inactivity failed for UserId {UserId}", user.Id); }
        }
        http.Session.Clear();
        http.Response.Cookies.Delete("_session.cookie");
    }
}
