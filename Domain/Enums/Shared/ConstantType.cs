using System.Collections.Generic;
using System.ComponentModel;
using Utilities.Extentions;

namespace Domain.Enums
{
    /// <summary>
    /// نوع پارامتر موجود در تیبل 
    /// </summary>
    public enum ConstantType
    {
        [CustomDataType(Type = CustomDataType.String, Max = 300)]
        [Description("تلفن")]
        Tel = 0,


        [CustomDataType(Type = CustomDataType.String, Max = 300)]
        [Description("ایمیل")]
        Email = 1,


        [CustomDataType(Type = CustomDataType.String, Max = 300)]
        [Description("آدرس")]
        Address = 2,


        /// <summary>
        /// بعد از چند بار تلاش ناموفق حساب کاربری قفل شود؟
        /// </summary>
        [CustomDataType(Type = CustomDataType.Number, Min = 1, Max = 10, Placeholder = "بین 1 تا 10", DefultValue = "5")]
        [Description("تعداد دفعات مجاز برای ورود ناموفق")]
        FailedLoginCount = 3,



        /// <summary>
        /// کاربر هر چند روز باید کلمه عبور خود را عوض کند
        /// </summary>
        [CustomDataType(Type = CustomDataType.Number, Min = 0, Placeholder = "کاربر هر چند روز باید کلمه عبور خود را تغییر دهد.", DefultValue = "60")]
        [Description("اجبار تغییر کلمه عبور کاربر بعد از چند روز؟")]
        ChangePasswordCycle = 4,



        /// <summary>
        /// تعداد کاراکترهایی که هنگام تغییر کلمه عبور میتواند با گلمه عبور قبلی مشترک باشد.
        /// </summary>
        [CustomDataType(Type = CustomDataType.Number, Min = 0, Placeholder = "کلمه عبور جدید می تواند حداکثر چند کاراکتر مشترک با کلمه عبور قبلی داشته باشد؟", DefultValue = "4")]
        [Description("تعداد کاراکتر های تکراری مجاز در تغییر کلمه عبور")]
        PasswordAllowedSameCharacters = 5,

        /// <summary>
        /// چک کردن تکراری نبودن پسورد با دو یا سه پسورد قدیم
        /// </summary>
        [CustomDataType(Type = CustomDataType.Number, Min = 0, Placeholder = "چک کردن تکراری نبودن پسورد با دو یا سه پسورد قدیم", DefultValue = "3")]
        [Description("چک کردن تکراری نبودن پسورد با دو یا سه پسورد قدیم")]
        PasswordRepaedByOldPass = 6,

        /// <summary>
        /// فعال بودن رزرو آزاد غذا برای همه کاربران، مستقل از سهمیه فردی.
        /// مقدار پیش‌فرض در نبود این تنظیم، غیرفعال است.
        /// </summary>
        [CustomDataType(Type = CustomDataType.Bool, DefultValue = "false")]
        [Description("رزرو آزاد غذا بدون نیاز به سهمیه فردی")]
        FreeFoodReservationEnabled = 7,

        /// <summary>
        /// تنظیمات فشرده و قابل بازگشت زمان چاپ و مهلت رزرو هفتگی.
        /// مقادیر در ستون Value از جدول Constants ذخیره می‌شوند.
        /// </summary>
        [CustomDataType(Type = CustomDataType.String, Max = 300)]
        [Description("زمان‌بندی رزرو و چاپ ژتون غذا")]
        FoodTimingPolicy = 8,
        [CustomDataType(Type = CustomDataType.String, Max = 300)]
        [Description("پیام صفحه ورود با رمز")]
        PasswordLoginMessage = 9,
        [CustomDataType(Type = CustomDataType.String, Max = 300)]
        [Description("پیام صفحه ورود با چهره")]
        FaceLoginMessage = 10,
        [CustomDataType(Type = CustomDataType.String, Max = 300)]
        [Description("خروج خودکار پس از بی‌فعالیتی")]
        IdleSessionPolicy = 11,

        [CustomDataType(Type = CustomDataType.String, Max = 300)]
        [Description("پیام ژتون دریافت‌شده در ورود با چهره")]
        FaceAlreadyReceivedTicketMessage = 12,

        [CustomDataType(Type = CustomDataType.String, Max = 300)]
        [Description("آدرس پایه API نرم‌افزار تخلیه (مدیریت یکپارچه دستگاه‌ها)")]
        DataExtractionApiBaseUrl = 13,

        [CustomDataType(Type = CustomDataType.String, Max = 100)]
        [Description("نام کاربری API نرم‌افزار تخلیه")]
        DataExtractionApiUsername = 14,

        [CustomDataType(Type = CustomDataType.String, Max = 100)]
        [Description("رمز عبور API نرم‌افزار تخلیه")]
        DataExtractionApiPassword = 15,

        [CustomDataType(Type = CustomDataType.String, Max = 300)]
        [Description("پیام نبود رزرو وعده جاری در ورود با چهره")]
        FaceNoCurrentMealReservationMessage = 16,

    }




}
