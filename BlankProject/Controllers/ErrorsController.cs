using System.Text.Json;
using Domain.Entities.LogSystem;
using Domain.Enums;
using DTO.Base;
using DTO.ExceptionHandling;
using FajrLog.Enum;
using Infrastructure.Data;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Services.RedisService;
using Services.SessionServices;

namespace Food.Controllers
{
    /// <summary>ثبت و نمایش امن خطاهای کنترل‌نشدهٔ برنامه</summary>
    public class ErrorsController : Controller
    {
        private const string DiagnosticCode = "APP_DIAGNOSTIC";
        private readonly string mainSiteUrl;
        private readonly IRedisManager redis;
        private readonly ApplicationContext db;
        private readonly ILogger<ErrorsController> logger;

        public ErrorsController(
            IRedisManager redisManager,
            IConfiguration configuration,
            ApplicationContext applicationContext,
            ILogger<ErrorsController> appLogger)
        {
            mainSiteUrl = configuration.GetSection("MainSiteUrl").Value?.Trim() ?? "";
            redis = redisManager;
            db = applicationContext;
            logger = appLogger;
        }

        [Route("error")]
        public async Task<IActionResult> Handle()
        {
            var exception = HttpContext.Features.Get<IExceptionHandlerFeature>()?.Error;
            if (exception == null)
                exception = new InvalidOperationException("The error endpoint was reached without an exception details feature.");

            var code = exception is HttpStatusException httpException
                ? (int)httpException.Status
                : StatusCodes.Status500InternalServerError;
            var title = exception is HttpStatusException typedException
                ? typedException.Title
                : "خطای سامانه";

            var diagnosticId = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
            var pathFeature = HttpContext.Features.Get<IExceptionHandlerPathFeature>();
            var path = pathFeature?.Path ?? HttpContext.Request.Path.Value ?? "/";
            var endpoint = pathFeature?.Endpoint?.DisplayName ?? HttpContext.GetEndpoint()?.DisplayName;
            var user = HttpContext.Session.GetUser();
            var properties = new
            {
                DiagnosticId = diagnosticId,
                Path = path,
                Endpoint = endpoint,
                Method = HttpContext.Request.Method,
                TraceId = HttpContext.TraceIdentifier,
                UserId = user?.Id,
                Username = user?.Username,
                RemoteIp = HttpContext.Connection.RemoteIpAddress?.ToString()
            };

            try
            {
                db.SeriLog.Add(new SeriLog
                {
                    Message = $"خطای کنترل‌نشده در {path} (شناسه پیگیری: {diagnosticId})",
                    MessageTemplate = "{DiagnosticId} {Method} {Path} {Endpoint}",
                    Level = "Error",
                    TimeStamp = DateTime.UtcNow,
                    Exception = exception.ToString(),
                    Properties = JsonSerializer.Serialize(properties),
                    LogEvent = DiagnosticCode
                });
                await db.SaveChangesAsync(CancellationToken.None);
            }
            catch (Exception loggingException)
            {
                logger.LogError(loggingException,
                    "ذخیره خطای برنامه ناموفق بود. DiagnosticId={DiagnosticId}", diagnosticId);
            }

            try
            {
                var fajrType = code == 406 ? FajrActionType.XSSAttack : FajrActionType.SystemError;
                await redis.db.SetLog(redis.ContextAccessor, ActionType.ServerError, MenuType.ErrorPage, false,
                    $"خطای کنترل‌نشده | کد: {code} | مسیر: {path} | شناسه پیگیری: {diagnosticId}",
                    null, fajrType);
            }
            catch (Exception loggingException)
            {
                logger.LogWarning(loggingException,
                    "ثبت خطای برنامه در Redis ناموفق بود. DiagnosticId={DiagnosticId}", diagnosticId);
            }

            Response.StatusCode = code;
            ViewBag.MainSiteUrl = string.IsNullOrWhiteSpace(mainSiteUrl)
                ? Url.Content("~/")
                : mainSiteUrl;
            var explanation = ExplainInPersian(exception);
            var errorMessage = $"{explanation}\nپیام اصلی سیستم: {exception.Message}\nشناسه پیگیری: {diagnosticId}.";
            var errorPage = new ErrorPageDTO(code.ToString(), title, errorMessage)
            {
                DiagnosticId = diagnosticId,
                PersianExplanation = explanation,
                SystemMessage = exception.Message,
                TechnicalDetails = exception.ToString(),
                RequestPath = path,
                ShowTechnicalDetails = true
            };

            var wantsJson = HttpContext.Request.Headers["X-Requested-With"] == "XMLHttpRequest" ||
                            HttpContext.Request.Headers["Accept"].Any(value =>
                                value?.Contains("application/json", StringComparison.OrdinalIgnoreCase) == true);
            if (wantsJson)
                return Json(new BaseResult(false, errorMessage, new
                {
                    DiagnosticId = diagnosticId,
                    PersianExplanation = explanation,
                    SystemMessage = exception.Message,
                    TechnicalDetails = exception.ToString(),
                    RequestPath = path
                }));

            return View("ErrorPage", errorPage);
        }

