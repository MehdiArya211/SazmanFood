using BLL.Interface;
using Domain.Entities;
using Domain.Entities.FoodReservation;
using Domain.Enums;
using DTO.Base;
using DTO.DataTable;
using Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Utilities.Extentions;

namespace BLL
{
    public class ConstantManager : Manager<Constant, ApplicationContext>, IConstantManager
    {
        private readonly ApplicationContext _db;

        public ConstantManager(DbContexts contexts, IHttpContextAccessor httpContextAccessor) : base(contexts, httpContextAccessor)
        {
            _db = (ApplicationContext)contexts[nameof(ApplicationContext)];
        }

        // Old installations may contain more than one row for a setting.
        // Prefer the most recently edited row; never return an arbitrary default row.
        private Constant FindSetting(ConstantType type) => _db.Constants.AsNoTracking()
            .Where(x => x.Type == type && x.IsDeleted != true)
            .OrderByDescending(x => x.LastEditDate ?? x.CreateDate)
            .ThenByDescending(x => x.Id).FirstOrDefault();

        public string GetFoodSettingsRevision()
        {
            var timing = FindSetting(ConstantType.FoodTimingPolicy);
            var quota = FindSetting(ConstantType.FreeFoodReservationEnabled);
            var blacklist = _db.FoodBlacklistSettings.AsNoTracking().SingleOrDefault(x => x.Id == 1);
            var value = System.Text.Json.JsonSerializer.Serialize(new
            {
                TimingId = timing?.Id, TimingValue = timing?.Value,
                QuotaId = quota?.Id, QuotaValue = quota?.Value,
                BlacklistEnabled = blacklist?.IsEnabled, BlacklistThreshold = blacklist?.Threshold
            });
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)));
        }



        /// <summary>
        /// گرفتن لیست برای نمایش در پنل مدیریت
        /// </summary>
        /// <returns></returns>
        public DataTableResponseDTO<Constant> GetDataTableDTO(DataTableSearchDTO searchData)
        {
            return UOW.Constants.GetDataTableDTO(searchData);
        }




        /// <summary>
        /// ویرایش اطلاعات
        /// </summary>
        /// <param name="Id"></param>
        /// <param name="Value"></param>
        /// <returns></returns>
        public BaseResult Update(long Id, string Value)
        {
            var constant = GetById(Id);
            if (constant == null || constant.IsDeleted == true)
                return new BaseResult(false, "تنظیم یافت نشد.");
            if ((int)constant.Type >= (int)ConstantType.FreeFoodReservationEnabled)
                return new BaseResult(false, "این تنظیم فقط از مرکز تنظیمات مربوط به خود قابل ویرایش است.");
            var dataType = constant.Type.GetEnumCustomAttribute();

            #region ولیدیت
            if(dataType.Type == CustomDataType.Number)
            {
                int _val;
                if (!int.TryParse(Value, out _val))
                    return new BaseResult(false, "مقدار عددی وارد شده صحیح نیست!");

                if(dataType.Min != 0 && _val < dataType.Min)
                    return new BaseResult(false, $"مقدار وارد شده نباید کمتر از {dataType.Min} باشد!");
                if (dataType.Max != 0 && _val > dataType.Max)
                    return new BaseResult(false, $"مقدار وارد شده نباید بیشتر از {dataType.Max} باشد!");
            }
            else if(dataType.Type == CustomDataType.String)
            {
                if (dataType.Min != 0 && Value.Length < dataType.Min)
                    return new BaseResult(false, $"تعداد کاراکتر وارد شده نباید کمتر از {dataType.Min} باشد!");
                if (dataType.Max != 0 && Value.Length > dataType.Max)
                    return new BaseResult(false, $"تعداد کاراکتر وارد شده نباید بیشتر از {dataType.Max} باشد!");
            }
            #endregion


            #region تبدیل نوع بولین به متن true یا false برای ذخیره
            if (dataType.Type == CustomDataType.Bool)
            {
                if (Value == "on") Value = "true";
                else Value = "false";
            }
            #endregion


            constant.Value = Value;
            return Update(constant);
        }



        /// <summary>
        /// گرفتن تعداد دفعات مجاز برای لاگین ناموفق
        /// <para>
        /// مقدار پیشفرض 5 است.
        /// </para>
        /// </summary>
        /// <returns></returns>
        public int GetFailedLoginCount()
        {
            return UOW.Constants.GetFailedLoginCount();
        }





        /// <summary>
        /// کاربر هر چند روز کلمه عبور را تغییر دهد
        /// <para>
        /// مقدار پیشفرض 60 است.
        /// </para>
        /// </summary>
        /// <returns></returns>
        public int? GetChangePasswordCycle()
        {
            return UOW.Constants.GetFailedLoginCount();
        }




        /// <summary>
        /// تعداد کاراکترهایی که هنگام تغییر کلمه عبور میتواند با گلمه عبور قبلی مشترک باشد.
        /// <para>
        /// مقدار پیشفرض 4 است.
        /// </para>
        /// </summary>
        /// <returns></returns>
        public int? GetPasswordAllowedSameCharacters()
        {
            return UOW.Constants.GetPasswordAllowedSameCharacters();
        }





        /// <summary>
        /// خواندن مقدار عددی از مقادیر ثابت
        /// </summary>
        /// <param name="Type">نوع مقادیر ثابت مورد نظر</param>
        /// <returns></returns>
        public bool IsFreeFoodReservationEnabled()
        {
            var setting = FindSetting(ConstantType.FreeFoodReservationEnabled);

            return setting != null &&
                string.Equals(setting.Value?.Trim(), "true",
                    StringComparison.OrdinalIgnoreCase);
        }

        public BaseResult SetFreeFoodReservationEnabled(bool enabled)
        {
            try
            {
                var setting = FindSetting(ConstantType.FreeFoodReservationEnabled);

                if (setting == null)
                {
                    return base.Create(new Constant
                    {
                        Title = "رزرو آزاد غذا بدون کنترل سهمیه فردی",
                        Type = ConstantType.FreeFoodReservationEnabled,
                        Value = enabled ? "true" : "false"
                    });
                }

                setting.Value = enabled ? "true" : "false";
                return base.Update(setting);
            }
            catch (Exception)
            {
                return new BaseResult(false,
                    "ذخیره تنظیمات رزرو غذا با خطا همراه شد.");
            }
        }

        public FoodTimingPolicyDTO GetFoodTimingPolicy()
        {
            var setting = FindSetting(ConstantType.FoodTimingPolicy);

            // حفظ رفتار فعلی برنامه هنگام نبود تنظیمات.
            if (string.IsNullOrWhiteSpace(setting?.Value))
                return new FoodTimingPolicyDTO();

            var sections = setting.Value.Split('|');
            if ((sections.Length != 3 && sections.Length != 5 && sections.Length != 6 && sections.Length != 7 && sections.Length != 8 && sections.Length != 9 && sections.Length != 10 && sections.Length != 11 && sections.Length != 12 && sections.Length != 13) ||
                !sections[0].StartsWith("p", StringComparison.Ordinal) ||
                !sections[1].StartsWith("r", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "تنظیمات زمان‌بندی غذا در پایگاه داده معتبر نیست.");
            }

            var printParts = sections[0].Substring(1).Split(',');
            if (printParts.Length != 2 ||
                (printParts[0] != "0" && printParts[0] != "1") ||
                (sections[1] != "r0" && sections[1] != "r1") ||
                !FoodTimingRules.TryReadTime(printParts[1], out _))
            {
                throw new InvalidOperationException(
                    "تنظیمات ساعت چاپ ژتون معتبر نیست.");
            }

            var days = new List<FoodReservationDeadlineDayDTO>();
            foreach (var token in sections[2].Split(';'))
            {
                var fields = token.Split(',');
                if (fields.Length != 3 ||
                    !int.TryParse(fields[0], out var dayOfWeek) ||
                    !int.TryParse(fields[1], out var daysBefore) ||
                    dayOfWeek < 0 || dayOfWeek > 6 ||
                    daysBefore < 0 || daysBefore > 7 ||
                    !FoodTimingRules.TryReadTime(fields[2], out _))
                {
                    throw new InvalidOperationException(
                        "مقادیر مهلت رزرو هفتگی معتبر نیست.");
                }

                days.Add(new FoodReservationDeadlineDayDTO
                {
                    DayOfWeek = dayOfWeek,
                    DaysBefore = daysBefore,
                    CutoffTime = fields[2]
                });
            }

            if (days.Count != 7 || days.Select(x => x.DayOfWeek).Distinct().Count() != 7)
                throw new InvalidOperationException(
                    "تنظیمات مهلت رزرو باید شامل دقیقاً هفت روز متفاوت باشد.");

            var flags = "1111111111";
            if (sections.Length >= 5)
            {
                if ((sections[3] != "b0" && sections[3] != "b1") ||
                    sections[4].Length != 11 || sections[4][0] != 'm' ||
                    sections[4].Substring(1).Any(x => x != '0' && x != '1'))
                    throw new InvalidOperationException("تنظیمات نمایش و رزرو وعده‌ها معتبر نیست.");
                flags = sections[4].Substring(1);
            }

            var maxPrintCount = 3;
            var logoutFaceUserAfterPrint = false;
            var faceLogoutDelaySeconds = 0;
            var reservationMessageSeconds = 1;
            if (sections.Length >= 6 &&
                (!sections[5].StartsWith("c", StringComparison.Ordinal) ||
                 !int.TryParse(sections[5].Substring(1), out maxPrintCount) ||
                 maxPrintCount < 1 || maxPrintCount > 20))
                throw new InvalidOperationException("حداکثر تعداد چاپ ژتون معتبر نیست.");
            if (sections.Length == 7)
            {
                var faceOptions = sections[6];
                if (!faceOptions.StartsWith("f", StringComparison.Ordinal) ||
                    faceOptions.Length != 2 || (faceOptions[1] != '0' && faceOptions[1] != '1'))
                    throw new InvalidOperationException("تنظیمات رفتار ورود چهره معتبر نیست.");
                logoutFaceUserAfterPrint = faceOptions[1] == '1';
            }
            else if (sections.Length >= 8)
            {
                var faceOptions = sections[6];
                if (!faceOptions.StartsWith("f", StringComparison.Ordinal) ||
                    faceOptions.Length != 2 || (faceOptions[1] != '0' && faceOptions[1] != '1'))
                    throw new InvalidOperationException("تنظیمات رفتار ورود چهره معتبر نیست.");
                logoutFaceUserAfterPrint = faceOptions[1] == '1';

                var delayOption = sections[7];
                if (!delayOption.StartsWith("d", StringComparison.Ordinal) ||
                    !int.TryParse(delayOption.Substring(1), out faceLogoutDelaySeconds) ||
                    faceLogoutDelaySeconds < 0 || faceLogoutDelaySeconds > 300)
                    throw new InvalidOperationException("تأخیر خروج پس از چاپ باید بین صفر تا ۳۰۰ ثانیه باشد.");
            }
            if (sections.Length >= 9 &&
                (!sections[8].StartsWith("n", StringComparison.Ordinal) ||
                 !int.TryParse(sections[8].Substring(1), out reservationMessageSeconds) ||
                 reservationMessageSeconds < 1 || reservationMessageSeconds > 30))
                throw new InvalidOperationException("مدت نمایش پیام رزرو باید بین ۱ تا ۳۰ ثانیه باشد.");
            var qrOptions = "q111";
            if (sections.Length >= 10)
            {
                qrOptions = sections[9];
                if (qrOptions.Length != 4 || qrOptions[0] != 'q' ||
                    qrOptions.Substring(1).Any(x => x != '0' && x != '1'))
                    throw new InvalidOperationException("تنظیمات QR ژتون معتبر نیست.");
            }

            var faceTimes = new[] { "05:00", "08:00", "12:00", "16:00", "17:00", "21:00" };
            var faceEnabled = false;
            if (sections.Length >= 11)
            {
                var faceParts = sections[10].Split(',');
                if (faceParts.Length != 7 || (faceParts[0] != "a0" && faceParts[0] != "a1") ||
                    faceParts.Skip(1).Any(x => !FoodTimingRules.TryReadTime(x, out _)))
                    throw new InvalidOperationException("بازه‌های ورود چهره معتبر نیست.");
                faceEnabled = faceParts[0] == "a1";
                faceTimes = faceParts.Skip(1).ToArray();
            }

            var showPrintPreviewModal = true;
            if (sections.Length >= 12)
            {
                if (sections[11] != "o0" && sections[11] != "o1")
                    throw new InvalidOperationException("تنظیم نمایش مودال پیش نمایش چاپ معتبر نیست.");
                showPrintPreviewModal = sections[11] == "o1";
            }

            var faceAutoPrintAfterLogin = true;
            if (sections.Length >= 13)
            {
                if (sections[12] != "u0" && sections[12] != "u1")
                    throw new InvalidOperationException("تنظیم چاپ خودکار پس از ورود با چهره معتبر نیست.");
                faceAutoPrintAfterLogin = sections[12] == "u1";
            }

            return new FoodTimingPolicyDTO
            {
                FaceCurrentMealEnabled = faceEnabled,
                BreakfastStartTime = faceTimes[0], BreakfastEndTime = faceTimes[1],
                LunchStartTime = faceTimes[2], LunchEndTime = faceTimes[3],
                DinnerStartTime = faceTimes[4], DinnerEndTime = faceTimes[5],
                PrintTimeEnabled = printParts[0] == "1",
                PrintStartTime = printParts[1],
                MaxPrintCount = maxPrintCount,
                QrForPersonalTickets = qrOptions[1] == '1',
                QrForGuestCodeTickets = qrOptions[2] == '1',
                QrForGuestBulkTickets = qrOptions[3] == '1',
                LogoutFaceUserAfterPrint = logoutFaceUserAfterPrint,
                FaceLogoutDelaySeconds = faceLogoutDelaySeconds,
                ShowPrintPreviewModal = showPrintPreviewModal,
                FaceAutoPrintAfterLogin = faceAutoPrintAfterLogin,
                ReservationMessageSeconds = reservationMessageSeconds,
                ReservationDeadlineEnabled = sections[1] == "r1",
                BlockPastDays = sections.Length >= 5 && sections[3] == "b1",
                BreakfastReservable = flags[0] == '1',
                BreakfastVisible = flags[1] == '1',
                LunchReservable = flags[2] == '1',
                LunchVisible = flags[3] == '1',
                DinnerReservable = flags[4] == '1',
                DinnerVisible = flags[5] == '1',
                DessertReservable = flags[6] == '1',
                DessertVisible = flags[7] == '1',
                SideDishReservable = flags[8] == '1',
                SideDishVisible = flags[9] == '1',
                Days = days
            };
        }

        public BaseResult SaveFoodTimingPolicy(FoodTimingPolicyDTO policy, string expectedRevision = null, bool? freeReservationEnabled = null, bool? blacklistEnabled = null, int? blacklistThreshold = null)
        {
            if (blacklistEnabled.HasValue && (!blacklistThreshold.HasValue || blacklistThreshold.Value < 1 || blacklistThreshold.Value > 100))
                return new BaseResult(false, "آستانه فهرست سیاه باید بین ۱ تا ۱۰۰ باشد.");
            if (policy == null || !FoodTimingRules.TryReadTime(policy.PrintStartTime, out _))
                return new BaseResult(false, "ساعت شروع چاپ ژتون باید در قالب HH:mm باشد.");

            var faceTimes = new[] { policy.BreakfastStartTime, policy.BreakfastEndTime,
                policy.LunchStartTime, policy.LunchEndTime, policy.DinnerStartTime, policy.DinnerEndTime };
            if (faceTimes.Any(x => !FoodTimingRules.TryReadTime(x, out _)) ||
                !(string.CompareOrdinal(faceTimes[0], faceTimes[1]) < 0 &&
                  string.CompareOrdinal(faceTimes[1], faceTimes[2]) <= 0 &&
                  string.CompareOrdinal(faceTimes[2], faceTimes[3]) < 0 &&
                  string.CompareOrdinal(faceTimes[3], faceTimes[4]) <= 0 &&
                  string.CompareOrdinal(faceTimes[4], faceTimes[5]) < 0))
                return new BaseResult(false, "ساعت وعده‌ها باید در قالب HH:mm، مرتب و بدون هم‌پوشانی باشد.");

            if (policy.MaxPrintCount < 1 || policy.MaxPrintCount > 20)
                return new BaseResult(false, "تعداد مجاز چاپ هر ژتون باید بین ۱ تا ۲۰ باشد.");

            if (policy.FaceLogoutDelaySeconds < 0 || policy.FaceLogoutDelaySeconds > 300)
                return new BaseResult(false, "تأخیر خروج پس از چاپ باید بین ۰ تا ۳۰۰ ثانیه باشد.");

            if (policy.ReservationMessageSeconds < 1 || policy.ReservationMessageSeconds > 30)
                return new BaseResult(false, "مدت نمایش پیام رزرو باید بین ۱ تا ۳۰ ثانیه باشد.");

            if (policy.Days == null || policy.Days.Count != 7 ||
                policy.Days.Select(x => x.DayOfWeek).Distinct().Count() != 7)
                return new BaseResult(false, "برای هر هفت روز هفته، مهلت رزرو مشخص کنید.");

            foreach (var day in policy.Days)
            {
                if (day.DayOfWeek < 0 || day.DayOfWeek > 6 ||
                    day.DaysBefore < 0 || day.DaysBefore > 7 ||
                    !FoodTimingRules.TryReadTime(day.CutoffTime, out _))
                {
                    return new BaseResult(false,
                        "روز، تعداد روز قبل (۰ تا ۷) یا ساعت پایان رزرو معتبر نیست.");
                }
            }

            // یک رکورد و یک Commit، برای جلوگیری از ثبت ناقص چند تنظیم مستقل.
            var serialized =
                "p" + (policy.PrintTimeEnabled ? "1" : "0") + "," + policy.PrintStartTime +
                "|r" + (policy.ReservationDeadlineEnabled ? "1" : "0") +
                "|" + string.Join(";", policy.Days
                    .OrderBy(x => x.DayOfWeek)
                    .Select(x => $"{x.DayOfWeek},{x.DaysBefore},{x.CutoffTime}")) +
                "|b" + (policy.BlockPastDays ? "1" : "0") +
                "|m" + string.Concat(new[] {
                    policy.BreakfastReservable, policy.BreakfastVisible,
                    policy.LunchReservable, policy.LunchVisible,
                    policy.DinnerReservable, policy.DinnerVisible,
                    policy.DessertReservable, policy.DessertVisible,
                    policy.SideDishReservable, policy.SideDishVisible
                }.Select(x => x ? "1" : "0")) +
                "|c" + policy.MaxPrintCount +
                "|f" + (policy.LogoutFaceUserAfterPrint ? "1" : "0") +
                "|d" + policy.FaceLogoutDelaySeconds +
                "|n" + policy.ReservationMessageSeconds;
            serialized += "|q" +
                (policy.QrForPersonalTickets ? "1" : "0") +
                (policy.QrForGuestCodeTickets ? "1" : "0") +
                (policy.QrForGuestBulkTickets ? "1" : "0");

            serialized += "|a" + (policy.FaceCurrentMealEnabled ? "1" : "0") + "," +
                string.Join(",", faceTimes);
            serialized += "|o" + (policy.ShowPrintPreviewModal ? "1" : "0");
            serialized += "|u" + (policy.FaceAutoPrintAfterLogin ? "1" : "0");

            if (serialized.Length > 300)
                return new BaseResult(false, "مقادیر تنظیمات زمان‌بندی بیش از حد مجاز است.");

            try
            {
                return _db.Database.CreateExecutionStrategy().Execute(() =>
                {
                    using var transaction = _db.Database.BeginTransaction(System.Data.IsolationLevel.Serializable);
                    if (expectedRevision != null && !string.Equals(expectedRevision, GetFoodSettingsRevision(), StringComparison.Ordinal))
                        return new BaseResult(false, "تنظیمات در صفحه دیگری تغییر کرده است. صفحه را تازه‌سازی کنید و دوباره تغییر دهید.");

                    void SetValue(ConstantType type, string title, string value)
                    {
                        var current = FindSetting(type);
                        if (current == null)
                            _db.Constants.Add(new Constant { Type = type, Title = title, Value = value });
                        else
                        {
                            var row = _db.Constants.Find(current.Id);
                            row.Value = value;
                            row.LastEditDate = DateTime.Now;
                        }
                    }

                    SetValue(ConstantType.FoodTimingPolicy, "زمان‌بندی رزرو و چاپ ژتون غذا", serialized);
                    if (freeReservationEnabled.HasValue)
                        SetValue(ConstantType.FreeFoodReservationEnabled, "رزرو آزاد غذا بدون نیاز به سهمیه فردی",
                            freeReservationEnabled.Value ? "true" : "false");
                    if (blacklistEnabled.HasValue)
                    {
                        var blacklist = _db.FoodBlacklistSettings.Find(1);
                        if (blacklist == null)
                            _db.FoodBlacklistSettings.Add(new FoodBlacklistSetting { Id = 1, IsEnabled = blacklistEnabled.Value, Threshold = blacklistThreshold.Value });
                        else
                        {
                            blacklist.IsEnabled = blacklistEnabled.Value;
                            blacklist.Threshold = blacklistThreshold.Value;
                        }
                    }
                    _db.SaveChanges();
                    var savedRevision = GetFoodSettingsRevision();
                    transaction.Commit();
                    return new BaseResult(true, "تنظیمات رزرو و چاپ ذخیره شد.", savedRevision);
                });
            }
            catch (Exception)
            {
                return new BaseResult(false, "ذخیره تنظیمات انجام نشد. صفحه را تازه‌سازی و دوباره تلاش کنید.");
            }
        }

        public int? GetNumberValue(ConstantType Type)
        {
            return UOW.Constants.GetNumberValue(Type);
        }

        public LoginPageMessageDTO GetLoginPageMessage(bool faceLogin)
        {
            var type = faceLogin ? ConstantType.FaceLoginMessage : ConstantType.PasswordLoginMessage;
            var setting = FindSetting(type);
            if (string.IsNullOrWhiteSpace(setting?.Value)) return new LoginPageMessageDTO();
            var parts = setting.Value.Split('|', 4);
            if (parts.Length != 4 || parts[0] != "v1" ||
                !int.TryParse(parts[1], out var size) || size < 12 || size > 28 ||
                !System.Text.RegularExpressions.Regex.IsMatch(parts[2], "^#[0-9a-fA-F]{6}$"))
                return new LoginPageMessageDTO();
            var body = parts[3];
            if (body.Length < 2 || (body[0] != '0' && body[0] != '1'))
                return new LoginPageMessageDTO();
            return new LoginPageMessageDTO
            {
                Text = body.Substring(1), FontSize = size,
                Color = parts[2], Bold = body[0] == '1'
            };
        }

        public BaseResult SaveLoginPageMessage(bool faceLogin, LoginPageMessageDTO message)
        {
            if (message == null || message.FontSize < 12 || message.FontSize > 28 ||
                !System.Text.RegularExpressions.Regex.IsMatch(message.Color ?? "", "^#[0-9a-fA-F]{6}$") ||
                (message.Text?.Length ?? 0) > 270 ||
                (message.Text?.Contains('|') ?? false))
                return new BaseResult(false, "متن، رنگ یا اندازه پیام معتبر نیست (حداکثر ۲۷۰ نویسه). ");

            var type = faceLogin ? ConstantType.FaceLoginMessage : ConstantType.PasswordLoginMessage;
            var value = $"v1|{message.FontSize}|{message.Color}|{(message.Bold ? "1" : "0")}{message.Text?.Trim()}";
            if (value.Length > 300) return new BaseResult(false, "متن پیام بیش از حد مجاز است.");
            var setting = FindSetting(type);
            if (setting == null)
                return base.Create(new Constant { Title = faceLogin ? "پیام ورود با چهره" : "پیام ورود با رمز", Type = type, Value = value });
            setting.Value = value;
            return base.Update(setting);
        }

        public const string DefaultFaceAlreadyReceivedTicketMessage =
            "ژتون این وعده را قبلاً دریافت کرده‌اید.";

        public const string DefaultFaceNoCurrentMealReservationMessage =
            "برای وعدهٔ جاری غذا رزرو نکرده‌اید.";

        public string GetFaceAlreadyReceivedTicketMessage()
        {
            var setting = FindSetting(ConstantType.FaceAlreadyReceivedTicketMessage);
            var text = setting?.Value?.Trim();
            return string.IsNullOrWhiteSpace(text)
                ? DefaultFaceAlreadyReceivedTicketMessage
                : text;
        }

        public BaseResult SaveFaceAlreadyReceivedTicketMessage(string message)
        {
            var text = message?.Trim() ?? "";
            if (text.Length < 2 || text.Length > 270)
                return new BaseResult(false, "متن پیام باید بین ۲ تا ۲۷۰ نویسه باشد.");
            if (text.Any(ch => char.IsControl(ch) && ch != '\n' && ch != '\r'))
                return new BaseResult(false, "متن پیام نویسه‌های غیرمجاز دارد.");

            var setting = FindSetting(ConstantType.FaceAlreadyReceivedTicketMessage);
            if (setting == null)
            {
                return base.Create(new Constant
                {
                    Title = "پیام ژتون دریافت‌شده در ورود با چهره",
                    Type = ConstantType.FaceAlreadyReceivedTicketMessage,
                    Value = text
                });
            }

            setting.Value = text;
            return base.Update(setting);
        }

        public string GetFaceNoCurrentMealReservationMessage()
        {
            var setting = FindSetting(ConstantType.FaceNoCurrentMealReservationMessage);
            var text = setting?.Value?.Trim();
            return string.IsNullOrWhiteSpace(text)
                ? DefaultFaceNoCurrentMealReservationMessage
                : text;
        }

        public BaseResult SaveFaceNoCurrentMealReservationMessage(string message)
        {
            var text = message?.Trim() ?? "";
            if (text.Length < 2 || text.Length > 270)
                return new BaseResult(false, "متن پیام باید بین ۲ تا ۲۷۰ نویسه باشد.");
            if (text.Any(ch => char.IsControl(ch) && ch != '\n' && ch != '\r'))
                return new BaseResult(false, "متن پیام نویسه‌های غیرمجاز دارد.");

            var setting = FindSetting(ConstantType.FaceNoCurrentMealReservationMessage);
            if (setting == null)
            {
                return base.Create(new Constant
                {
                    Title = "پیام نبود رزرو وعده جاری در ورود با چهره",
                    Type = ConstantType.FaceNoCurrentMealReservationMessage,
                    Value = text
                });
            }

            setting.Value = text;
            return base.Update(setting);
        }

        public DataExtractionApiSettingsDTO GetDataExtractionApiSettings()
        {
            return new DataExtractionApiSettingsDTO
            {
                BaseUrl = ReadConstantValue(ConstantType.DataExtractionApiBaseUrl),
                Username = ReadConstantValue(ConstantType.DataExtractionApiUsername),
                Password = ReadConstantValue(ConstantType.DataExtractionApiPassword)
            };
        }

        public BaseResult SaveDataExtractionApiSettings(DataExtractionApiSettingsDTO settings)
        {
            if (settings == null)
                return new BaseResult(false, "تنظیمات اتصال معتبر نیست.");

            var baseUrl = (settings.BaseUrl ?? "").Trim().TrimEnd('/');
            var username = (settings.Username ?? "").Trim();
            var password = settings.Password ?? "";

            if (baseUrl.Length == 0)
                return new BaseResult(false, "آدرس پایه نرم‌افزار تخلیه الزامی است.");
            if (baseUrl.Length > 300)
                return new BaseResult(false, "آدرس پایه نباید بیش از ۳۰۰ نویسه باشد.");
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                return new BaseResult(false, "آدرس پایه باید با http یا https شروع شود.");
            if (username.Length is < 1 or > 100)
                return new BaseResult(false, "نام کاربری باید بین ۱ تا ۱۰۰ نویسه باشد.");
            if (password.Length is < 1 or > 100)
                return new BaseResult(false, "رمز عبور باید بین ۱ تا ۱۰۰ نویسه باشد.");

            var baseResult = UpsertConstant(
                ConstantType.DataExtractionApiBaseUrl,
                "آدرس پایه API نرم‌افزار تخلیه",
                baseUrl);
            if (!baseResult.Status) return baseResult;

            var userResult = UpsertConstant(
                ConstantType.DataExtractionApiUsername,
                "نام کاربری API نرم‌افزار تخلیه",
                username);
            if (!userResult.Status) return userResult;

            return UpsertConstant(
                ConstantType.DataExtractionApiPassword,
                "رمز عبور API نرم‌افزار تخلیه",
                password);
        }

        private string ReadConstantValue(ConstantType type)
        {
            var setting = FindSetting(type);
            return setting?.Value?.Trim() ?? "";
        }

        private BaseResult UpsertConstant(ConstantType type, string title, string value)
        {
            var setting = FindSetting(type);
            if (setting == null)
            {
                return base.Create(new Constant
                {
                    Title = title,
                    Type = type,
                    Value = value
                });
            }

            setting.Value = value;
            return base.Update(setting);
        }

    }
}
