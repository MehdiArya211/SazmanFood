using Domain.Constants;
using Food.Services.SupportChat;
using Microsoft.AspNetCore.SignalR;
using Services.SessionServices;

namespace Food.Hubs;

public sealed class SupportChatHub(SupportChatStore store) : Hub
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
        var admin = user.RoleId == RoleConstant.Admin && !http.Session.GetInt32("ImpersonationAdminId").HasValue;
        if (!admin && !(user.RoleId.HasValue && await store.RoleAllowed(user.RoleId.Value, Context.ConnectionAborted)))
        {
            Context.Abort(); return;
        }
        await Groups.AddToGroupAsync(Context.ConnectionId, admin ? Admins : UserGroup(user.Id));
        await base.OnConnectedAsync();
    }
}
