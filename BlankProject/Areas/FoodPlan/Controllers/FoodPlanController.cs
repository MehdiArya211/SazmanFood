using BLL;
using BLL.Interface;
using BLL.FoodManag.FoodBL;
using DTO.Entities;
using DTO.Entities.FoodMang;
using Filters;
using ITOWebApiClient;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Services.RedisService;
using Services.SessionServices;

namespace Food.Areas.FoodPlan.Controllers
{
    /// <summary>
    /// برنامه غذایی
    /// </summary>
    [Area("FoodPlan")]
    [UserAuthorize(Area: "FoodPlan", Controller: "FoodPlan", Action: "index")]
    public class FoodPlanController : Controller
    {
        private readonly IFoodPlanManager foodPlanManager;
        private readonly IFoodPlanDayManager foodPlanDayManager;
        private readonly IFoodManager foodManager;
        private readonly ISession Session;
        private readonly IHttpContextAccessor httpContextAccessor;
        private readonly IDataTableManager dataTableManager;
        private readonly IRedisManager Redis;
        private readonly ApiTokenCacheClient apiTokenClient;
        private readonly IWebApiManager webApiManager;

        private string access_token = string.Empty;

        public FoodPlanController(
            IRedisManager _Redis,
            IHttpContextAccessor _httpContextAccessor,
            IFoodPlanDayManager _FoodPlanDayManager,
            IFoodPlanManager _FoodPlanManager,
            IFoodManager _FoodManager,
            IDataTableManager _dataTableManager,
            ApiTokenCacheClient _apiTokenClient,
            IWebApiManager _webApiManager)
        {
            Redis = _Redis;
            httpContextAccessor = _httpContextAccessor;
            Session = httpContextAccessor.HttpContext.Session;

            foodPlanManager = _FoodPlanManager;
            foodPlanDayManager = _FoodPlanDayManager;
            foodManager = _FoodManager;
            dataTableManager = _dataTableManager;
            apiTokenClient = _apiTokenClient;
            webApiManager = _webApiManager;
            access_token = "eyJhbGciOiJSUzI1NiIsImtpZCI6IjkxRUQ1RDFGMEIxQzg3ODQ3NzE4QjMyNEQwQkM5QkU5IiwidHlwIjoiYXQrand0In0.eyJuYmYiOjE3ODU0MDEyNDgsImV4cCI6MTc4NTQwNDg0OCwiaXNzIjoiaHR0cDovL2l0b2lkZW50aXR5c2VydmVyLm5lei5uZXQiLCJhdWQiOlsiT3JnYW5BcGkiLCJQZXJzb25lbEFwaSIsIlByb3ZpbmNlQXBpIl0sImNsaWVudF9pZCI6IkRlcHJpdmF0aW9uIiwic3ViIjoiZGVwcml2YXRpb24iLCJhdXRoX3RpbWUiOjE3ODU0MDEyNDgsImlkcCI6ImxvY2FsIiwianRpIjoiMUJCM0FEQzIwNjg0NDYxNDNFOTkyMzM3M0RENUJGMkUiLCJpYXQiOjE3ODU0MDEyNDgsInNjb3BlIjpbIm9yZ2FuLmluZm8iLCJwZXJzb25hbC5pbmZvIiwicHJvdmluY2UuaW5mbyJdLCJhbXIiOlsiY3VzdG9tIl19.GcBFFzII5Q66M35Rr2Mk6_FWPE-YihRJco5TDz3q91vjOvO4_KpemZDtQsX3o9SeplTTls-mjEeLWxmkBD6f56fnsGyGNkDFSK5yPZ_C3B83413r_E1s2mOu8yU7yeDznMH5sagFRH5BQX32Kw3tk2mO-vgIXdscr2VvQZmnDPfw_K0Z9HSiJt6VAEN_9jdYsrZoInvjAyDBSSYvdSTQGjHCAbcSGmMNgScfUB4IjlwD1xhMMmt_WiNHupRI7QwXZ4WGRiN1oNtrU-1T7GnlKukVL1kR4_V3uR_ZmT5UwZnSCbtq8hxv9tOK3UqAEM5kucGxYtldeCj8jmWXnoXp7g";

            //access_token = apiTokenClient.GetApiToken(
            //    CustomSettings.Instance.ClientId,
            //    CustomSettings.Instance.Scope,
            //    CustomSettings.Instance.ClientSecret,
            //    CustomSettings.Instance.ROPC_UserName,
            //    CustomSettings.Instance.ROPC_Password
            //).Result;
        }

