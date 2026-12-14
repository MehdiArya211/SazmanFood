using Domain.Constants;
using Filters;
using Food.Hubs;
using Food.Services.SupportChat;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Services.SessionServices;

namespace Food.Areas.Admin.Controllers;

[Area("Admin")]
[UserAuthorize(IsPublic: true)]
[AutoValidateAntiforgeryToken]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class SupportChatController(SupportChatStore store, SupportPresence presence, IHubContext<SupportChatHub> hub,
    ILogger<SupportChatController> logger) : Controller
{
    private long CurrentId => HttpContext.Session.GetUser()?.Id ?? 0;
    // Resolved from server-side role permissions before any chat operation.
    private bool IsAdmin { get; set; }
    private async Task<bool> Allowed(bool adminOnly = false)
    {
        var user = HttpContext.Session.GetUser();
        if (user?.IsEnabled != true || HttpContext.Session.GetString("VerifiedFaceLogin") == "true") return false;
        IsAdmin = !HttpContext.Session.GetInt32("ImpersonationAdminId").HasValue &&
            (user.RoleId == RoleConstant.Admin ||
             user.RoleId.HasValue && await store.CanManage(user.RoleId.Value, HttpContext.RequestAborted));
        if (adminOnly) return IsAdmin;
        return IsAdmin || user.RoleId.HasValue && await store.RoleAllowed(user.RoleId.Value, HttpContext.RequestAborted);
    }
    private async Task<long> Resolve(long conversationId, bool create = false)
    {
        if (IsAdmin) return conversationId > 0 ? conversationId : 0;
        return await store.Conversation(CurrentId, create, HttpContext.RequestAborted);
    }

    [HttpGet]
    public async Task<IActionResult> Index(long conversationId = 0)
    {
        if (!await Allowed()) return StatusCode(StatusCodes.Status403Forbidden);
        var settings = await store.Settings(HttpContext.RequestAborted);
        ViewBag.IsAdmin = IsAdmin;
        ViewBag.Enabled = settings.Enabled;
        ViewBag.Attachments = settings.Attachments;
        ViewBag.ConversationId = IsAdmin ? conversationId : await Resolve(0, settings.Enabled);
        return View();
    }

    [HttpGet]
    public async Task<IActionResult> Manage(long conversationId = 0)
    {
        if (!await Allowed(true)) return StatusCode(StatusCodes.Status403Forbidden);
        return RedirectToAction(nameof(Index), new { conversationId });
    }

    [HttpGet]
    public async Task<IActionResult> Settings()
    {
        if (!await Allowed(true)) return StatusCode(StatusCodes.Status403Forbidden);
        var setting = await store.Settings(HttpContext.RequestAborted);
        return Json(new { enabled = setting.Enabled, attachments = setting.Attachments });
    }

    [HttpPost]
    public async Task<IActionResult> SaveSettings(bool enabled, bool attachments)
    {
        if (!await Allowed(true)) return StatusCode(StatusCodes.Status403Forbidden);
        await store.SaveSettings(enabled, attachments, HttpContext.RequestAborted);
        logger.LogInformation("Support chat settings changed by admin {AdminId}", CurrentId);
        await hub.Clients.Group(SupportChatHub.Admins).SendAsync("ChatChanged", 0, HttpContext.RequestAborted);
        return Json(new { enabled, attachments });
    }

    [HttpGet]
    public async Task<IActionResult> Presence()
    {
        if (!await Allowed()) return StatusCode(StatusCodes.Status403Forbidden);
        return Json(new { supportOnline = presence.SupportOnline });
    }

    [HttpGet]
    public async Task<IActionResult> Threads(string? search, int page = 1, string sort = "newest")
    {
        if (!await Allowed(true)) return StatusCode(StatusCodes.Status403Forbidden);
        if (search?.Length > 100) return BadRequest();
        var threads = await store.Threads(search?.Trim(), page, HttpContext.RequestAborted, sort);
        return Json(threads.Select(t => new { t.Id, t.UserId, t.Name, t.Username, t.UpdatedUtc,
            t.Unread, t.LastMessage, online = presence.IsOnline(t.UserId) }));
    }

    [HttpGet]
    public async Task<IActionResult> Messages(long conversationId, long after = 0)
    {
        if (!await Allowed()) return StatusCode(StatusCodes.Status403Forbidden);
        var settings = await store.Settings(HttpContext.RequestAborted);
        if (!settings.Enabled && !IsAdmin) return StatusCode(StatusCodes.Status403Forbidden);
        var id = await Resolve(conversationId);
        if (id <= 0) return Json(Array.Empty<SupportMessage>());
        if (IsAdmin && await store.ConversationUser(id, HttpContext.RequestAborted) == 0) return NotFound();
        var changed = await store.MarkRead(id, IsAdmin, HttpContext.RequestAborted);
        var messages = await store.Messages(id, Math.Max(after, 0), HttpContext.RequestAborted);
        if (changed > 0) await Notify(id);
        return Json(messages);
    }

    [HttpPost, RequestSizeLimit(11 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 11 * 1024 * 1024)]
    public async Task<IActionResult> Send(long conversationId, string? body, IFormFile? attachment)
    {
        if (!await Allowed()) return StatusCode(StatusCodes.Status403Forbidden);
        var settings = await store.Settings(HttpContext.RequestAborted);
        if (!settings.Enabled) return BadRequest(new { message = "گفتگو غیرفعال است." });
        body = body?.Trim();
        if (body?.Length > 4000) return BadRequest(new { message = "پیام حداکثر ۴۰۰۰ نویسه باشد." });
        if (string.IsNullOrEmpty(body) && attachment == null) return BadRequest(new { message = "پیام یا فایل را انتخاب کنید." });
        if (attachment != null && (!settings.Attachments || attachment.Length == 0 || attachment.Length > 10 * 1024 * 1024))
            return BadRequest(new { message = "پیوست غیرفعال است یا حجم آن بیش از ۱۰ مگابایت است." });
        var fileName = attachment == null ? null : Path.GetFileName(attachment.FileName);
        var ext = Path.GetExtension(fileName)?.ToLowerInvariant();
        if (attachment != null && (fileName!.Length > 255 ||
            !new[] { ".jpg", ".jpeg", ".png", ".webp", ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".txt", ".zip" }.Contains(ext)))
            return BadRequest(new { message = "نوع فایل مجاز نیست." });
        var id = await Resolve(conversationId, true);
        if (IsAdmin && await store.ConversationUser(id, HttpContext.RequestAborted) == 0) return NotFound();
        if (id <= 0) return BadRequest();
        string? stored = null;
        try
        {
            if (attachment != null) stored = await store.SaveFile(attachment, HttpContext.RequestAborted);
            var messageId = await store.Send(id, CurrentId, body, fileName, stored,
                attachment?.ContentType ?? "application/octet-stream", attachment?.Length, HttpContext.RequestAborted);
            stored = null; // Stored with the message; keep it if realtime notification fails.
            try { await Notify(id); }
            catch (Exception ex) { logger.LogWarning(ex, "Support message persisted but notification failed: {MessageId}", messageId); }
            return Json(new { id = messageId });
        }
        catch
        {
            if (stored != null) store.DeleteFile(stored);
            throw;
        }
    }

    [HttpGet]
    public async Task<IActionResult> Download(long id)
    {
        if (!await Allowed()) return StatusCode(StatusCodes.Status403Forbidden);
        var file = await store.Attachment(id, HttpContext.RequestAborted);
        if (file == null || (!IsAdmin && file.UserId != CurrentId)) return NotFound();
        var path = store.FilePath(file.StorageName);
        if (!System.IO.File.Exists(path)) return NotFound();
        return PhysicalFile(path, "application/octet-stream", file.FileName);
    }

    [HttpGet]
    public async Task<IActionResult> Files()
    {
        if (!await Allowed(true)) return StatusCode(StatusCodes.Status403Forbidden);
        return View();
    }

    [HttpGet]
    public async Task<IActionResult> Attachments(string? search, int page = 1)
    {
        if (!await Allowed(true)) return StatusCode(StatusCodes.Status403Forbidden);
        if (search?.Length > 100) return BadRequest();
        return Json(await store.Attachments(search?.Trim(), page, HttpContext.RequestAborted));
    }

    private async Task Notify(long id)
    {
        await hub.Clients.Group(SupportChatHub.Admins).SendAsync("ChatChanged", id);
        // Admins receive the inbox event; clients receive only their own thread's event.
        var userId = await store.ConversationUser(id, HttpContext.RequestAborted);
        if (userId > 0) await hub.Clients.Group(SupportChatHub.UserGroup(userId)).SendAsync("ChatChanged", id);
    }
}
