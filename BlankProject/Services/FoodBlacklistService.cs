using BLL;
using Domain.Entities.FoodReservation;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Food.Services;

public sealed class FoodBlacklistService(ApplicationContext db)
{
    public int Threshold
    {
        get => db.FoodBlacklistSettings.AsNoTracking().Where(x => x.Id == 1)
            .Select(x => (int?)x.Threshold).FirstOrDefault() ?? 3;
    }

    public bool IsEnabled => db.FoodBlacklistSettings.AsNoTracking()
        .Where(x => x.Id == 1).Select(x => (bool?)x.IsEnabled).FirstOrDefault() ?? true;

    public int MissedCount(long userId, long resetAfterDetailId)
    {
        var today = FoodTimingRules.GetIranNow().Date;
        var details = db.FoodReserveDetails.AsNoTracking()
            .Where(d => d.FoodReserve.UserId == userId && d.PrintCount == 0 && !d.TicketDate.HasValue && d.Id > resetAfterDetailId)
            .Select(d => new { d.FoodReserve.WeekStartDate, d.Day.Code, d.TicketDate }).ToList();
        return details.Count(d => (d.TicketDate ?? d.WeekStartDate.AddDays(d.Code - 1)).Date < today);
    }

    public bool IsBlocked(long userId)
    {
        if (!IsEnabled) return false;
        var entry = db.FoodReservationBlacklists.Find(userId);
        if (entry?.BlockedAtUtc != null) return true;
        var missed = MissedCount(userId, entry?.ResetAfterDetailId ?? 0);
        if (missed < Threshold) return false;
        if (entry == null) db.FoodReservationBlacklists.Add(new FoodReservationBlacklist { UserId = userId, BlockedAtUtc = DateTime.UtcNow });
        else entry.BlockedAtUtc = DateTime.UtcNow;
        db.SaveChanges();
        return true;
    }

    public void Remove(long userId)
    {
        var entry = db.FoodReservationBlacklists.Find(userId);
        var latest = db.FoodReserveDetails.Where(d => d.FoodReserve.UserId == userId).Max(d => (long?)d.Id) ?? 0;
        if (entry == null) db.FoodReservationBlacklists.Add(new FoodReservationBlacklist { UserId = userId, ResetAfterDetailId = latest });
        else { entry.BlockedAtUtc = null; entry.ResetAfterDetailId = latest; }
        db.SaveChanges();
    }
}