        private static string ExplainInPersian(Exception exception)
        {
            var errors = GetExceptionChain(exception).ToArray();
            if (errors.Any(error => error is TimeoutException))
                return "درخواست بیش از زمان مجاز طول کشیده است؛ معمولاً سرویس یا پایگاه داده پاسخ‌گو نبوده یا ارتباط کند شده است.";

            if (errors.Any(error => error is SqlException))
            {
                var sqlError = errors.First(error => error is SqlException);
                var message = sqlError.Message;
                if (message.Contains("network-related", StringComparison.OrdinalIgnoreCase) ||
                    message.Contains("server was not found", StringComparison.OrdinalIgnoreCase) ||
                    message.Contains("Login failed", StringComparison.OrdinalIgnoreCase) ||
                    message.Contains("timeout", StringComparison.OrdinalIgnoreCase))
                    return "برنامه نتوانسته به پایگاه دادهٔ SQL Server وصل شود یا ورود به آن موفق نبوده است. نشانی سرور، نام پایگاه داده، دسترسی کاربر و وضعیت سرویس SQL Server باید بررسی شود.";

                return "پایگاه داده هنگام اجرای درخواست خطا داده است؛ ممکن است دادهٔ نامعتبر، محدودیت جدول یا ناسازگاری ساختار پایگاه داده علت باشد. پیام SQL در بخش فنی آمده است.";
            }

            if (errors.Any(error => error is DbUpdateException))
                return "ذخیرهٔ اطلاعات در پایگاه داده انجام نشد؛ مقدارهای ارسالی و محدودیت‌های جدول (مثل فیلد اجباری یا کلید تکراری) باید بررسی شوند.";
            if (errors.Any(error => error is NullReferenceException))
                return "برنامه به مقداری دسترسی پیدا کرده که وجود ندارد (مقدار null است). ورودی درخواست یا اطلاعات مرتبط در پایگاه داده باید بررسی شود.";

            var requestError = errors.FirstOrDefault(error => error is HttpRequestException);
            if (requestError != null)
            {
                if (requestError.Message.Contains("requested name is valid", StringComparison.OrdinalIgnoreCase) ||
                    requestError.Message.Contains("name resolution", StringComparison.OrdinalIgnoreCase) ||
                    requestError.Message.Contains("No such host is known", StringComparison.OrdinalIgnoreCase))
                    return "نام سرور سرویس هویت در DNS به نشانی IP تبدیل نشده است. آدرس سرویس ممکن است اشتباه یا از دسترس خارج باشد، یا DNS/شبکهٔ این رایانه به آن دسترسی نداشته باشد. این خطا از اعتبار نام کاربری یا رمز عبور نیست.";

                return "ارتباط با یک سرویس یا سامانهٔ دیگر برقرار نشده است؛ آدرس سرویس، شبکه و پاسخ سرویس مقصد را بررسی کنید.";
            }

            if (errors.Any(error => error is UnauthorizedAccessException))
                return "برنامه برای دسترسی به فایل، پوشه یا منبع موردنیاز مجوز کافی ندارد.";
            if (errors.Any(error => error is FormatException || error is ArgumentException))
                return "یکی از مقدارهای ورودی یا تنظیمات با قالب مورد انتظار برنامه سازگار نیست.";
            if (errors.Any(error => error is InvalidOperationException))
                return "در وضعیت فعلی برنامه امکان انجام این عملیات وجود ندارد؛ وضعیت داده‌ها و ترتیب اجرای عملیات باید بررسی شود.";

            return $"هنگام پردازش درخواست خطای پیش‌بینی‌نشده از نوع {exception.GetType().Name} رخ داده است. پیام اصلی سیستم و جزئیات فنی زیر علت دقیق‌تری را نشان می‌دهند.";
        }

        private static IEnumerable<Exception> GetExceptionChain(Exception exception)
        {
            for (var current = exception; current != null; current = current.InnerException)
                yield return current;
        }
    }
}
