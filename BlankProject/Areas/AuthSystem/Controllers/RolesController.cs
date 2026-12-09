using BLL.Interface;
using Domain.Constants;
using Domain.Entities;
using Domain.Enums;
using DTO.Base;
using FajrLog.Enum;
using Filters;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Services.RedisService;
using Utilities.Extentions;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Services.SessionServices;

namespace Food.Areas.AuthSystem.Controllers
{

    /// <summary>
    /// مدیریت نقش های کاربران
    /// </summary>
    [Area("AuthSystem")]
    [UserAuthorize(Area: "AuthSystem", Controller: "roles", Action: "index")]
    public class RolesController : Controller
    {
        private readonly IRoleManager roleManager;
        private readonly IRoleMenuManager roleMenuManager;
        private readonly IMenuManager menuManager;
        private readonly IDataTableManager dataTableManager;
        private readonly IRedisManager Redis;
        private readonly ApplicationContext db;
        public RolesController(IRedisManager _Redis, IRoleManager _roleManager, IMenuManager _menuManager, IRoleMenuManager _roleMenuManager, IDataTableManager _dataTableManager, ApplicationContext db)
        {
            roleManager = _roleManager;
            menuManager = _menuManager;
            roleMenuManager = _roleMenuManager;
            dataTableManager = _dataTableManager;
            Redis = _Redis;
            this.db = db;
        }

        private static readonly string[] GuestFoodActions =
            { "Index", "Create", "Send", "Approve", "Return", "Cancel" };

        private bool CanManageGuestFoodAccess() =>
            HttpContext.Session.GetUser()?.RoleId == RoleConstant.Admin;

