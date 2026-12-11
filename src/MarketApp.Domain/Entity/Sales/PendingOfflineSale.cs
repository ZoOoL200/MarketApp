namespace MarketApp.Domain.Entity.Sales;

// BR-SAL-13: an offline sale the server could not post (stock or price changed meanwhile).
// The customer already paid, so it is held, never dropped, until it is posted or voided with a reason.
public sealed class PendingOfflineSale
{
    public const string Pending = "Pending", Posted = "Posted", Voided = "Voided";
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BranchId { get; set; }
    public Guid ClientSaleId { get; set; }
    public string RequestHash { get; set; } = "";
    public Guid SoldByUserId { get; set; }
    public DateTime SoldAtUtc { get; set; }
    public string SubmissionJson { get; set; } = "";
    public decimal TotalSdg { get; set; }
    public decimal CashSdg { get; set; }
    public decimal BankakSdg { get; set; }
    public string Reason { get; set; } = "";
    public string Status { get; set; } = Pending;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? ResolvedByUserId { get; set; }
    public DateTime? ResolvedAtUtc { get; set; }
    public string? ResolutionNote { get; set; }
    public Guid? SalesInvoiceId { get; set; }
}

// BR-SAL-12: each cashier device reports in, so the owner sees which registers are offline.
public sealed class CashierRegister
{
    public Guid Id { get; set; }
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    // Short per-branch code (K1, K2…) printed in this register's offline receipt numbers; set on its first heartbeat.
    public string? Code { get; set; }
    public Guid LastUserId { get; set; }
    public DateTime LastSeenAtUtc { get; set; }
    public string? AppVersion { get; set; }
    public int PendingSales { get; set; }
}
