using MarketApp.Domain.Entity.Main;
namespace MarketApp.Domain.Entity.Sales;
public class BranchExpense
{
    public Guid Id { get; set; } = Guid.NewGuid();
    // Readable reference, e.g. EX-KRT-20261212-0001; Id stays the internal key.
    public string Number { get; set; } = "";
    public Guid BranchId { get; set; }
    public Branch Branch { get; set; } = null!;
    public Guid ClientExpenseId { get; set; }
    public string RequestHash { get; set; } = "";
    public string Category { get; set; } = "Other";
    public Guid? EmployeeUserId { get; set; }
    public decimal Amount { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public string Description { get; set; } = "";
    // BR-CLS-02: paid in cash from the branch drawer, so it lowers the day's remittance.
    public bool PaidFromDrawer { get; set; }
    // Paid in cash from the drawer, or by Bankak from the branch's Bankak takings; the closing lowers that side.
    public MarketApp.Domain.Enums.PaymentMethod PaymentMethod { get; set; } = MarketApp.Domain.Enums.PaymentMethod.Cash;
    public Guid? DailyClosingId { get; set; }
    // BR-EXP-02/09: the owner turned this expense into a personal withdrawal of the manager.
    public Guid? ConvertedToWithdrawalId { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? VoidedByUserId { get; set; }
    public DateTime? VoidedAtUtc { get; set; }
    public string? VoidReason { get; set; }
    public uint Version { get; set; }
}
