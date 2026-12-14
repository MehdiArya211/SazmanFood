using Domain.Constants;
using Food.Services.SupportChat;
using Microsoft.AspNetCore.SignalR;
using Services.SessionServices;

namespace Food.Hubs;

public sealed class SupportChatHub(SupportChatStore store, SupportPresence presence) : Hub
{
    public const string Admins = "support-admins";
    public static string UserGroup(long id) => "support-user-" + id;

    public override async Task OnConnectedAsync()
    {
        var http = Context.GetHttpContext();
        var user = http?.Session.GetUser();
        if (user?.IsEnabled != true || http?.Session.GetString("VerifiedFaceLogin") == "true")
        {
            Context.Abort(); return;
        }
        var admin = !http.Session.GetInt32("ImpersonationAdminId").HasValue &&
            (user.RoleId == RoleConstant.Admin ||
             user.RoleId.HasValue && await store.CanManage(user.RoleId.Value, Context.ConnectionAborted));
        if (!admin && !(user.RoleId.HasValue && await store.RoleAllowed(user.RoleId.Value, Context.ConnectionAborted)))
        {
            Context.Abort(); return;
        }
        await Groups.AddToGroupAsync(Context.ConnectionId, admin ? Admins : UserGroup(user.Id));
        var becameOnline = presence.Connect(Context.ConnectionId, user.Id, admin);
        if (becameOnline) await Clients.Group(Admins).SendAsync("PresenceChanged", user.Id, true);
        if (admin) await Clients.All.SendAsync("SupportPresenceChanged", true);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var state = presence.Disconnect(Context.ConnectionId);
        if (state.WentOffline) await Clients.Group(Admins).SendAsync("PresenceChanged", state.UserId, false);
        if (state.Admin) await Clients.All.SendAsync("SupportPresenceChanged", presence.SupportOnline);
        await base.OnDisconnectedAsync(exception);
    }
}
