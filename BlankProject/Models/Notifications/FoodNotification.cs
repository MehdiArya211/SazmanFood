using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace Food.Models.Notifications;

public sealed class FoodNotificationForm
{
    [Required(ErrorMessage = "عنوان اعلان را وارد کنید.")]
    [StringLength(200, ErrorMessage = "عنوان اعلان حداکثر ۲۰۰ نویسه باشد.")]
    public string Title { get; set; } = "";

    [Required(ErrorMessage = "متن اعلان را وارد کنید.")]
    [StringLength(20000, ErrorMessage = "متن اعلان حداکثر ۲۰٬۰۰۰ نویسه باشد.")]
    public string Body { get; set; } = "";

    public IFormFile? Image { get; set; }
    public IFormFile? Attachment { get; set; }
}

public sealed record FoodNotificationItem(
    Guid Id,
    string Title,
    string Body,
    DateTime CreatedAtUtc,
    bool IsRead,
    DateTime? ReadAtUtc,
    string? ImageOriginalName,
    string? ImageStoredName,
    long? ImageSize,
    string? AttachmentOriginalName,
    string? AttachmentStoredName,
    long? AttachmentSize,
    int ReadCount = 0);

public sealed class FoodNotificationManagePage
{
    public FoodNotificationForm Form { get; init; } = new();
    public IReadOnlyList<FoodNotificationItem> Items { get; init; } = [];
}
