using System.Security.Cryptography;
using System.Text;
using BLL;
using BLL.Interface;
using DTO.User;
using Domain.Constants;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using QRCoder;
using Services.SessionServices;

namespace Food.Services;

public sealed class GuestVoucherService
{
    private readonly ApplicationContext db;
    private readonly IHttpContextAccessor http;
    private readonly IConstantManager constants;

    public GuestVoucherService(ApplicationContext db, IHttpContextAccessor http, IConstantManager constants)
    {
        this.db = db;
        this.http = http;
        this.constants = constants;
    }

    public record Ticket(string OrgTitle, string MealTitle, string FoodTitle, DateTime FromDate,
        DateTime ToDate, int Count, string? Code, DateTime PrintedAt, string? QrImageBase64, string PaperSize);

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private string? MakeQr(string url)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.Q);
        using var qr = new PngByteQRCode(data);
        return Convert.ToBase64String(qr.GetGraphic(5));
    }
    private string ScanUrl(string kind, long id, string key) =>
        $"{http.HttpContext!.Request.Scheme}://{http.HttpContext.Request.Host}{http.HttpContext.Request.PathBase}/GuestVoucher/Scan?kind={kind}&id={id}&key={Uri.EscapeDataString(key)}";

    private UserSessionDTO? User => http.HttpContext?.Session.GetUser();

    private GuestExtraFoodRequest? Authorized(long id)
    {
        var user = User;
        if (user?.IsEnabled != true) return null;
        if (user.RoleId != RoleConstant.Admin)
        {
            var menuIds = db.Menus.AsEnumerable().Where(m => m.IsEnabled && m.IsDeleted != true &&
                string.Equals(m.Area, "FoodPlan", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(m.Controller, "GuestExtraFoodRequest", StringComparison.OrdinalIgnoreCase) &&
                (string.Equals(m.Action, "Index", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(m.Action, "Create", StringComparison.OrdinalIgnoreCase)))
                .Select(m => m.Id).ToList();
            if (db.RoleMenus.Count(r => r.RoleId == user.RoleId && menuIds.Contains(r.MenuId)) != 2)
                return null;
        }
        return db.GuestExtraFoodRequests.AsNoTracking().FirstOrDefault(r => r.Id == id && r.IsDeleted != true &&
            r.Status == GuestExtraFoodRequestStatus.Approved && r.GuestCount > 0 &&
            (user.RoleId == RoleConstant.Admin || user.RoleId == RoleConstant.FoodSupport || r.OrgId == user.OmdOrgId));
    }

    public (bool Ok, string Message, List<string>? Codes) GetCodes(long requestId)
    {
        var request = Authorized(requestId);
        if (request == null) return (false, "درخواست تأییدشدهٔ متعلق به یگان شما یافت نشد.", null);
        var today = FoodTimingRules.GetIranNow().Date;
        var codes = db.GuestVoucherCodes.AsNoTracking().Where(x => x.RequestId == requestId && x.ServiceDate == today)
            .OrderBy(x => x.Id).Select(x => x.Code).ToList();
        return (true, "کدهای مهمان امروز (هر کد فقط یک بار چاپ می‌شود)", codes);
    }

    public (bool Ok, string Message, List<string>? Codes) IssueCodes(long requestId)
    {
        var request = Authorized(requestId);
        if (request == null) return (false, "درخواست تأییدشدهٔ متعلق به یگان شما یافت نشد.", null);
        var today = FoodTimingRules.GetIranNow().Date;
        if (today < request.FromDate.Date || today > request.ToDate.Date)
            return (false, "صدور کد مهمان فقط در بازهٔ تاریخ درخواست امکان‌پذیر است.", null);
        if (request.GuestCount > 10000) return (false, "ظرفیت کد چهاررقمی برای این تعداد مهمان کافی نیست.", null);
        var prefix = db.GuestVoucherOrgPrefixes.AsNoTracking().FirstOrDefault(x => x.OrgId == request.OrgId)?.Prefix;
        if (prefix == null) return (false, "مدیر باید کد دو رقمی این معاونت را در تنظیمات بن مهمان وارد کند.", null);

        return db.Database.CreateExecutionStrategy().Execute(() =>
        {
            using var tx = db.Database.BeginTransaction(System.Data.IsolationLevel.Serializable);
            // صدور همزمان برای یک درخواست، زیر قفل تراکنش به یک عملیات محدود می‌شود.
            db.Database.ExecuteSqlRaw("DECLARE @lockResult int; EXEC @lockResult = sp_getapplock @Resource = {0}, @LockMode = 'Exclusive', @LockOwner = 'Transaction'; IF @lockResult < 0 THROW 51001, 'Guest voucher issue lock unavailable', 1;", "GuestVoucher:Prefix:" + prefix);
            var mode = db.GuestExtraFoodRequests.AsNoTracking().Where(r => r.Id == requestId)
                .Select(r => r.GuestPrintMode).Single();
            if (mode == 2) return (false, "برای این درخواست قبلاً بن جمعی انتخاب شده است.", (List<string>?)null);
            var previous = db.GuestVoucherCodes.AsNoTracking().Where(x => x.RequestId == requestId && x.ServiceDate == today)
                .OrderBy(x => x.Id).Select(x => x.Code).ToList();
            if (previous.Count > 0)
                return (true, "کدهای صادرشده قبلی نمایش داده شدند.", previous);

            var count = request.GuestCount;
            var occupied = db.GuestVoucherCodes.AsNoTracking().Where(x => x.ServiceDate == today && x.Code.StartsWith(prefix))
                .Select(x => x.Code).ToHashSet();
            if (occupied.Count + count > 10000)
                return (false, "ظرفیت کدهای این معاونت پر شده است؛ برای تنظیم پیش‌شمارهٔ دیگر با مدیر تماس بگیرید.", (List<string>?)null);
            var codes = new List<string>(count);
            var issuedAt = DateTime.UtcNow;
            for (var i = 0; i < count; i++)
            {
                string code;
                do { code = prefix + RandomNumberGenerator.GetInt32(10000).ToString("D4"); }
                while (!occupied.Add(code));
                codes.Add(code);
                db.GuestVoucherCodes.Add(new GuestVoucherCode
                {
                    Code = code, RequestId = requestId, ServiceDate = today, IssuedAtUtc = issuedAt,
                    ExpiresAtUtc = issuedAt.AddHours(24), IssuedByUserId = User!.Id
                });
            }
            db.SaveChanges();
            var modeUpdated = db.GuestExtraFoodRequests.Where(r => r.Id == requestId &&
                (r.GuestPrintMode == null || r.GuestPrintMode == 1) &&
                r.Status == GuestExtraFoodRequestStatus.Approved)
                .ExecuteUpdate(s => s.SetProperty(r => r.GuestPrintMode, (int?)1));
            if (modeUpdated != 1)
                return (false, "روش چاپ درخواست همزمان تغییر کرده است؛ فهرست را دوباره بارگذاری کنید.", (List<string>?)null);
            tx.Commit();
            return (true, "برای هر مهمان امروز یک کد یک‌بارمصرف ساخته شد. هر کد فقط امروز معتبر است و روزهای بعدِ درخواست کدهای تازه صادر می‌شوند.", codes);
        });
    }

    public (bool Ok, string Message, Ticket? Ticket) PrintBulk(long requestId, string? paperSize = null)
    {
        paperSize = string.Equals(paperSize, "A4", StringComparison.OrdinalIgnoreCase) ? "A4" : "A5";
        var request = Authorized(requestId);
        if (request == null) return (false, "درخواست تأییدشدهٔ متعلق به یگان شما یافت نشد.", null);
        var today = FoodTimingRules.GetIranNow().Date;
        if (request.FromDate.Date != today || request.ToDate.Date != today)
            return (false, "بن جمعی فقط برای درخواست یک‌روزه و در همان روز قابل چاپ است.", null);
        var qrEnabled = constants.GetFoodTimingPolicy().QrForGuestBulkTickets;
        var deliveryKey = qrEnabled ? Convert.ToHexString(RandomNumberGenerator.GetBytes(32)) : null;
        var ticket = MakeTicket(request, request.GuestCount, null,
            deliveryKey == null ? null : MakeQr(ScanUrl("bulk", requestId, deliveryKey)), paperSize);
        var updated = db.GuestExtraFoodRequests.Where(r => r.Id == requestId &&
            r.Status == GuestExtraFoodRequestStatus.Approved && r.GuestPrintMode == null &&
            r.GuestBulkPrintedAtUtc == null)
            .ExecuteUpdate(s => s.SetProperty(r => r.GuestPrintMode, (int?)2)
                .SetProperty(r => r.GuestBulkPrintedAtUtc, (DateTime?)DateTime.UtcNow)
                .SetProperty(r => r.GuestBulkDeliveryKeyHash, deliveryKey == null ? null : Hash(deliveryKey)));
        if (updated != 1) return (false, "این درخواست قبلاً چاپ شده یا برای آن کد مهمان صادر شده است.", null);
        return (true, "بن جمعی برای چاپ آماده شد.", ticket);
    }

    public (bool Ok, string Message, Ticket? Ticket) Redeem(string code, int kioskId)
    {
        if (code?.Length != 6 || !code.All(char.IsAsciiDigit))
            return (false, "کد باید دقیقاً شش رقم انگلیسی باشد.", null);
        var today = FoodTimingRules.GetIranNow().Date;
        var voucher = db.GuestVoucherCodes.AsNoTracking().FirstOrDefault(x => x.Code == code && x.ServiceDate == today);
        if (voucher == null) return (false, "کد معتبر نیست یا قبلاً استفاده شده است.", null);
        var request = db.GuestExtraFoodRequests.AsNoTracking()
            .FirstOrDefault(r => r.Id == voucher.RequestId && r.IsDeleted != true);
        if (request == null || request.Status != GuestExtraFoodRequestStatus.Approved ||
            request.GuestPrintMode != 1 || voucher.ServiceDate.Date != today ||
            today < request.FromDate.Date || today > request.ToDate.Date ||
            DateTime.UtcNow > voucher.ExpiresAtUtc)
            return (false, "کد منقضی شده یا درخواست مهمان در این تاریخ معتبر نیست.", null);

        string? deliveryKey = null;
        var qrEnabled = constants.GetFoodTimingPolicy().QrForGuestCodeTickets;
        if (qrEnabled)
        {
            deliveryKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var setKey = db.GuestVoucherCodes.Where(x => x.Id == voucher.Id && x.RedeemedAtUtc == null)
                .ExecuteUpdate(s => s.SetProperty(x => x.RedeemedAtUtc, (DateTime?)DateTime.UtcNow)
                    .SetProperty(x => x.KioskId, (int?)kioskId)
                    .SetProperty(x => x.DeliveryKeyHash, Hash(deliveryKey)));
            if (setKey != 1) return (false, "این کد قبلاً استفاده شده است.", null);
        }
        else
        {
            var updated = db.GuestVoucherCodes.Where(x => x.Id == voucher.Id && x.RedeemedAtUtc == null &&
                x.ExpiresAtUtc > DateTime.UtcNow)
                .ExecuteUpdate(s => s.SetProperty(x => x.RedeemedAtUtc, (DateTime?)DateTime.UtcNow)
                    .SetProperty(x => x.KioskId, (int?)kioskId));
            if (updated != 1) return (false, "این کد قبلاً استفاده شده است.", null);
        }
        var ticket = MakeTicket(request, 1, code,
            deliveryKey == null ? null : MakeQr(ScanUrl("code", voucher.Id, deliveryKey)));
        return (true, "ژتون یک‌بارمصرف برای چاپ آماده شد.", ticket);
    }

    public (bool Ok, string Message) ConsumeQr(string kind, long id, string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length != 64 || !key.All(Uri.IsHexDigit))
            return (false, "QR نامعتبر است.");
        var today = FoodTimingRules.GetIranNow().Date;
        var hash = Hash(key);
        int changed;
        var deliveredCount = 1;
        if (kind == "code")
            changed = db.GuestVoucherCodes.Where(x => x.Id == id && x.ServiceDate == today &&
                x.RedeemedAtUtc != null && x.DeliveredAtUtc == null &&
                x.DeliveryKeyHash == hash && x.ExpiresAtUtc > DateTime.UtcNow)
                .ExecuteUpdate(s => s.SetProperty(x => x.DeliveredAtUtc, (DateTime?)DateTime.UtcNow));
        else if (kind == "bulk")
        {
            deliveredCount = db.GuestExtraFoodRequests.AsNoTracking().Where(x => x.Id == id)
                .Select(x => (int?)x.GuestCount).FirstOrDefault() ?? 0;
            changed = db.GuestExtraFoodRequests.Where(x => x.Id == id && x.GuestPrintMode == 2 &&
                x.GuestBulkPrintedAtUtc != null && x.GuestBulkDeliveredAtUtc == null &&
                x.GuestBulkDeliveryKeyHash == hash && x.FromDate == today && x.ToDate == today)
                .ExecuteUpdate(s => s.SetProperty(x => x.GuestBulkDeliveredAtUtc, (DateTime?)DateTime.UtcNow));
        }
        else return (false, "نوع QR شناخته نشد.");
        return changed == 1
            ? (true, kind == "bulk"
                ? $"تحویل جمعی برای {deliveredCount} مهمان با موفقیت ثبت شد."
                : "تحویل غذای مهمان با موفقیت ثبت شد.")
            : (false, "این QR قبلاً مصرف شده یا اعتبار آن پایان یافته است.");
    }

    private Ticket MakeTicket(GuestExtraFoodRequest request, int count, string? code, string? qrImage, string paperSize = "A5")
    {
        var date = FoodTimingRules.GetIranNow();
        var dayCode = ((int)date.DayOfWeek + 1) % 7 + 1;
        var foods = db.FoodPlanDay.AsNoTracking()
            .Where(x => x.FoodPlan.IsActive && x.FoodPlan.OrganId == request.OrgId &&
                x.MealId == request.MealId && x.Day.Code == dayCode && x.IsDeleted != true)
            .Select(x => x.Food.Title).Distinct().Take(2).ToList();
        var foodTitle = foods.Count == 1 ? foods[0] : "طبق برنامه غذایی یگان";
        var mealTitle = db.Meal.AsNoTracking().Where(m => m.Id == request.MealId)
            .Select(m => m.Title).FirstOrDefault() ?? "وعده غذا";
        return new Ticket(request.OrgTitle, mealTitle, foodTitle, date.Date, date.Date, count, code, date, qrImage, paperSize);
    }
}
