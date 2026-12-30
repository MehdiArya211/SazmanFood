using BLL;
using BLL.FajrLog;
using Food.Services.LoginGallery;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Cryptography;
using System.Text;
using BLL.Interface;
using DTO.User;
using ITOWebApiClient;
using FajrLog.Enum;
using Microsoft.AspNetCore.Mvc;
using Services.CookieServices;
using Services.RedisService;
using Services.SessionServices;
using Utilities.Extentions;
using Food.Hubs.ZP;


namespace Food.Controllers;

/// <summary>
/// صفحه لاگین کاربران با یوزر پس
/// </summary>
public class AuthenticationController : Controller
{
    private readonly IAuthManager AuthManager;
    private readonly IUserLogManager UserLogManager;
    private readonly IConstantManager ConstantManager;
    private readonly IRedisManager Redis;
    private readonly ISession Session;
    private readonly IFajrLogManager FajrLogManager;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AuthenticationController> _logger;
    private readonly IUserManager UserManager;
    private readonly IWebApiManager WebApiManager;
    private readonly ApiTokenCacheClient ApiTokenClient;
    private readonly IMemoryCache _faceEventCache;
    private readonly IReservationUserProvisioningManager _reservationUserProvisioning;
    private readonly FaceKioskIdentity _faceKioskIdentity;
    private readonly KioskRegistryOptions _kioskRegistryOptions;
    private readonly LoginGalleryStore _loginGalleryStore;
    private static readonly object FaceProofSync = new();
    private const string FaceChallengeSessionKey = "FaceLoginChallenge";
    private const string FaceKioskSessionKey = "FaceLoginKioskId";
    private const string PendingPersonnelCodeKey = "InitialPersonnelLogin:Code";
    private const string PendingPersonnelIdKey = "InitialPersonnelLogin:PersonId";
    private const string PendingPersonnelTimeKey = "InitialPersonnelLogin:Timestamp";
    private static readonly TimeSpan InitialPersonnelLoginLifetime = TimeSpan.FromMinutes(5);

    private void ClearPendingPersonnelLogin()
    {
        HttpContext.Session.Remove(PendingPersonnelCodeKey);
        HttpContext.Session.Remove(PendingPersonnelIdKey);
        HttpContext.Session.Remove(PendingPersonnelTimeKey);
    }

