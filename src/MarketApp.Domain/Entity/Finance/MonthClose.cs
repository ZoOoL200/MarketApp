namespace MarketApp.Domain.Entity.Finance;

// BR-PRF-11: finance closes a month (Sudan time) at least one day after it ends. Nothing dated inside a closed month
// is accepted afterwards; a correction goes into the current month. Closes are append-only and go in month order.
public sealed class MonthClose
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int Year { get; set; }
    public int Month { get; set; }
    // First instant (UTC) after the month in Sudan time: everything before it is locked.
    public DateTime PeriodEndUtc { get; set; }
    public Guid ClosedByUserId { get; set; }
    public DateTime ClosedAtUtc { get; set; }
    public string Note { get; set; } = "";
}
