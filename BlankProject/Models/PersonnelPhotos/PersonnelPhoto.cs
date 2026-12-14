using System.ComponentModel.DataAnnotations;

namespace Food.Models.PersonnelPhotos;

public sealed record PersonnelPhoto(Guid Id, string FirstName, string LastName, string PersonnelCode,
    string PhotoName, string ContentType, long Size, DateTime CreatedUtc, long UploadedBy);

public sealed class PersonnelPhotoForm
{
    [Required(ErrorMessage = "نام را وارد کنید."), StringLength(80, ErrorMessage = "نام حداکثر ۸۰ نویسه باشد.")]
    public string FirstName { get; set; } = "";
    [Required(ErrorMessage = "نام خانوادگی را وارد کنید."), StringLength(80, ErrorMessage = "نام خانوادگی حداکثر ۸۰ نویسه باشد.")]
    public string LastName { get; set; } = "";
    [Required(ErrorMessage = "کد پرسنلی را وارد کنید."), RegularExpression("^[0-9]{1,20}$", ErrorMessage = "کد پرسنلی باید شامل ۱ تا ۲۰ رقم باشد.")]
    public string PersonnelCode { get; set; } = "";
    [Required(ErrorMessage = "عکس پرسنلی را انتخاب کنید.")]
    public IFormFile? Photo { get; set; }
}

public sealed class PersonnelPhotosPage
{
    public PersonnelPhotoForm Form { get; init; } = new();
    public IReadOnlyList<PersonnelPhoto> Records { get; init; } = [];
    public string Search { get; init; } = "";
    public string FromDate { get; init; } = "";
    public string ToDate { get; init; } = "";
    public bool IsAdmin { get; init; }
    public bool CanSubmit { get; init; }
    public bool HasSubmitted { get; init; }
    public int Page { get; init; } = 1;
    public int Pages { get; init; } = 1;
    public int Matches { get; init; }
    public int Total { get; init; }
}