    private bool GetPendingPersonnelLogin(out string personnelCode, out long personId)
    {
        personnelCode = HttpContext.Session.GetString(PendingPersonnelCodeKey);
        personId = 0;
        var idValue = HttpContext.Session.GetString(PendingPersonnelIdKey);
        var timeValue = HttpContext.Session.GetString(PendingPersonnelTimeKey);
        if (string.IsNullOrWhiteSpace(personnelCode) ||
            !long.TryParse(idValue, out personId) || personId <= 0 ||
            !long.TryParse(timeValue, out long issuedUnixSeconds))
        {
            ClearPendingPersonnelLogin();
            return false;
        }

        try
        {
            var issued = DateTimeOffset.FromUnixTimeSeconds(issuedUnixSeconds);
            if (issued > DateTimeOffset.UtcNow ||
                DateTimeOffset.UtcNow - issued > InitialPersonnelLoginLifetime)
            {
                ClearPendingPersonnelLogin();
                return false;
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            ClearPendingPersonnelLogin();
            return false;
        }

        return true;
    }

    private sealed record VerifiedFaceProof(int KioskId, long EnrollId);



    public AuthenticationController(IAuthManager _AuthManager, IUserLogManager _UserLogManager,
        IConfiguration configuration,
        IRedisManager _Redis,
        IConstantManager constantManager,
        ILogger<AuthenticationController> logger,
        IUserManager userManager,
        IWebApiManager webApiManager,
        ApiTokenCacheClient apiTokenClient,
        IMemoryCache faceEventCache,
        IReservationUserProvisioningManager reservationUserProvisioning,
        FaceKioskIdentity faceKioskIdentity,
        KioskRegistryOptions kioskRegistryOptions,
        LoginGalleryStore loginGalleryStore,
        IFajrLogManager fajrLogManager = null
        ) : base()
    {
        _configuration = configuration;
        _logger = logger;
        UserManager = userManager;
        WebApiManager = webApiManager;
        ApiTokenClient = apiTokenClient;
        _faceEventCache = faceEventCache;
        _reservationUserProvisioning = reservationUserProvisioning;
        _faceKioskIdentity = faceKioskIdentity;
        _kioskRegistryOptions = kioskRegistryOptions;
        _loginGalleryStore = loginGalleryStore;
        AuthManager = _AuthManager;
        UserLogManager = _UserLogManager;
        Redis = _Redis;
        Session = Redis.ContextAccessor.HttpContext.Session;
        ConstantManager = constantManager;
        FajrLogManager = fajrLogManager;
    }

    #region لاگین به پنل کاربر
    /// <summary>
    /// لاگین
    /// </summary>
    public IActionResult Index(long? mid)
    {
        if (mid == null)
        {
            var user = Session.GetUser();
            if (user != null)
                return RedirectToAction("Index", "Dashboard", new { area = "Admin" });

            // ورود عادی همیشه از صفحه تشخیص چهره آغاز می‌شود.
            return RedirectToAction(nameof(IndexZP));
        }

        // احراز هویت مجدد منوهای حساس مستقیماً فرم نام کاربری را نمایش می‌دهد.
        return View();
    }


    [HttpGet]
    public IActionResult LoginGalleryImages()
    {
        var images = _loginGalleryStore.List(activeOnly: true)
            .Select(image => new { title = image.Title, src = Url.Action(nameof(LoginGalleryImage), new { id = image.Id }) });
        return Json(images);
    }

    [HttpGet]
    [ResponseCache(Duration = 60, Location = ResponseCacheLocation.Client)]
    public IActionResult LoginGalleryImage(Guid id)
    {
        var allowInactive = Session.GetUser() is { IsEnabled: true, RoleId: Domain.Constants.RoleConstant.Admin };
        var image = _loginGalleryStore.Read(id, activeOnly: !allowInactive);
        return image == null ? NotFound() : File(image.Value.Bytes, image.Value.ContentType);
    }

    public IActionResult Login()
    {

        //var showCaptcha = HttpContext.GetCookieShowCaptcha();
        //if (showCaptcha)
        //    ViewBag.captcha = true;

        return View("index");
    }

    /// <summary>
    /// لاگین با یوزر پس
    /// </summary>
    /// <param name="Mobile">نام کاربری</param>
    /// <param name="Password">پسورد</param>
    /// <param name="MenuId">اگر لاگین جهت احراز هویت مجدد برای منو خاص بود مقدار دارد</param>
    /// <param name="RetUrl"></param>
    /// <returns></returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(string Mobile, string Password, string Captcha, string RetUrl, long? MenuId)
    {
        Mobile = Mobile?.Trim().ToLower().ToEnglishNumber().ToPersianCharacter();
        // رمز حساب‌های قدیمی ممکن است با فاصله یا ارقام فارسی ذخیره شده باشد.
        // پیش از امتحان نسخه استانداردشده، مقدار واقعی واردشده را نگه می‌داریم.
        var enteredPassword = Password;
        Password = Password?.Trim().ToEnglishNumber();

        if (string.IsNullOrWhiteSpace(Mobile) || string.IsNullOrWhiteSpace(Password))
        {
            ViewBag.Error = "نام کاربری و کلمه عبور الزامی هستند.";
            return View("Index");
        }

        FajrActionType fajrActionType = MenuId == null ? FajrActionType.logIn : FajrActionType.logInSecurePage;

        #region بررسی تعداد تلاش برای لاگین و قفل بودن حساب کاربری
        //لاگ دفعات تلاش برای لاگین
        var loginLog = await Redis.db.SetLoginLog(Mobile);
        var FailedLoginCount = ConstantManager.GetFailedLoginCount();
        //if (loginLog != null && loginLog.Count > FailedLoginCount)
        //{
        //    fajrActionType = FajrActionType.BlockUser;
        //    var diff = (int)(loginLog.CreateDate.AddMinutes(20) - DateTime.Now).TotalMinutes;
        //    await Redis.db.SetLoginLog(Redis.ContextAccessor, fajrActionType, Mobile, null, null, false, $"مسدود شدن حساب کاربری تا {diff} دقیقه دیگر به دلیل {loginLog.Count} بار ورود اشتباه کلمه عبور. ");
        //    ViewBag.Error = $"حساب کاربری شما بدلیل ورود اشتباه کلمه عبور تا {diff} دقیقه آینده مسدود می باشد.";
        //    return View();
        //}
        #endregion

        #region بررسی کپچا در صورت وجود
        // برای دفعات بعدی لاگین در صورت اشتباه وارد کردن کلمه عبور، کپچا نشان داده شود
        //ViewBag.captcha = true;
        //var showCaptcha = HttpContext.GetCookieShowCaptcha();
        //HttpContext.SetCookieShowCaptcha();

        //if (showCaptcha)
        //{
        //    var captcha = HttpContext.Session.GetString("Captcha")?.Trim().ToEnglishNumber();
        //    if (string.IsNullOrEmpty(captcha) || captcha != Captcha)
        //    {
        //        await Redis.db.SetLoginLog(Redis.ContextAccessor, fajrActionType, Mobile, null, null, false, "کد امنیتی صحیح نیست!");
        //        ViewBag.Error = "کد امنیتی صحیح نیست!";
        //        return View();
        //    }
        //}
        #endregion

        #region عملیات لاگین
        // هر ورود با رمز، مجوز استثنای ورود چهره قبلی را حذف می‌کند.
        HttpContext.Session.Remove("VerifiedFaceLogin");

        var res = AuthManager.Login(Mobile, enteredPassword);
        if (!res.Status && !string.Equals(enteredPassword, Password, StringComparison.Ordinal))
            res = AuthManager.Login(Mobile, Password);
        var User = res.Model as UserSessionDTO;

        // برای فردی که حساب سامانه ندارد، فقط برابر بودن رمز و نام کاربری
        // با کد پرسنلی رسمی، درخواست اولین ورود را آغاز می‌کند. حساب فقط
        // پس از تطبیق دقیق کد با سرویس رسمی پرسنل ساخته می‌شود.
        bool firstTimePersonnelCode =
            MenuId == null &&
            !res.Status &&
            User == null &&
            string.Equals(Mobile, Password, StringComparison.Ordinal) &&
            Mobile.Length <= 20 &&
            Mobile.All(ch => ch >= '0' && ch <= '9') &&
            long.TryParse(Mobile, out long enrollmentNumber) &&
            enrollmentNumber > 0;

        if (firstTimePersonnelCode && !UserManager.ExistsByUsername(Mobile))
        {
            try
            {
                var accessToken = await ApiTokenClient.GetApiToken(
                    CustomSettings.Instance.ClientId,
                    CustomSettings.Instance.Scope,
                    CustomSettings.Instance.ClientSecret,
                    CustomSettings.Instance.ROPC_UserName,
                    CustomSettings.Instance.ROPC_Password);

                if (string.IsNullOrWhiteSpace(accessToken))
                    throw new InvalidOperationException("توکن معتبر سرویس پرسنل موجود نیست.");

                var person = WebApiManager.GetPersonalByPersonCode(Mobile, accessToken);
                if (person == null ||
                    !string.Equals(
                        person.personalCode?.Trim().ToEnglishNumber().ToPersianCharacter(),
                        Mobile,
                        StringComparison.Ordinal))
                {
                    res.Message = "کد پرسنلی در سامانه یافت نشد. لطفاً کد را بررسی کنید.";
                }
                else
                {
                    var fullName = !string.IsNullOrWhiteSpace(person.FullName)
                        ? person.FullName
                        : $"{person.FirstName} {person.LastName}".Trim();

                    var provisioningResult =
                        _reservationUserProvisioning.EnsureReservationUser(
                            person.Id > 0 ? person.Id : null,
                            Mobile,
                            fullName,
                            person.MelliCode,
                            null,
                            0,
                            person.UnitCode);

                    if (!provisioningResult.Status)
                    {
                        res.Message = provisioningResult.Message;
                    }
                    else
                    {
                        // حساب اولیه با رمز هش‌شده کد پرسنلی ساخته شده است.
                        // ورود عادی، نشست و توکن را می‌سازد و پایین‌تر کاربر
                        // به اجبار به صفحه تغییر رمز منتقل می‌شود.
                        res = AuthManager.Login(Mobile, Password);
                        User = res.Model as UserSessionDTO;

                        if (res.Status && User != null)
                        {
                            _logger.LogInformation(
                                "ورود اولیه پس از تأیید کد پرسنلی و ایجاد/بازیابی حساب انجام شد. UserId: {UserId}",
                                User.Id);
                        }
                        else
                        {
                            res.Message =
                                "حساب پرسنلی پیدا شد، اما این کد به‌عنوان رمز اولیه قابل استفاده نیست. برای بررسی با مدیر سامانه تماس بگیرید.";
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "استعلام یا آماده‌سازی حساب برای ورود اولیه با کد پرسنلی ناموفق بود.");
                res.Message =
                    "امکان بررسی اطلاعات در حال حاضر نیست. دوباره تلاش کنید.";
            }
        }

        if (!res.Status && User == null && string.IsNullOrWhiteSpace(res.Message))
        {
            res.Message = "نام کاربری یا کلمه عبور معتبر نیست.";
        }

        if (!res.Status || User == null)
        {
            await Redis.db.SetLoginLog(
                Redis.ContextAccessor,
                fajrActionType,
                Mobile,
                User?.FullName,
                User?.Id,
                false,
                res.Message);

            ViewBag.Error = res.Message;
            ViewBag.InvalidLogin = true;
            return View();
        }
        #endregion

        #region اطلاعات ردیس و کوکی
        ClearPendingPersonnelLogin();

        if (MenuId == null)
        {
            // افزودن توکن کاربر به ردیس برای جلوگیری از لاگین همزمان 2 نفر با یک اکانت
            var token = await Redis.db.SetLoginToken(User.Id);

            // افزودن توکن به کوکی
            HttpContext.SetCookieUserToken(token);
        }
        else
        {
            // اگر لاگین جهت احراز هویت مجدد برای منو خاص بود، اطلاعات درون ردیس ذخیره شود
            await Redis.db.SetUserReAuthorizeMenu((int)MenuId, User.Id);
        }
        // حذف اطلاعات مربوط به کنترل تعداد دفعات تلاش برای لاگین
        await Redis.db.RemoveLoginLog(Mobile);
        #endregion

        // ورود با نام کاربری نباید از مجوز نشست ورود چهره قبلی استفاده کند.
        HttpContext.Session.Remove("VerifiedFaceLogin");
        if (MenuId == null)
        {
            ClearFacePrintState();
            HttpContext.Session.SetString("LoginMethod", "Password");
            HttpContext.Session.Remove(Food.Services.IdleSessions.IdleSessionService.ActivityKey);
        }

        // کاربری که با کد پرسنلی ساخته شده، پیش از دسترسی به سامانه
        // باید رمز اولیه خود را تغییر دهد.
        if (!User.PasswordIsChanged)
        {
            return RedirectToAction(
                "ChangePassword",
                "Profile",
                new { area = "Admin" });
        }

        // احراز هویت مجدد منو، کاربر را به همان مسیر داخلی برمی‌گرداند.
        if (MenuId.HasValue && !string.IsNullOrWhiteSpace(RetUrl) && Url.IsLocalUrl(RetUrl))
            return LocalRedirect(RetUrl);

        return RedirectToAction("Index", "Reserve", new { area = "ReserveManagment" });
    }
    #endregion

    #region ورود با چهره
    public IActionResult LoginPerson()
    {
        // مسیر قدیمی برای حفظ سازگاری، به صفحه فعال تشخیص چهره هدایت می‌شود.
        return RedirectToAction(nameof(IndexZP));
    }



    #endregion

    #region ZP

    [HttpGet]
    public IActionResult IndexZP(long? mid)
    {
        var hubBaseUrl = _configuration["ApiAddress:Refit"]?.TrimEnd('/');

        if (mid == null)
        {
            var currentUser = HttpContext.Session.GetUser();
            if (currentUser != null)
                return RedirectToAction("Index", "Dashboard", new { area = "Admin" });
        }

        int browserKioskId;
        try
        {
            browserKioskId = _faceKioskIdentity.GetOrCreateAsync(
                HttpContext, _logger, _kioskRegistryOptions).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "بازیابی شناسه کیوسک از بانک دستگاه‌ها ناموفق بود.");
            ViewBag.KioskId = 0;
            ViewBag.ApiBaseUrl = hubBaseUrl;
            ViewBag.KioskRegistryError = ex.Message.Contains("این مرورگر هنوز به دستگاهی متصل نشده", StringComparison.Ordinal)
                ? "این مرورگر هنوز به دستگاهی متصل نشده است. مدیر سامانه باید از منوی «مدیریت کیوسک‌ها و دستگاه‌ها» این مرورگر را به دستگاه مربوط وصل کند."
                : "شناسه این دستگاه از بانک دستگاه‌ها دریافت نشد. اتصال بانک دستگاه‌ها و رکورد دستگاه را بررسی کنید.";
            return View("IndexZP");
        }

        // برای هر نمایش صفحه یک چالش تصادفیِ مستقل از کد پرسنلی ساخته
        // می‌شود. سرویس معتبر ZP باید همان چالش را در رویداد امضاشده
        // برگرداند؛ رویداد کاربر دیگر یا مرورگر دیگر پذیرفته نمی‌شود.
        var challenge = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        HttpContext.Session.SetString(FaceChallengeSessionKey, challenge);
        HttpContext.Session.SetInt32(FaceKioskSessionKey, browserKioskId);
        _faceEventCache.Set(
            $"FacePending:{challenge}",
            browserKioskId,
            TimeSpan.FromMinutes(3));

        ViewBag.ApiBaseUrl = hubBaseUrl;
        ViewBag.KioskId = browserKioskId;
        ViewBag.FaceChallenge = challenge;
        // ZP فعلی از قرارداد Register(kioskId) استفاده می‌کند.
        ViewBag.AllowLegacyFaceLogin =
            _configuration.GetValue<bool?>("FaceLogin:AllowLegacyZpEvents") ?? true;

        _logger.LogInformation(
            "صفحه انتظار چهره ایجاد شد. KioskId: {KioskId}",
            browserKioskId);

        var showCaptcha = HttpContext.GetCookieShowCaptcha();
        if (showCaptcha)
            ViewBag.captcha = true;

        return View("IndexZP");
    }

    /// <summary>
    /// دریافت اعلان امضاشده از سرویس معتبر ZP.
    /// فقط سرویس دستگاه (نه JavaScript مرورگر) باید این endpoint را فراخوانی کند.
    /// Message-to-sign: KioskId:EnrollId:TimestampUtc:Nonce:SessionChallenge
    /// Signature: HMAC-SHA256 hex با FaceLogin:WebhookSecret
    /// </summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public IActionResult RecordVerifiedFace([FromBody] VerifiedFaceEvent payload)
    {
        var secret = _configuration["FaceLogin:WebhookSecret"];
        if (string.IsNullOrWhiteSpace(secret) || secret.Length < 32)
        {
            _logger.LogError(
                "امضای رویداد چهره فعال نیست: Secret معتبر تنظیم نشده است.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        if (payload == null || payload.KioskId <= 0 ||
            payload.EnrollId <= 0 || payload.TimestampUtc <= 0 ||
            string.IsNullOrWhiteSpace(payload.Nonce) ||
            payload.Nonce.Length > 100 ||
            string.IsNullOrWhiteSpace(payload.SessionChallenge) ||
            payload.SessionChallenge.Length != 64 ||
            !payload.SessionChallenge.All(x =>
                (x >= '0' && x <= '9') || (x >= 'A' && x <= 'F')) ||
            string.IsNullOrWhiteSpace(payload.Signature))
        {
            return BadRequest();
        }

        DateTimeOffset timestamp;
        try
        {
            timestamp = DateTimeOffset.FromUnixTimeSeconds(payload.TimestampUtc);
        }
        catch (ArgumentOutOfRangeException)
        {
            return BadRequest();
        }

        if (Math.Abs((DateTimeOffset.UtcNow - timestamp).TotalSeconds) > 30)
            return Unauthorized();

        // امضای دستگاه لینوکسی و وب‌سرور ویندوزی باید مستقل
        // از فرهنگ/زبان پیش‌فرض سیستم دقیقاً روی یک رشته محاسبه شود.
        var signedMessage = FormattableString.Invariant(
            $"{payload.KioskId}:{payload.EnrollId}:{payload.TimestampUtc}:{payload.Nonce}:{payload.SessionChallenge}");

        try
        {
            var provided = Convert.FromHexString(payload.Signature.Trim());
            var expected = HMACSHA256.HashData(
                Encoding.UTF8.GetBytes(secret),
                Encoding.UTF8.GetBytes(signedMessage));

            if (!CryptographicOperations.FixedTimeEquals(provided, expected))
                return Unauthorized();
        }
        catch (FormatException)
        {
            return Unauthorized();
        }

        var challengeKey = $"FacePending:{payload.SessionChallenge}";
        var replayKey = $"VerifiedFaceNonce:{payload.KioskId}:{payload.Nonce}";
        var proofKey = $"FaceVerified:{payload.SessionChallenge}";

        lock (FaceProofSync)
        {
            // امضا کافی نیست: چالش باید از صفحه انتظار واقعی
            // صادر شده باشد، در همان کیوسک و هنوز معتبر باشد.
            if (!_faceEventCache.TryGetValue(challengeKey, out int pendingKiosk) ||
                pendingKiosk != payload.KioskId)
                return Conflict();

            if (_faceEventCache.TryGetValue(replayKey, out _) ||
                _faceEventCache.TryGetValue(proofKey, out _))
                return Conflict();

            _faceEventCache.Set(replayKey, true, TimeSpan.FromMinutes(3));
            _faceEventCache.Set(
                proofKey,
                new VerifiedFaceProof(payload.KioskId, payload.EnrollId),
                TimeSpan.FromSeconds(45));
        }

        _logger.LogInformation(
            "رویداد امضاشده و وابسته به نشست چهره تأیید شد. KioskId: {KioskId}, EnrollId: {EnrollId}",
            payload.KioskId, payload.EnrollId);

        return Ok(new { Status = true });
    }

    private bool ConsumeVerifiedFaceEvent(int kioskId, long enrollId)
    {
        var challenge = HttpContext.Session.GetString(FaceChallengeSessionKey);
        if (string.IsNullOrWhiteSpace(challenge))
            return false;

        var proofKey = $"FaceVerified:{challenge}";
        lock (FaceProofSync)
        {
            if (!_faceEventCache.TryGetValue(
                    proofKey, out VerifiedFaceProof proof) ||
                proof.KioskId != kioskId || proof.EnrollId != enrollId)
                return false;

            _faceEventCache.Remove(proofKey);
            _faceEventCache.Remove($"FacePending:{challenge}");
            HttpContext.Session.Remove(FaceChallengeSessionKey);
            return true;
        }
    }

    private bool ConsumeLegacyFaceChallenge(int kioskId)
    {
        var challenge = HttpContext.Session.GetString(FaceChallengeSessionKey);
        if (string.IsNullOrWhiteSpace(challenge))
            return false;

        var challengeKey = $"FacePending:{challenge}";
        lock (FaceProofSync)
        {
            if (!_faceEventCache.TryGetValue(challengeKey, out int pendingKiosk) ||
                pendingKiosk != kioskId)
                return false;

            _faceEventCache.Remove(challengeKey);
            HttpContext.Session.Remove(FaceChallengeSessionKey);
            return true;
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> FinalizeFaceLogin(int kioskId, long enrollId)
    {
        _logger.LogInformation(
            "ورود بیومتریک: درخواست ورود دریافت شد. KioskId: {KioskId}، کد پرسنلی: {EnrollId}",
            kioskId,
            enrollId);

        var browserStatus = Request.Headers["X-Face-Status"].ToString() == "1";
        string lookupOutcome = "NotStarted";
        string accountOutcome = "NotStarted";
        int personnelHttpStatus = 0;
        int? lookupCodeLength = null;
        int? returnedCodeLength = null;
        IActionResult FaceFailure()
        {
            if (!browserStatus) return RedirectToAction("IndexZP");
            var message = TempData["FaceLoginMessage"]?.ToString() ?? "ورود با چهره ناموفق بود.";
            TempData.Remove("FaceLoginMessage");
            return Json(new { status = false, lookup = lookupOutcome, account = accountOutcome,
                personnelHttpStatus = personnelHttpStatus == 0 ? (int?)null : personnelHttpStatus,
                lookupCodeLength, returnedCodeLength, traceId = HttpContext.TraceIdentifier, message });
        }

        if (kioskId <= 0 || enrollId <= 0)
        {
            _logger.LogWarning(
                "ورود بیومتریک: اطلاعات نامعتبر است. KioskId: {KioskId}، کد پرسنلی: {EnrollId}",
                kioskId,
                enrollId);

            TempData["FaceLoginMessage"] = "اطلاعات ورود معتبر نیست.";
            return FaceFailure();
        }

        if (!_faceKioskIdentity.TryGet(HttpContext, out var browserKioskId) ||
            browserKioskId != kioskId ||
            HttpContext.Session.GetInt32(FaceKioskSessionKey) != kioskId)
        {
            _logger.LogWarning("درخواست ورود با شناسه کیوسک ناشناس. KioskId: {KioskId}", kioskId);
            TempData["FaceLoginMessage"] = "شناسه دستگاه ورود معتبر نیست.";
            return FaceFailure();
        }

        // قرارداد قدیمی ZP فقط Register(kioskId) و کد پرسنلی را ارسال می‌کند.
        // این مسیر تنها با تنظیم صریح سازگاری فعال است و همچنان به نشست همان
        // صفحه، Anti-forgery، و تطبیق شناسه مرورگر کیوسک محدود می‌ماند.
        var verifiedFace = ConsumeVerifiedFaceEvent(kioskId, enrollId);
        if (!verifiedFace &&
            (_configuration.GetValue<bool?>("FaceLogin:AllowLegacyZpEvents") ?? true))
        {
            verifiedFace = ConsumeLegacyFaceChallenge(kioskId);
        }

        if (!verifiedFace)
        {
            _logger.LogWarning(
                "ورود چهره بدون اثبات معتبر یا نشست فعال رد شد. KioskId: {KioskId}, EnrollId: {EnrollId}",
                kioskId, enrollId);
            TempData["FaceLoginMessage"] =
                "تأیید تشخیص چهره برای این نشست دریافت نشده یا منقضی شده است. دوباره روبه‌روی دستگاه قرار بگیرید.";
            return FaceFailure();
        }

        // بعضی سازمان‌ها کد پرسنلی را با صفرهای ابتدایی ذخیره می‌کنند.
        // طول کد فقط در صورت تنظیم صریح مشخص می‌شود؛ مقدار پیش‌فرض
        // همان کد واقعی فرستاده‌شده از دستگاه است.
        var personCode = enrollId.ToString();
        var configuredCodeLength =
            _configuration.GetValue<int>("FaceLogin:PersonnelCodeLength");
        if (configuredCodeLength > 0 && configuredCodeLength <= 30)
            personCode = personCode.PadLeft(configuredCodeLength, '0');

        // اگر این احراز چهره برای ورود اولیه از صفحه رمز آغاز شده،
        // فرد شناسایی‌شده باید دقیقاً همان فرد استعلام‌شده باشد.
        bool isPendingInitialLogin = GetPendingPersonnelLogin(
            out string pendingPersonnelCode, out long pendingPersonId);
        if (isPendingInitialLogin)
        {
            // کدهای دارای صفر ابتدای رشته ممکن است در خود دستگاه
            // به صورت عدد صحیح ارسال شوند. تنها مقایسه امن: عدد
            // شناسایی‌شده با مقدار عددی همان کد رسمی در نشست.
            if (!long.TryParse(pendingPersonnelCode, out long expectedEnrollId) ||
                expectedEnrollId != enrollId)
            {
                _logger.LogWarning(
                    "چهره تشخیص‌داده‌شده با درخواست ورود اولیه مطابقت ندارد.");
                ClearPendingPersonnelLogin();
                TempData["FaceLoginMessage"] =
                    "چهره شناسایی‌شده با کد پرسنلی درخواست‌کننده مطابقت ندارد.";
                return FaceFailure();
            }

            // استعلام مجدد با کد رسمی ثبت‌شده در سرویس پرسنل.
            personCode = pendingPersonnelCode;
            //personCode = "99033010";
        }

        _logger.LogInformation("ورود چهره: بررسی حساب موجود آغاز شد. KioskId: {KioskId}, EnrollId: {EnrollId}", kioskId, enrollId);
        var user = AuthManager.LoginWithFaceZP(personCode);
        if (user != null)
        {
            lookupOutcome = "SkippedExistingAccount";
            accountOutcome = "Existing";
        }
        if (isPendingInitialLogin && user != null &&
            (user.PersonId.HasValue && user.PersonId.Value != pendingPersonId ||
             !string.Equals(user.Username, pendingPersonnelCode,
                 StringComparison.Ordinal)))
        {
            HttpContext.Session.RemoveUser();
            ClearPendingPersonnelLogin();
            _logger.LogWarning(
                "شناسه یا نام کاربری حساب موجود با استعلام سرویس پرسنل تطابق ندارد.");
            TempData["FaceLoginMessage"] =
                "اطلاعات حساب موجود با هویت استعلام‌شده مطابقت ندارد. با مدیر تماس بگیرید.";
            return FaceFailure();
        }

        if (user == null && verifiedFace)
        {
            try
            {
                // صرفاً شناسایی معتبر و امضاشده دستگاه اجازه ساخت حساب جدید می‌دهد.
                var accessToken = await ApiTokenClient.GetApiToken(
                    CustomSettings.Instance.ClientId,
                    CustomSettings.Instance.Scope,
                    CustomSettings.Instance.ClientSecret,
                    CustomSettings.Instance.ROPC_UserName,
                    CustomSettings.Instance.ROPC_Password);

                if (string.IsNullOrWhiteSpace(accessToken))
                    throw new InvalidOperationException("سرویس احراز هویت پرسنل توکن معتبری برنگرداند.");

                _logger.LogInformation("ورود چهره: استعلام سرویس پرسنل آغاز شد. KioskId: {KioskId}, EnrollId: {EnrollId}", kioskId, enrollId);
                lookupCodeLength = personCode.Length;
                var serviceBase = CustomSettings.Instance.ApiPersonelUrl;
                if (Uri.TryCreate(serviceBase, UriKind.Absolute, out var serviceUri))
                    _logger.LogInformation(
                        "ورود چهره: مسیر سرویس پرسنل. Host: {Host}, BasePath: {BasePath}, Endpoint: GetPersonalByPersonalCode",
                        serviceUri.Host, serviceUri.AbsolutePath);
                var lookupTimer = System.Diagnostics.Stopwatch.StartNew();
                var person = WebApiManager.GetPersonalByPersonCode(
                    personCode, accessToken, out personnelHttpStatus);
                lookupTimer.Stop();
                var returnedCode = person?.personalCode?.Trim().ToEnglishNumber();
                returnedCodeLength = returnedCode?.Length;

                // ZP transmits an integer and may strip leading zeroes from
                // the official personnel code. Accept only the same numeric identity.
                var sameCode = string.Equals(returnedCode, personCode, StringComparison.Ordinal);
                if (!sameCode &&
                    long.TryParse(returnedCode, out var returnedNumericCode) &&
                    long.TryParse(personCode, out var requestedNumericCode))
                    sameCode = returnedNumericCode == requestedNumericCode;

                var lookupResult = person == null
                    ? personnelHttpStatus == 404 ? "NotFound" : "EmptyResponse"
                    : !sameCode ? "CodeMismatch"
                    // بعضی نسخه‌های سرویس کد پرسنلی را برمی‌گردانند اما شناسه داخلی (Id) را نه.
                    // کد پرسنلیِ تطبیق‌داده‌شده برای ایجاد حساب کافی است؛ شناسه فقط در صورت وجود باید تطبیق کند.
                    : isPendingInitialLogin && person.Id > 0 && person.Id != pendingPersonId
                        ? "PersonIdMismatch"
                        : "Found";
                if (lookupResult == "Found" && person.Id <= 0)
                    lookupResult = "FoundWithoutPersonId";
                lookupOutcome = lookupResult;
                _logger.LogInformation(
                    "ورود چهره: نتیجه استعلام پرسنل. KioskId: {KioskId}, EnrollId: {EnrollId}, HttpStatus: {HttpStatus}, Result: {Result}, ReturnedPersonIdPresent: {PersonIdPresent}, RequestedCodeLength: {RequestedLength}, ReturnedCodeLength: {ReturnedLength}, DurationMs: {DurationMs}",
                    kioskId, enrollId, personnelHttpStatus, lookupResult, person?.Id > 0,
                    lookupCodeLength, returnedCodeLength, lookupTimer.ElapsedMilliseconds);

                if (lookupResult != "Found" && lookupResult != "FoundWithoutPersonId")
                {
                    TempData["FaceLoginMessage"] = lookupResult switch
                    {
                        "NotFound" =>
                            "سرویس پرسنلی برای کد دریافت‌شده از دستگاه پاسخی پیدا نکرد. کد دستگاه و نشانی سرویس را بررسی کنید.",
                        "EmptyResponse" =>
                            "سرویس پرسنلی پاسخ موفق اما بدون اطلاعات قابل استفاده برگرداند.",
                        "CodeMismatch" =>
                            "کد پرسنلی پاسخ سرویس با کد شناسایی‌شده توسط دستگاه مطابقت ندارد.",
                        "PersonIdMismatch" =>
                            "شناسه داخلی پاسخ سرویس با اطلاعات ورود اولیه مطابقت ندارد. با مدیر سامانه تماس بگیرید.",
                        _ =>
                            "هویت پرسنل با درخواست ورود اولیه مطابقت ندارد."
                    };
                    return FaceFailure();
                }

                // Use the official code from the verified personnel response
                // for new face accounts; password-based first login retains its
                // originally requested code for the separate identity check.
                if (!isPendingInitialLogin)
                    personCode = returnedCode;

                var fullName = !string.IsNullOrWhiteSpace(person.FullName)
                    ? person.FullName
                    : $"{person.FirstName} {person.LastName}".Trim();

                _logger.LogInformation("ورود چهره: پرسنل تأیید شد؛ ساخت یا بازیابی حساب آغاز شد. EnrollId: {EnrollId}, PersonId: {PersonId}", enrollId, person.Id);
                var result = _reservationUserProvisioning.EnsureReservationUser(
                    person.Id > 0 ? person.Id : null,
                    personCode,
                    fullName,
                    person.MelliCode,
                    null,
                    0, // ایجاد خودکار توسط سرویس، نه یک کاربر پنل
                    person.UnitCode);

                accountOutcome = result.Status ? "Ready" : "Failed";
                _logger.LogInformation("ورود چهره: نتیجه ساخت یا بازیابی حساب. KioskId: {KioskId}, EnrollId: {EnrollId}, Success: {Success}, UserId: {UserId}",
                    kioskId, enrollId, result.Status, result.Status ? (object)result.Model : null);

                if (!result.Status)
                {
                    _logger.LogWarning(
                        "ایجاد حساب هنگام ورود چهره موفق نبود. EnrollId: {EnrollId}, Reason: {Reason}",
                        enrollId, result.Message);
                    TempData["FaceLoginMessage"] = result.Message;
                    return FaceFailure();
                }

                user = person.Id > 0
                    ? AuthManager.LoginWithVerifiedFacePersonnel(person.Id, personCode)
                    : AuthManager.LoginWithFaceZP(personCode);
                if (user == null) accountOutcome = "LoginFailed";
                if (user != null)
                {
                    _logger.LogInformation(
                        "حساب معتبر پرسنلی پس از تأیید ZP برای ورود آماده شد. UserId: {UserId}, EnrollId: {EnrollId}",
                        user.Id, enrollId);
                }
            }
            catch (Exception ex)
            {
                if (lookupOutcome == "NotStarted") lookupOutcome = "ServiceError";
                else accountOutcome = "Failed";
                _logger.LogError(ex,
                    "استعلام و ساخت حساب در اولین ورود با چهره ناموفق بود. EnrollId: {EnrollId}, HttpStatus: {HttpStatus}",
                    enrollId, personnelHttpStatus);
                TempData["FaceLoginMessage"] =
                    "در حال حاضر ایجاد حساب از طریق سرویس پرسنلی امکان‌پذیر نیست.";
                return FaceFailure();
            }
        }

        // حساب‌هایی که از قبل به فرد متصل‌اند نباید هنگام ورود اولیه
        // به صورت ناخواسته زیر نام کاربری جدید به تغییر رمز هدایت شوند.
        if (isPendingInitialLogin && user != null &&
            (user.PersonId.HasValue && user.PersonId.Value != pendingPersonId ||
             !string.Equals(user.Username, pendingPersonnelCode,
                 StringComparison.Ordinal)))
        {
            HttpContext.Session.RemoveUser();
            ClearPendingPersonnelLogin();
            _logger.LogWarning(
                "حساب بازیابی‌شده از سرویس پرسنل با شناسه یا نام کاربری ورود اولیه مطابقت ندارد.");
            TempData["FaceLoginMessage"] =
                "این کد پرسنلی به حساب دیگری متصل است. برای بررسی با مدیر تماس بگیرید.";
            return FaceFailure();
        }

        if (user != null && user.RoleId.GetValueOrDefault() <= 0)
        {
            var roleResult = _reservationUserProvisioning
                .EnsureReservationRoleIfMissing(user.Id);
            if (!roleResult.Status)
            {
                HttpContext.Session.RemoveUser();
                TempData["FaceLoginMessage"] = roleResult.Message;
                return FaceFailure();
            }

            // ورود قبلی DTO را پیش از افزودن نقش به نشست گذاشته بود.
            user = AuthManager.LoginWithVerifiedFacePersonnel(
                user.PersonId.GetValueOrDefault(), personCode)
                ?? AuthManager.LoginWithFaceZP(personCode);
        }

        if (user == null || !user.IsEnabled)
        {
            _logger.LogWarning(
                "ورود بیومتریک: حساب معتبر یافت نشد. KioskId: {KioskId}, EnrollId: {EnrollId}",
                kioskId, enrollId);
            TempData["FaceLoginMessage"] =
                verifiedFace
                    ? "حساب پرسنلی یافت نشد یا غیرفعال است."
                    : "برای ثبت خودکار حساب، تأیید امن سرویس تشخیص چهره لازم است.";
            return FaceFailure();
        }

        _logger.LogInformation(
            "ورود بیومتریک: کاربر پیدا شد. KioskId: {KioskId}، کد پرسنلی: {EnrollId}، UserId: {UserId}",
            kioskId,
            enrollId,
            user.Id);

        var autoPrintAfterLogin = ConstantManager.GetFoodTimingPolicy().FaceAutoPrintAfterLogin;
        try
        {
            var token = await Redis.db.SetLoginToken(user.Id);
            if (string.IsNullOrWhiteSpace(token))
                throw new InvalidOperationException("توکن نشست کاربر از سرویس ورود دریافت نشد.");

            HttpContext.SetCookieUserToken(token);
            ClearFacePrintState();
            HttpContext.Session.SetUser(user);
            HttpContext.Session.SetString("VerifiedFaceLogin", "true");
            HttpContext.Session.SetString("LoginMethod", "Face");
            // Even a new face login by the same user gets its own inactivity timer.
            HttpContext.Session.Remove(Food.Services.IdleSessions.IdleSessionService.ActivityKey);
            if (!autoPrintAfterLogin)
                HttpContext.Session.SetString("FaceMealInitialVisit", "1");
        }
        catch (Exception ex)
        {
            // AuthManager ممکن است نشست را قبل از SetLoginToken ساخته باشد.
            // خطای Redis نباید اجازه دهد نشست نیمه‌کاره به‌عنوان ورود موفق بماند.
            HttpContext.Session.RemoveUser();
            HttpContext.Session.Remove("VerifiedFaceLogin");
            HttpContext.Session.Remove("LoginMethod");

            _logger.LogError(ex,
                "تکمیل نشست ورود چهره ناموفق بود. UserId: {UserId}", user.Id);
            TempData["FaceLoginMessage"] =
                "ورود چهره تأیید شد، اما ایجاد نشست کاربری انجام نشد. دوباره تلاش کنید.";
            return FaceFailure();
        }

        // تکمیل ورود اولیه: چهره و سرویس پرسنل بررسی شده‌اند،
        // حساب اولیه از قبل با PasswordIsChanged=false ساخته شده است.
        if (isPendingInitialLogin)
        {
            ClearPendingPersonnelLogin();
            HttpContext.Session.Remove("VerifiedFaceLogin");

            if (!user.PasswordIsChanged)
            {
                _logger.LogInformation(
                    "ورود اولیه پس از تأیید چهره تکمیل شد؛ ارجاع به تغییر رمز. UserId: {UserId}",
                    user.Id);
                if (browserStatus) return Json(new { status = true, lookup = lookupOutcome, account = accountOutcome, personnelHttpStatus, lookupCodeLength, returnedCodeLength, traceId = HttpContext.TraceIdentifier, redirectUrl = Url.Action("ChangePassword", "Profile", new { area = "Admin" }) });
                return RedirectToAction("ChangePassword", "Profile",
                    new { area = "Admin" });
            }
        }

        _logger.LogInformation(
            "ورود بیومتریک: موفق؛ انتقال به {Destination}. UserId: {UserId}",
            autoPrintAfterLogin ? "چاپ ژتون" : "رزرو غذا",
            user.Id);

        var destination = autoPrintAfterLogin
            ? Url.Action("FaceDirectPrint", "ShowReserve", new { area = "ShowReserveManagment" })
            : Url.Action("Index", "Reserve", new { area = "ReserveManagment" });
        if (browserStatus) return Json(new { status = true, lookup = lookupOutcome, account = accountOutcome, personnelHttpStatus, lookupCodeLength, returnedCodeLength, traceId = HttpContext.TraceIdentifier, redirectUrl = destination });
        return Redirect(destination);
    }
    #endregion

    #region خروج از حساب کاربری - logout
    public async Task<ActionResult> Logout()
    {
        // پیام‌های مربوط به کاربر قبلی نباید در صفحه عمومی تشخیص چهره نمایش داده شوند.
        TempData.Remove("Message");
        TempData.Remove("Error");
        TempData.Remove("Success");

        var user = Session.GetUser();
        if (user != null)
        {
            try
            {
                await Redis.db.RemoveLoginToken(Session.GetInt32("ImpersonationAdminId") ?? user.Id);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "حذف توکن Redis هنگام خروج ناموفق بود. UserId: {UserId}", user.Id);
            }
        }

        // خطای Redis نباید پاک‌سازی نشست محلی و بازگشت به صفحه ورود را متوقف کند.
        ClearFacePrintState();
        Session.RemoveUser();
        Session.Remove("VerifiedFaceLogin");
        Session.Remove("LoginMethod");
        Session.Remove("ImpersonationAdminId");
        Session.Remove("ImpersonationFailedAttempts");
        HttpContext.Response.Cookies.Delete("_session.cookie");

        return RedirectToAction("IndexZP", "Authentication");
    }
    #endregion

    private void ClearFacePrintState()
    {
        HttpContext.Session.Remove("FaceDirectPrintIds");
        HttpContext.Session.Remove("FaceClientPrintPendingIds");
        HttpContext.Session.Remove("FaceClientPrintResultIds");
        HttpContext.Session.Remove("FaceMealInitialVisit");
    }

}
/// <summary>
/// اعلان امضاشده ZP برای اثبات رویداد تشخیص چهره.
/// این مدل نباید مستقیماً از مرورگر ارسال شود.
/// </summary>
public sealed class VerifiedFaceEvent
{
    public int KioskId { get; set; }
    public long EnrollId { get; set; }
    public long TimestampUtc { get; set; }
    public string Nonce { get; set; }
    public string SessionChallenge { get; set; }
    public string Signature { get; set; }
}
