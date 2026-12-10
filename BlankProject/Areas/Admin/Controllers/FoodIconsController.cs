using Domain.Constants;
using Filters;
using Microsoft.AspNetCore.Mvc;
using Services.SessionServices;

namespace Food.Areas.Admin.Controllers;

[Area("Admin")]
[UserAuthorize(IsPublic: true)]
public class FoodIconsController : Controller
{
    [HttpGet]
    public IActionResult Index()
    {
        var user = HttpContext.Session.GetUser();
        if (user == null || user.RoleId != RoleConstant.Admin || !user.IsEnabled)
            return Forbid();

        return View();
    }
}