        #region نمایش همه

        public IActionResult Index()
        {
            return View();
        }

        /// <summary>
        /// لیست داده مورد نیاز برای دیتاتیبل
        /// </summary>
        /// <param name="filters">فیلترهای برنامه غذایی</param>
        /// <returns></returns>
        [HttpPost]
        public IActionResult GetList(FoodPlanFilterDataTableDTO filters)
        {
            var searchModel = dataTableManager.GetSearchModel();
            var model = foodPlanManager.GetDataTableDTO(searchModel, filters);

            return Json(model);
        }

        #endregion

        #region ایجاد

        /// <summary>
        /// لود کردن فرم ایجاد در مدال
        /// </summary>
        /// <returns></returns>
        public IActionResult LoadCreateForm()
        {
            ViewData["Organ"] = new SelectList(webApiManager.GetOrganInfo(access_token), "Id", "UnitTitle");
            ViewData["Season"] = new SelectList(foodPlanManager.GetSelectListSeasonDTO(), "Id", "Title");
            ViewData["Years"] = new SelectList(foodPlanManager.GetSelectListYearsDTO(), "Id", "Title");

            var model = new CreatFoodPlanDTO();
            return PartialView("_Create", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Create(CreatFoodPlanDTO model)
        {
            try
            {
                var user = Session.GetUser();
                model.UserCreateId = user.Id;

                if (!ModelState.IsValid)
                {
                    var errors = ModelState.Values
                        .SelectMany(v => v.Errors)
                        .Select(e => e.ErrorMessage);

                    return Json(new
                    {
                        Status = false,
                        Message = string.Join("</br>", errors)
                    });
                }

                var organ = webApiManager.GetOrganInfoByOrganId(model.OrganId, access_token);
                model.OrganTitle = organ?.UnitTitle;

                var res = foodPlanManager.Create(model);
                return Json(res);
            }
            catch
            {
                return Json(new
                {
                    Status = false,
                    Message = "ثبت اطلاعات با خطا همراه بوده است!"
                });
            }
        }

        #endregion

        #region ویرایش

        /// <summary>
        /// لود کردن فرم ویرایش در مدال
        /// </summary>
        /// <param name="id">شناسه برنامه غذایی</param>
        /// <returns></returns>
        public IActionResult LoadEditForm(long id)
        {
            var model = foodPlanManager.GetEditDTO(id);

            if (model == null)
                return NotFound();

            ViewData["Organ"] = new SelectList(webApiManager.GetOrganInfo(access_token), "Id", "UnitTitle", model.OrganId);
            ViewData["Season"] = new SelectList(foodPlanManager.GetSelectListSeasonDTO(), "Id", "Title", model.SeasonId);
            ViewData["Years"] = new SelectList(foodPlanManager.GetSelectListYearsDTO(), "Id", "Title", model.YearsId);

            return PartialView("_Edit", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Edit(EditFoodPlanDTO model)
        {
            try
            {
                if (model == null || model.Id <= 0)
                {
                    return Json(new
                    {
                        Status = false,
                        Message = "برنامه غذایی مورد نظر یافت نشد!"
                    });
                }

                var user = Session.GetUser();
                model.UserCreateId = user.Id;

                if (!ModelState.IsValid)
                {
                    var errors = ModelState.Values
                        .SelectMany(v => v.Errors)
                        .Select(e => e.ErrorMessage);

                    return Json(new
                    {
                        Status = false,
                        Message = string.Join("</br>", errors)
                    });
                }

                var organ = webApiManager.GetOrganInfoByOrganId(model.OrganId, access_token);
                model.OrganTitle = organ?.UnitTitle;

                var res = foodPlanManager.Update(model);
                return Json(res);
            }
            catch
            {
                return Json(new
                {
                    Status = false,
                    Message = "ویرایش اطلاعات با خطا همراه بوده است!"
                });
            }
        }

        #endregion

        #region حذف برنامه غذایی

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Delete(long id)
        {
            try
            {
                if (id <= 0)
                {
                    return Json(new
                    {
                        Status = false,
                        Message = "برنامه غذایی مورد نظر یافت نشد!"
                    });
                }

                var listFoodPlanDay = foodPlanDayManager
                    .GetAll()
                    .Where(d => d.FoodPlanId == id)
                    .ToList();

                if (listFoodPlanDay.Any())
                    foodPlanDayManager.DeleteRange(listFoodPlanDay);

                var res = foodPlanManager.Delete(id);

                return Json(new
                {
                    Status = res,
                    Message = res
                        ? "برنامه غذایی با موفقیت حذف شد"
                        : "حذف برنامه غذایی با خطا همراه بوده است! ابتدا مطمئن شوید که این برنامه غذایی در جای دیگری از سایت مورد استفاده قرار نگرفته است!"
                });
            }
            catch
            {
                return Json(new
                {
                    Status = false,
                    Message = "حذف برنامه غذایی با خطا همراه بوده است!"
                });
            }
        }

        #endregion

        #region افزودن وعده غذایی

        /// <summary>
        /// لیست وعده‌های غذایی برنامه
        /// </summary>
        /// <param name="id">شناسه برنامه غذایی</param>
        /// <returns></returns>
        [HttpPost]
        public IActionResult GetListFoodPlanDay(long id)
        {
            var searchModel = dataTableManager.GetSearchModel();
            var model = foodPlanDayManager.GetFoodPlanDayDataTableDTO(searchModel, id);

            return Json(model);
        }
        [HttpGet]
        public IActionResult GetMealPlanOverview(long id)
        {
            var plan = id > 0 ? foodPlanManager.GetEditDTO(id) : null;
            if (plan == null || plan.IsDeleted == true)
                return BadRequest(new { Status = false, Message = "برنامه غذایی مورد نظر یافت نشد یا حذف شده است." });

            var rows = foodPlanDayManager.GetFoodPlanDayListForPlan(id);
            var days = foodPlanDayManager.GetSelectListDaysDTO().OrderBy(x => x.Id).ToList();
            var meals = foodPlanDayManager.GetSelectListMealDTO().OrderBy(x => x.Id).ToList();
            var slots = days.SelectMany(day => meals.Select(meal =>
            {
                var foods = rows
                    .Where(x => x.DayId == day.Id && x.MealId == meal.Id)
                    .OrderBy(x => x.FoodTitle)
                    .Select(x => new
                    {
                        id = x.Id,
                        foodId = x.FoodId,
                        foodTitle = x.FoodTitle,
                        dessertTitle = x.FoodDesserTitle,
                        sideDishTitle = x.FoodDorchinTitle,
                        count = x.Count
                    })
                    .ToList();

                return new
                {
                    dayId = day.Id,
                    dayName = day.Title,
                    mealId = meal.Id,
                    mealName = meal.Title,
                    count = foods.Count,
                    foods
                };
            }));

            return Json(slots);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UpdateFoodPlanDayFood(long foodPlanId, long foodPlanDayId, long foodId, string title, string previousTitle, bool confirmSharedTitleChange)
        {
            try
            {
                var user = Session.GetUser();
                if (user == null || user.Id <= 0)
                    return Json(new { Status = false, Message = "نشست کاربری معتبر نیست؛ دوباره وارد شوید." });

                if (!ModelState.IsValid)
                    return Json(new { Status = false, Message = "اطلاعات غذا معتبر نیست." });

                var result = foodPlanDayManager.UpdateFoodPlanDayFood(foodPlanId, foodPlanDayId, foodId, title, previousTitle, confirmSharedTitleChange, user.Id);
                return Json(new
                {
                    Status = result.Status,
                    Message = result.Message,
                    FoodTitle = result.Status ? (string)result.Model : null
                });
            }
            catch
            {
                return Json(new { Status = false, Message = "ویرایش غذا انجام نشد؛ دوباره تلاش کنید." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult QuickCreateFood(FoodsCreateDTO model)
        {
            if (!ModelState.IsValid)
                return Json(new { Status = false, Message = "نام غذا را وارد کنید." });

            model.Title = model.Title?.Trim();
            if (string.IsNullOrWhiteSpace(model.Title) || model.Title.Length > 150 ||
                (model.FoodTypesId != 1 && model.FoodTypesId != 2 && model.FoodTypesId != 3))
            {
                return Json(new
                {
                    Status = false,
                    Message = "نام و گروه معتبر غذا را انتخاب کنید."
                });
            }

            var matches = foodManager.GetAll()
                .Where(x => x.IsDeleted != true && x.FoodTypesId == model.FoodTypesId &&
                    string.Equals(x.Title?.Trim(), model.Title, StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x.Id)
                .ToList();
            if (matches.Count > 1)
                return Json(new
                {
                    Status = false,
                    Message = "چند غذا با این عنوان وجود دارد (شناسه‌ها: " +
                        string.Join("، ", matches.Select(x => x.Id)) +
                        "). از فهرست انتخاب غذا، شناسه مورد نظر را انتخاب کنید."
                });

            var existing = matches.SingleOrDefault();
            if (existing != null)
                return Json(new
                {
                    Status = true,
                    Message = "این غذا از قبل تعریف شده و به فهرست انتخاب اضافه شد.",
                    Food = new { id = existing.Id, title = existing.Title, foodTypesId = existing.FoodTypesId }
                });

            var result = foodManager.CreateFoods(model);
            if (!result.Status)
                return Json(new { Status = false, Message = result.Message ?? "تعریف غذا انجام نشد." });

            var created = foodManager.GetAll()
                .Where(x => x.IsDeleted != true && x.FoodTypesId == model.FoodTypesId)
                .OrderByDescending(x => x.Id)
                .FirstOrDefault(x => string.Equals(
                    x.Title?.Trim(), model.Title, StringComparison.OrdinalIgnoreCase));

            if (created == null)
                return Json(new
                {
                    Status = false,
                    Message = "غذا ذخیره شد، اما برای انتخاب دوباره فهرست غذاها را بارگذاری کنید."
                });

            return Json(new
            {
                Status = true,
                Message = "غذا تعریف شد و آماده افزودن به برنامه است.",
                Food = new { id = created.Id, title = created.Title, foodTypesId = created.FoodTypesId }
            });
        }

        [HttpGet]
        public IActionResult LoadCreateFormAddFood(long foodPlanId)
        {
            var plan = foodPlanId > 0 ? foodPlanManager.GetEditDTO(foodPlanId) : null;
            if (plan == null || plan.IsDeleted == true)
                return NotFound(new { Status = false, Message = "برنامه غذایی مورد نظر یافت نشد یا حذف شده است." });

            FillFoodPlanDayViewData(foodPlanId, null);

            var model = new FoodPlanDayDataTableDTO
            {
                FoodPlanId = foodPlanId,
                FoodPlanDayId = 0
            };

            return PartialView("AddFoodPlanDay", model);
        }

        [HttpGet]
        public IActionResult LoadEditFoodPlanDay(long foodPlanDayId, long foodPlanId)
        {
            var plan = foodPlanId > 0 ? foodPlanManager.GetEditDTO(foodPlanId) : null;
            if (plan == null || plan.IsDeleted == true)
                return NotFound(new { Status = false, Message = "برنامه غذایی مورد نظر یافت نشد یا حذف شده است." });

            var model = foodPlanDayId > 0 ? foodPlanDayManager.GetFoodPlanDayEditDTO(foodPlanDayId) : null;
            if (model == null || model.IsDeleted == true || model.FoodPlanId != foodPlanId)
                return NotFound(new { Status = false, Message = "غذای مورد نظر در این برنامه غذایی یافت نشد." });

            // شناسه‌های فرم ویرایش از رکورد واقعی خوانده می‌شوند، نه از مقادیر ارسالی مرورگر.
            FillFoodPlanDayViewData(model.FoodPlanId, model.FoodPlanDayId);
            return PartialView("AddFoodPlanDay", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CreateAddFood(FoodPlanDayDataTableDTO model)
        {
            try
            {
                var user = Session.GetUser();
                model.UserCreateId = user.Id;

                if (!ModelState.IsValid)
                {
                    var errors = ModelState.Values
                        .SelectMany(v => v.Errors)
                        .Select(e => e.ErrorMessage);

                    return Json(new
                    {
                        Status = false,
                        Message = string.Join("</br>", errors)
                    });
                }

                // هر دو شناسه باید صریحاً ارسال شوند؛ صفر فقط برای افزودن ردیف جدید مجاز است.
                // اگر شناسه ویرایش ارسال نشود، نباید ناخواسته به مسیر ایجاد برود.
                if (!Request.HasFormContentType ||
                    !Request.Form.ContainsKey(nameof(FoodPlanDayDataTableDTO.FoodPlanId)) ||
                    !Request.Form.ContainsKey(nameof(FoodPlanDayDataTableDTO.FoodPlanDayId)) ||
                    model.FoodPlanId <= 0 || model.FoodPlanDayId < 0)
                {
                    return Json(new
                    {
                        Status = false,
                        Message = "اطلاعات برنامه یا ردیف غذا کامل نیست؛ پنجره مدیریت غذاها را دوباره باز کنید."
                    });
                }

                if (model.FoodPlanDayId == 0)
                {
                    var res = foodPlanDayManager.AddFoodPlanDay(model);

                    return Json(new
                    {
                        Status = res.Status,
                        Message = res.Status ? "وعده غذایی با موفقیت افزوده شد" : res.Message
                    });
                }
                else
                {
                    var res = foodPlanDayManager.UpdateFoodPlanDay(model);

                    return Json(new
                    {
                        Status = res.Status,
                        Message = res.Status ? "وعده غذایی با موفقیت ویرایش شد" : res.Message
                    });
                }
            }
            catch
            {
                return Json(new
                {
                    Status = false,
                    Message = "ثبت اطلاعات با خطا همراه بوده است!"
                });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DeleteFoodPlanDay(long id)
        {
            try
            {
                if (id <= 0)
                {
                    return Json(new
                    {
                        Status = false,
                        Message = "وعده غذایی مورد نظر یافت نشد!"
                    });
                }

                var res = foodPlanDayManager.Delete(id);

                return Json(new
                {
                    Status = res,
                    Message = res
                        ? "وعده غذایی با موفقیت حذف شد"
                        : "حذف وعده غذایی با خطا همراه بوده است! ابتدا مطمئن شوید که این وعده غذایی در جای دیگری از سایت مورد استفاده قرار نگرفته است!"
                });
            }
            catch
            {
                return Json(new
                {
                    Status = false,
                    Message = "حذف وعده غذایی با خطا همراه بوده است!"
                });
            }
        }

        /// <summary>
        /// مقداردهی ViewData های فرم افزودن/ویرایش وعده غذایی
        /// </summary>
        /// <param name="foodPlanId">شناسه برنامه غذایی</param>
        /// <param name="foodPlanDayId">شناسه برنامه غذایی روز</param>
        private void FillFoodPlanDayViewData(long foodPlanId, long? foodPlanDayId)
        {
            ViewData["Meals"] = new SelectList(foodPlanDayManager.GetSelectListMealDTO(), "Id", "Title");
            ViewData["Days"] = new SelectList(foodPlanDayManager.GetSelectListDaysDTO(), "Id", "Title");
            ViewData["Foods"] = new SelectList(foodPlanDayManager.GetSelectListFoodDTO()
                .OrderBy(x => x.Title).ThenBy(x => x.Id)
                .Select(x => new { x.Id, Title = x.Title + " (شناسه " + x.Id + ")" }).ToList(), "Id", "Title");
            ViewData["FoodDesser"] = new SelectList(foodPlanDayManager.GetSelectListFoodDesserDTO()
                .OrderBy(x => x.Title).ThenBy(x => x.Id)
                .Select(x => new { x.Id, Title = x.Title + " (شناسه " + x.Id + ")" }).ToList(), "Id", "Title");
            ViewData["FoodDorchin"] = new SelectList(foodPlanDayManager.GetSelectListFoodDorchinDTO()
                .OrderBy(x => x.Title).ThenBy(x => x.Id)
                .Select(x => new { x.Id, Title = x.Title + " (شناسه " + x.Id + ")" }).ToList(), "Id", "Title");
            ViewData["FoodPlanId"] = foodPlanId;
            ViewData["FoodPlanDayId"] = foodPlanDayId;
        }

        #endregion
    }
}