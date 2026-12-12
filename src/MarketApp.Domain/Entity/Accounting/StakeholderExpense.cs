using MarketApp.Domain.Entity.Main;
namespace MarketApp.Domain.Entity.Accounting;

// A standalone spending register. This table is never an input to profit calculations.
public class StakeholderExpense
{
    public Guid Id { get; set; } = Guid.NewGuid();
    // Readable reference: EX-<branch>-yyyyMMdd-0001 for a branch expense, EX-yyyyMMdd-0001 for a general one.
    public string Number { get; set; } = "";
    public Guid ClientExpenseId { get; set; }
    public string RequestHash { get; set; } = "";
    public Guid? BranchId { get; set; }
    public Branch? Branch { get; set; }
    public string Category { get; set; } = "Other";
    // Amount is always SDG: reports and branch rent use it. BR-FIN-09 keeps the paid currency next to it.
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "SDG";
    public decimal OriginalAmount { get; set; }
    // Units of Currency per USD (1 for USD); null for an SDG expense.
    public decimal? CurrencyPerUsd { get; set; }
    // SDG per USD of the approved rate used; null only for an SDG expense recorded before any rate exists.
    public decimal? SdgPerUsd { get; set; }
    public decimal? AmountUsd { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public string Description { get; set; } = "";
    public string? PaidTo { get; set; }
    public string? ReferenceNumber { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? VoidedByUserId { get; set; }
    public DateTime? VoidedAtUtc { get; set; }
    public string? VoidReason { get; set; }
    public uint Version { get; set; }
}
