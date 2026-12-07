namespace MarketApp.Domain.Entity.Finance;

// Mutable balance anchor. All changes must be backed by an immutable ledger entry.
public sealed class BranchFinanceAccount
{
    public Guid BranchId { get; set; }
    public Guid ManagerUserId { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime ThroughUtc { get; set; }
    public decimal CumulativeNetSdg { get; set; }
    public decimal EntitlementSdg { get; set; }
    public decimal AvailableSdg { get; set; }
    public int Sequence { get; set; }
    public int Version { get; set; }
    // False while the account holds only deductions (withdrawals, cash shortages) and no
    // settlement has fixed StartUtc yet; the first settlement then chooses StartUtc.
    public bool HasSettlement { get; set; } = true;
}

// Credits, payments and reversals are append-only; never edit a paid historical row.
public sealed class ManagerLedgerEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientOperationId { get; set; }
    public string RequestHash { get; set; } = "";
    public Guid BranchId { get; set; }
    public Guid ManagerUserId { get; set; }
    public int Sequence { get; set; }
    public string Kind { get; set; } = "Settlement";
    public decimal ChangeSdg { get; set; }
    public decimal AvailableAfterSdg { get; set; }
    public decimal EntitlementSdg { get; set; }
    public decimal CumulativeNetSdg { get; set; }
    public DateTime ThroughUtc { get; set; }
    public Guid? ReversesEntryId { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string Reason { get; set; } = "";
    public string? Reference { get; set; }
}
