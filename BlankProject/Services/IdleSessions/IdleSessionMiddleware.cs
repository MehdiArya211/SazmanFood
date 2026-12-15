using Services.SessionServices;

namespace Food.Services.IdleSessions;

public sealed class IdleSessionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http, IdleSessionService service)
    {
        if (http.Session.GetUser() != null &&
            !http.Request.Path.Equals("/Authentication/Logout", StringComparison.OrdinalIgnoreCase))
        {
            var policy = await service.Policy(http.RequestAborted);
            // Background requests, polling and SignalR traffic never refresh this timestamp.
            var last = service.LastActivity(http);
            if (policy.Enabled && DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - last >= policy.Seconds * 1000L)
            {
                await service.Expire(http);
                http.Response.Headers.CacheControl = "no-store";
                var login = http.Request.PathBase.ToString() + "/Authentication/IndexZP";
                if (http.Request.Headers["X-Requested-With"] == "XMLHttpRequest" ||
                    http.Request.Path.StartsWithSegments("/Admin/IdleSession"))
                {
                    http.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    await http.Response.WriteAsJsonAsync(new { expired = true, redirectUrl = login });
                }
                else http.Response.Redirect(login);
                return;
            }
        }
        await next(http);
    }
}