        [HttpGet]
        public IActionResult GuestFoodAccess()
        {
            if (!CanManageGuestFoodAccess()) return Forbid();
            var menus = db.Menus.AsEnumerable().Where(m => m.IsEnabled && m.IsDeleted != true &&
                string.Equals(m.Area, "FoodPlan", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(m.Controller, "GuestExtraFoodRequest", StringComparison.OrdinalIgnoreCase) &&
                GuestFoodActions.Contains(m.Action, StringComparer.OrdinalIgnoreCase)).ToList();
            ViewBag.Permissions = menus;
            var menuIds = menus.Select(m => m.Id).ToList();
            ViewBag.Grants = db.RoleMenus.Where(r => menuIds.Contains(r.MenuId))
                .ToList().GroupBy(r => r.RoleId).ToDictionary(g => g.Key, g => g.Select(r => r.MenuId).ToList());
            return View(db.Roles.Where(r => r.IsEnabled && r.IsDeleted != true && r.Id != RoleConstant.Admin)
                .OrderBy(r => r.Title).ToList());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SaveGuestFoodAccess(long roleId, List<string> actions)
        {
            if (!CanManageGuestFoodAccess()) return Forbid();
            if (roleId == RoleConstant.Admin || !db.Roles.Any(r => r.Id == roleId && r.IsEnabled && r.IsDeleted != true))
                return Json(new { status = false, message = "نقش انتخاب‌شده معتبر نیست." });

            actions ??= new List<string>();
            if (actions.Any(a => !GuestFoodActions.Contains(a, StringComparer.OrdinalIgnoreCase)))
                return Json(new { status = false, message = "مجوز ناشناخته ارسال شده است." });
            if (actions.Count > 0 && !actions.Contains("Index", StringComparer.OrdinalIgnoreCase))
                return Json(new { status = false, message = "برای عملیات این فرم، مجوز مشاهده را هم انتخاب کنید." });

            var menus = db.Menus.AsEnumerable().Where(m => m.IsEnabled && m.IsDeleted != true &&
                string.Equals(m.Area, "FoodPlan", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(m.Controller, "GuestExtraFoodRequest", StringComparison.OrdinalIgnoreCase) &&
                GuestFoodActions.Contains(m.Action, StringComparer.OrdinalIgnoreCase)).ToList();
            if (menus.Count != GuestFoodActions.Length)
                return Json(new { status = false, message = "مجوزهای فرم در پایگاه داده کامل نیستند؛ ابتدا migration را اجرا کنید." });

            var menuIds = menus.Select(m => m.Id).ToList();
            var previous = db.RoleMenus.Where(r => r.RoleId == roleId && menuIds.Contains(r.MenuId)).ToList();
            var desiredIds = menus.Where(m => actions.Contains(m.Action, StringComparer.OrdinalIgnoreCase))
                .Select(m => m.Id).ToHashSet();
            db.RoleMenus.RemoveRange(previous.Where(r => !desiredIds.Contains(r.MenuId)));
            var existingIds = previous.Select(r => r.MenuId).ToHashSet();
            db.RoleMenus.AddRange(desiredIds.Where(id => !existingIds.Contains(id))
                .Select(id => new RoleMenu { RoleId = roleId, MenuId = id }));
            db.SaveChanges();
            return Json(new { status = true, message = "مجوزهای این نقش ذخیره شد. برای نمایش منو، کاربران این نقش یک‌بار دوباره وارد شوند." });
        }


        #region نمایش همه
        public IActionResult Index()
        {
            ViewBag.CanManageGuestFoodAccess = CanManageGuestFoodAccess();
            return View();
        }



        /// <summary>
        /// لیست داده مورد نیاز برای دیتاتیبل
        /// </summary>
        /// <returns></returns>
        [HttpPost]
        public ActionResult GetList()
        {
            var SearchModel = dataTableManager.GetSearchModel();
            var model = roleManager.GetDataTableDTO(SearchModel);
            return Json(model);
        }

        #endregion


        #region ایجاد

        /// <summary>
        /// لود کردن فرم ایجاد نقش در مدال
        /// </summary>
        /// <returns></returns>
        public IActionResult LoadCreateForm()
        {
            ViewData["RoleType"] = new SelectList(EnumExtensions.ToEnumViewModel<UserType>(), "Id", "Title");
            var model = new Role();
            return PartialView("_Create", model);
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Role model)
        {
            if (ModelState.IsValid)
            {
                var res = await roleManager.CreateAsync(model);
                _ = Redis.db.SetLog(Redis.ContextAccessor, ActionType.Create, MenuType.Roles, res.Status,
                    res.Status ? $"نقش {model.Title} با آیدی {(long?)res.Model} : " + res.Message : res.Message,
                    res.Status ? (long?)res.Model : null, FajrActionType.creatRole).Result;
                return Json(res);
            }
            else
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                _ = Redis.db.SetLog(Redis.ContextAccessor, ActionType.Create, MenuType.Roles, false, string.Join("/", errors),null, FajrActionType.creatRole).Result;
                return Json(new
                {
                    Status = false,
                    Message = string.Join("</br>", errors)
                });
            }
        }
        #endregion


        #region ویرایش
        /// <summary>
        /// لود کردن فرم ایجاد نقش در مدال
        /// </summary>
        /// <returns></returns>
        public IActionResult LoadEditForm(long id)
        {
            var role = roleManager.GetById(id);
            ViewData["RoleType"] = new SelectList(EnumExtensions.ToEnumViewModel<UserType>(), "Id", "Title");
            return PartialView("_Edit", role);
        }



        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Edit(Role model)
        {
            if (ModelState.IsValid)
            {
                var res = roleManager.Update(model);
                _ = Redis.db.SetLog(Redis.ContextAccessor, ActionType.Update, MenuType.Roles, res.Status, $"نقش {model.Title} با آیدی {model.Id} : " + res.Message, model.Id, FajrActionType.editRole).Result;
                return Json(res);
            }
            else
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                _ = Redis.db.SetLog(Redis.ContextAccessor, ActionType.Update, MenuType.Roles, false, $"نقش {model.Title} با آیدی {model.Id} : " + string.Join("/", errors), model.Id, FajrActionType.editRole).Result;
                return Json(new
                {
                    Status = false,
                    Message = string.Join("</br>", errors)
                });
            }
        }

        #endregion


        #region منوهایی که نقش به آنها دسترسی دارد 

        #region گرفتن لیست منو ها به همراه دسترسی های یک نقش
        // لیست همه دسترسی به منوها
        public IActionResult LoadAccess(int id)
        {
            var RoleMenus = roleMenuManager.GetByRoleId(id);
            return Json(RoleMenus);
        }


        // لیست همه منو های فعال
        public IActionResult LoadMenus()
        {
            var Menus = menuManager.GetTreeViewDTO(true);
            return Json(Menus);
        }
        #endregion


        #region ذخیره دسترسی های نقش
        [HttpPost]
        public IActionResult SaveAccess(long RoleId, List<long> MenuIds)
        {
            if (MenuIds.Count == 0)
            {
                _ = Redis.db.SetLog(Redis.ContextAccessor, ActionType.AccessRoleMenu, MenuType.Roles, false, $"نقش با آیدی {RoleId} : " + "منویی انتخاب نشده است!", RoleId, FajrActionType.addRolePermission).Result;
                return Json(new BaseResult(false, "منویی انتخاب نشده است!"));
            }
            var res = roleMenuManager.UpdateRoleMenus(RoleId, MenuIds);
            _ = Redis.db.SetLog(Redis.ContextAccessor, ActionType.AccessRoleMenu, MenuType.Roles, res.Status, $"نقش با آیدی {RoleId} : " + res.Message, RoleId, FajrActionType.addRolePermission).Result;
            return Json(res);
        }
        #endregion

        #endregion



        #region تغییر وضعیت فعال بودن یا نبودن نقش 
        public IActionResult ToggleEnable(long id)
        {
            if (id == 0)
                return Json(new { Status = false });
            var model = roleManager.GetById(id);
            model.IsEnabled = !model.IsEnabled;
            var res = roleManager.Update(model);
            _ = Redis.db.SetLog(Redis.ContextAccessor, (model.IsEnabled ? ActionType.Enable : ActionType.Disable), MenuType.Roles, res.Status, $"نقش {model.Title} با آیدی {id} : " + res.Message, id).Result;
            return Json(new { res.Status, model.IsEnabled });
        }
        #endregion


        #region حذف
        [HttpPost]
        public IActionResult Delete(long id)
        {
            var res = roleManager.DeleteWithMenus(id);
            _ = Redis.db.SetLog(Redis.ContextAccessor, ActionType.Remove, MenuType.Roles, res.Status, $"نقش با آیدی {id} : " + res.Message, id, FajrActionType.deleteRole).Result;
            return Json(res);
        }
        #endregion

    }
}
