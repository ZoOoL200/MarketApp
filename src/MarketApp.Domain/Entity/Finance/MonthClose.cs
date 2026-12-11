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

// Fixed at month close (approved 2026-12-11): each branch's net for the month and its 1/3 (manager) and 2/3 (owner) split.
// Manager share = change in the manager's cumulative entitlement, so carried losses are honoured (BR-PRF-10).
public sealed class MonthCloseShare
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MonthCloseId { get; set; }
    public Guid BranchId { get; set; }
    public Guid? ManagerUserId { get; set; }
    public decimal BranchNetSdg { get; set; }
    public decimal ManagerShareSdg { get; set; }
    public decimal OwnerShareSdg { get; set; }
    // The settlement entry posted on the manager's ledger, if one was posted.
    public Guid? LedgerEntryId { get; set; }
    public string? Note { get; set; }
}
