namespace Domain.Entities.FoodReservation;

public class FoodReservationBlacklist
{
    public long UserId { get; set; }
    public long ResetAfterDetailId { get; set; }
    public DateTime? BlockedAtUtc { get; set; }
}

public class FoodBlacklistSetting
{
    public int Id { get; set; }
    public int Threshold { get; set; } = 3;
    public bool IsEnabled { get; set; } = true;
}
