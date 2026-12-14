using Domain.Constants;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Services.SessionServices;

namespace Food.Services;

public static class PersonnelReservationAccess
{
    public static bool Allowed(ApplicationContext db, HttpContext http)
    {
        var user = http.Session.GetUser();
        if (user?.IsEnabled != true || http.Session.GetString("VerifiedFaceLogin") == "true" ||
            http.Session.GetInt32("ImpersonationAdminId").HasValue) return false;
        return user.RoleId == RoleConstant.Admin || (user.RoleId.HasValue &&
            db.RoleMenus.AsNoTracking().Any(x => x.RoleId == user.RoleId.Value &&
                x.Menu.IsEnabled && x.Menu.IsDeleted == false && x.Menu.HasLink &&
                x.Menu.Area != null && x.Menu.Area.ToLower() == "admin" &&
                x.Menu.Controller != null && x.Menu.Controller.ToLower() == "personnelreservations" &&
                x.Menu.Action != null && x.Menu.Action.ToLower() == "index"));
    }
}
