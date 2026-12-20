namespace DTO.Base;

/// <summary>
/// تنظیمات اتصال به API نرم‌افزار تخلیه (مدیریت یکپارچه دستگاه‌ها).
/// </summary>
public sealed class DataExtractionApiSettingsDTO
{
    public string BaseUrl { get; set; } = "";
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
}
