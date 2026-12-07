namespace MarketApp.Domain.Entity.Sales;

// Append-only history of the branch's held cash (أمانة): a confirmed surplus adds to it,
// a finance release takes it out of the drawer.
public sealed class HeldCashMovement
{
    public const string Surplus = "Surplus", Release = "Release";
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientOperationId { get; set; }
    public Guid BranchId { get; set; }
    public string Kind { get; set; } = Surplus;
    public decimal ChangeSdg { get; set; }
    public decimal BalanceAfterSdg { get; set; }
    public Guid? DailyClosingId { get; set; }
    public string Reason { get; set; } = "";
    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
