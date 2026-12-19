using System;
using System.Collections.Generic;
using System.Linq;

namespace DTO.Base
{
    /// <summary>
    /// تنظیمات ساعت چاپ ژتون و مهلت رزرو هفتگی.
    /// </summary>
    public sealed class FoodTimingPolicyDTO
    {
        public bool FaceCurrentMealEnabled { get; set; } = false;
        public string BreakfastStartTime { get; set; } = "05:00";
        public string BreakfastEndTime { get; set; } = "08:00";
        public string LunchStartTime { get; set; } = "12:00";
        public string LunchEndTime { get; set; } = "16:00";
        public string DinnerStartTime { get; set; } = "17:00";
        public string DinnerEndTime { get; set; } = "21:00";

        public int CurrentMealCode(TimeSpan now)
        {
            bool Inside(string start, string end) =>
                TimeSpan.TryParse(start, out var from) && TimeSpan.TryParse(end, out var to) &&
                now >= from && now < to;
            if (Inside(BreakfastStartTime, BreakfastEndTime)) return 1;
            if (Inside(LunchStartTime, LunchEndTime)) return 2;
            if (Inside(DinnerStartTime, DinnerEndTime)) return 3;
            return 0;
        }

        public bool PrintTimeEnabled { get; set; } = false;

        public string PrintStartTime { get; set; } = "12:00";

        public bool ReservationDeadlineEnabled { get; set; } = false;

        public bool BlockPastDays { get; set; } = false;
        public int MaxPrintCount { get; set; } = 3;
        public bool QrForPersonalTickets { get; set; } = true;
        public bool QrForGuestCodeTickets { get; set; } = true;
        public bool QrForGuestBulkTickets { get; set; } = true;

        /// <summary>پس از چاپ مرورگری ژتون در نشست چهره، نشست کاربر بسته شود.</summary>
        public bool LogoutFaceUserAfterPrint { get; set; } = false;

        /// <summary>تأخیر خروج از نشست چهره پس از پایان پنجره چاپ، بر حسب ثانیه.</summary>
        public int FaceLogoutDelaySeconds { get; set; } = 0;

        /// <summary>نمایش مودال پیش نمایش چاپ پس از ورود موفق با چهره.</summary>
        public bool ShowPrintPreviewModal { get; set; } = true;

        /// <summary>بعد از ورود با چهره، ژتون وعدهٔ جاری بدون باز کردن صفحهٔ رزرو چاپ شود.</summary>
        public bool FaceAutoPrintAfterLogin { get; set; } = true;

        /// <summary>مدت نمایش پیام نتیجهٔ رزرو و لغو، بر حسب ثانیه.</summary>
        public int ReservationMessageSeconds { get; set; } = 1;

        public bool BreakfastReservable { get; set; } = true;
        public bool BreakfastVisible { get; set; } = true;
        public bool LunchReservable { get; set; } = true;
        public bool LunchVisible { get; set; } = true;
        public bool DinnerReservable { get; set; } = true;
        public bool DinnerVisible { get; set; } = true;
        public bool DessertReservable { get; set; } = true;
        public bool DessertVisible { get; set; } = true;
        public bool SideDishReservable { get; set; } = true;
        public bool SideDishVisible { get; set; } = true;

        public bool IsMealVisible(int code) => code switch
        {
            1 => BreakfastVisible,
            2 => LunchVisible,
            3 => DinnerVisible,
            _ => true
        };

        public bool IsMealReservable(int code) => code switch
        {
            1 => BreakfastReservable,
            2 => LunchReservable,
            3 => DinnerReservable,
            _ => true
        };

        public List<FoodReservationDeadlineDayDTO> Days { get; set; } =
            Enumerable.Range(0, 7)
                .Select(i => new FoodReservationDeadlineDayDTO
                {
                    DayOfWeek = i,
                    DaysBefore = 1,
                    CutoffTime = "12:00"
                }).ToList();
    }

    public sealed class FoodReservationDeadlineDayDTO
    {
        /// <summary>مقدار استاندارد DayOfWeek در دات نت: یکشنبه=0 تا شنبه=6</summary>
        public int DayOfWeek { get; set; }

        /// <summary>چند روز قبل از روز غذا امکان رزرو بسته می‌شود.</summary>
        public int DaysBefore { get; set; } = 1;

        /// <summary>ساعت نهایی در تاریخ مهلت (HH:mm).</summary>
        public string CutoffTime { get; set; } = "12:00";
    }
}
