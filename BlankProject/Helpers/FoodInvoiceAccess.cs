using Domain.Constants;
using DTO.User;

namespace Food.Tickets;

public static class FoodInvoiceAccess
{
    public static bool CanViewPage(UserSessionDTO? user) => user?.IsEnabled == true &&
        (user.RoleId == RoleConstant.Admin || user.Menus?.Any(menu =>
            string.Equals(menu.Area?.Trim(), "ShowReserveManagment", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(menu.Controller?.Trim(), "ShowReserve", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(menu.Action?.Trim(), "Index", StringComparison.OrdinalIgnoreCase)) == true);
}
