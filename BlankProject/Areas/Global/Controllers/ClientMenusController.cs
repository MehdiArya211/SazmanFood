using BLL.Interface;
using Domain.Constants;
using DTO.Menu;
using Filters;
using Microsoft.AspNetCore.Mvc;
using Services.SessionServices;

namespace Food.Areas.Global.Controllers
{
    [UserAuthorize(IsPublic: true, CheckPasswordChange: false)]
    [Area("Global")]
    public class ClientMenusController : Controller
    {
        private readonly Food.Services.SupportChat.SupportChatStore supportChat;
        private readonly ISession session;
        private readonly IUserManager userManager;
        private readonly IRoleMenuManager roleMenuManager;
        private readonly IAuthManager authManager;

        public ClientMenusController(IHttpContextAccessor _httpContextAccessor, IUserManager _userManager, IRoleMenuManager _roleMenuManager, IAuthManager _authManager, Food.Services.SupportChat.SupportChatStore _supportChat)
        {
            supportChat = _supportChat;
            userManager = _userManager;
            authManager = _authManager;
            roleMenuManager = _roleMenuManager;
            session = _httpContextAccessor.HttpContext.Session;
        }


        //[ResponseCache(VaryByHeader = "User-Agent" , Duration = 60)]
        private static bool HasVisibleMenu(
            IEnumerable<MenuSessionDTO> items,
            string area,
            string controller)
        {
            if (items == null)
                return false;

            return items.Any(item =>
                (string.Equals(item.Area, area, StringComparison.OrdinalIgnoreCase) &&
                 string.Equals(item.Controller, controller, StringComparison.OrdinalIgnoreCase)) ||
                HasVisibleMenu(item.SubMenus, area, controller));
        }

        public async Task<IActionResult> LoadMenu(int UserId, string CController, string CAction, string CArea)
        {
            try
            {
                var User = session.GetUser();
                List<MenuSessionDTO> Menus = new List<MenuSessionDTO>();
                if (User?.Menus != null)
                    Menus = authManager.ReshapeMenuData(User.Menus);
                ViewBag.Controller = CController;
                ViewBag.Action = CAction;
                ViewBag.Area = CArea;
                ViewBag.AddSupportChatShortcut = User?.IsEnabled == true &&
                    User.RoleId.HasValue &&
                    (User.RoleId == RoleConstant.Admin || await supportChat.RoleAllowed(User.RoleId.Value, HttpContext.RequestAborted)) &&
                    !HasVisibleMenu(Menus, "admin", "supportchat");
                ViewBag.CanControlQuota = User?.RoleId == RoleConstant.Admin && User.IsEnabled;
                ViewBag.AddFileManagerShortcut = ViewBag.CanControlQuota == true &&
                    !HasVisibleMenu(Menus, "admin", "filemanager");
                ViewBag.AddPersonnelPhotosShortcut = User?.IsEnabled == true &&
                    (User.RoleId == RoleConstant.Admin || User.RoleId == RoleConstant.MealBooker) &&
                    !HasVisibleMenu(Menus, "admin", "personnelphotos");
                // Reservation remains a shortcut; the invoice page is rendered only
                // from the menus explicitly assigned to the user's role.
                ViewBag.AddReserveShortcut =
                    !HasVisibleMenu(Menus, "reservemanagment", "reserve");

                ViewData["IsRootMenu"] = true;
                return PartialView("_Menus", Menus);
            }
            catch
            {
                List<MenuSessionDTO> Menus = new List<MenuSessionDTO>();
                return PartialView("_Menus", Menus);
            }
        }
    }
}
