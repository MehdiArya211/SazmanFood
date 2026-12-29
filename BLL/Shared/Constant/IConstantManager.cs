using Domain.Entities;
using Domain.Enums;
using DTO.Base;
using DTO.DataTable;
using Infrastructure.Data;

namespace BLL.Interface
{
    public interface IConstantManager : IManager<Constant, ApplicationContext>
    {
        /// <summary>
        /// گرفتن لیست برای نمایش در پنل مدیریت
        /// </summary>
        /// <returns></returns>
        DataTableResponseDTO<Constant> GetDataTableDTO(DataTableSearchDTO searchData);



        /// <summary>
        /// ویرایش اطلاعات
        /// </summary>
        /// <param name="Id"></param>
        /// <param name="Value"></param>
        /// <returns></returns>
        BaseResult Update(long Id, string Value);





        /// <summary>
        /// گرفتن تعداد دفعات مجاز برای لاگین ناموفق
        /// </summary>
        /// <returns></returns>
        int GetFailedLoginCount();





        /// <summary>
        /// کاربر هر چند روز کلمه عبور را تغییر دهد
        /// <para>
        /// مقدار پیشفرض 60 است.
        /// </para>
        /// </summary>
        /// <returns></returns>
        int? GetChangePasswordCycle();





        /// <summary>
        /// تعداد کاراکترهایی که هنگام تغییر کلمه عبور میتواند با گلمه عبور قبلی مشترک باشد.
        /// <para>
        /// مقدار پیشفرض 4 است.
        /// </para>
        /// </summary>
        /// <returns></returns>
        int? GetPasswordAllowedSameCharacters();





        /// <summary>
        /// خواندن مقدار عددی از مقادیر ثابت
        /// </summary>
        /// <param name="Type">نوع مقادیر ثابت مورد نظر</param>
        /// <returns></returns>
        int? GetNumberValue(ConstantType Type);

        /// <summary>
        /// آیا رزرو غذا برای همه کاربران فعال است؟
        /// در نبود رکورد تنظیمات، پاسخ false است.
        /// </summary>
        bool IsFreeFoodReservationEnabled();

        /// <summary>
        /// روشن یا خاموش کردن حالت رزرو آزاد.
        /// تنها کنترلر مدیریت مجاز به فراخوانی تغییر وضعیت است.
        /// </summary>
        BaseResult SetFreeFoodReservationEnabled(bool enabled);

        /// <summary>خواندن محدودیت‌های چاپ و رزرو؛ در نبود تنظیمات هر دو غیرفعال‌اند.</summary>
        FoodTimingPolicyDTO GetFoodTimingPolicy();

        /// <summary>اعتبارسنجی و ثبت یک‌جای محدودیت‌های زمانی.</summary>
        string GetFoodSettingsRevision();
        BaseResult SaveFoodTimingPolicy(FoodTimingPolicyDTO policy, string expectedRevision = null, bool? freeReservationEnabled = null, bool? blacklistEnabled = null, int? blacklistThreshold = null);

        LoginPageMessageDTO GetLoginPageMessage(bool faceLogin);
        BaseResult SaveLoginPageMessage(bool faceLogin, LoginPageMessageDTO message);

        /// <summary>
        /// متن مودال ورود با چهره وقتی ژتون وعده قبلاً چاپ شده است.
        /// </summary>
        string GetFaceAlreadyReceivedTicketMessage();
        BaseResult SaveFaceAlreadyReceivedTicketMessage(string message);

        string GetFaceNoCurrentMealReservationMessage();
        BaseResult SaveFaceNoCurrentMealReservationMessage(string message);

        /// <summary>
        /// تنظیمات اتصال به API نرم‌افزار تخلیه برای ثبت پرسنل از عکس پرسنلی.
        /// </summary>
        DataExtractionApiSettingsDTO GetDataExtractionApiSettings();
        BaseResult SaveDataExtractionApiSettings(DataExtractionApiSettingsDTO settings);

    }
}
