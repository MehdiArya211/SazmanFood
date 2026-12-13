using Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace Domain.Entities
{
    public class GuestExtraFoodRequest : EntityBase
    {
        [Display(Name = "یگان")]
        [Required(ErrorMessage = "{0} الزامی است.")]
        public int OrgId { get; set; }

        [Display(Name = "نام یگان")]
        [Required(ErrorMessage = "{0} الزامی است.")]
        [MaxLength(200)]
        public string OrgTitle { get; set; }

        [Display(Name = "وعده")]
        [Required(ErrorMessage = "{0} الزامی است.")]
        public long MealId { get; set; }

        [Display(Name = "نوع پرسنل")]
        [Required(ErrorMessage = "{0} الزامی است.")]
        public long PersonalTypeId { get; set; }

        [Display(Name = "نوع خدمت")]
        [Required(ErrorMessage = "{0} الزامی است.")]
        public long YeganTypeId { get; set; }

        [Display(Name = "از تاریخ")]
        [Required(ErrorMessage = "{0} الزامی است.")]
        public DateTime FromDate { get; set; }

        [Display(Name = "تا تاریخ")]
        [Required(ErrorMessage = "{0} الزامی است.")]
        public DateTime ToDate { get; set; }

        [Display(Name = "تعداد مهمان")]
        [Range(0, int.MaxValue)]
        public int GuestCount { get; set; }

        // 1: کدهای یک‌بارمصرف؛ 2: یک بن جمعی برای همه مهمانان.
        public int? GuestPrintMode { get; set; }
        public DateTime? GuestBulkPrintedAtUtc { get; set; }
        [MaxLength(64)] public string? GuestBulkDeliveryKeyHash { get; set; }
        public DateTime? GuestBulkDeliveredAtUtc { get; set; }

        [Display(Name = "تعداد مازاد بر سهمیه")]
        [Range(0, int.MaxValue)]
        public int ExtraQuotaCount { get; set; }

        [Display(Name = "وضعیت")]
        public GuestExtraFoodRequestStatus Status { get; set; }

        public long CreatorId { get; set; }

        [MaxLength(200)]
        public string CreatorFullName { get; set; }

        public DateTime RequestCreateDate { get; set; }

        public long? SenderId { get; set; }

        [MaxLength(200)]
        public string SenderFullName { get; set; }

        public DateTime? SendDate { get; set; }

        [Display(Name = "شناسه تأییدکننده انتخاب‌شده")]
        public long? RecipientUserId { get; set; }

        [Display(Name = "نام تأییدکننده انتخاب‌شده")]
        [MaxLength(200)]
        public string RecipientFullName { get; set; }

        public long? ApproverId { get; set; }

        [MaxLength(200)]
        public string ApproverFullName { get; set; }

        public DateTime? ApproveDate { get; set; }

        public long? ReturnerId { get; set; }

        [MaxLength(200)]
        public string ReturnerFullName { get; set; }

        public DateTime? ReturnDate { get; set; }

        [MaxLength(1000)]
        public string ReturnReason { get; set; }

        public long? CancelerId { get; set; }

        [MaxLength(200)]
        public string CancelerFullName { get; set; }

        public DateTime? CancelDate { get; set; }

        [MaxLength(1000)]
        public string CancelReason { get; set; }

        public Meal Meal { get; set; }

        public PersonalType PersonalType { get; set; }

        public YeganType YeganType { get; set; }

        public List<GuestExtraFoodRequestAttachment> Attachments
        {
            get;
            set;
        } = new();
    }
}
