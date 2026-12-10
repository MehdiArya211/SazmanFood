using System.ComponentModel.DataAnnotations;

namespace Domain.Entities;

public class GuestVoucherCode
{
    public long Id { get; set; }
    public long RequestId { get; set; }
    public DateTime ServiceDate { get; set; }
    [Required, MaxLength(6)] public string Code { get; set; }
    public DateTime IssuedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? RedeemedAtUtc { get; set; }
    public int? KioskId { get; set; }
    public long IssuedByUserId { get; set; }
    [MaxLength(64)] public string? DeliveryKeyHash { get; set; }
    public DateTime? DeliveredAtUtc { get; set; }
}

public class GuestVoucherOrgPrefix
{
    [Key] public int OrgId { get; set; }
    [Required, MaxLength(2)] public string Prefix { get; set; }
}
