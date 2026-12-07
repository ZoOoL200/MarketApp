using MarketApp.Domain.Enums;

namespace MarketApp.Domain.Entity.Finance;

// BR-EXP-05/06: the branch manager asks to take money from his third; the owner approves each
// request. Above his balance it is an advance and needs the owner's explicit consent.
public sealed class WithdrawalRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public Guid ClientRequestId { get; set; }
    public string RequestHash { get; set; } = "";
    public Guid BranchId { get; set; }
    public Guid ManagerUserId { get; set; }
    public decimal AmountSdg { get; set; }
    // BR-CLS-02: taken in cash from the branch drawer, so the next daily closing subtracts it.
    public bool PaidFromDrawer { get; set; }
    public string Note { get; set; } = "";
    public DateTime RequestedAtUtc { get; set; }
    public WithdrawalStatus Status { get; set; } = WithdrawalStatus.Pending;
    public Guid? DecidedByUserId { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
    public string? DecisionNote { get; set; }
    // True when the approved amount was above the manager's available balance (BR-EXP-06).
    public bool IsAdvance { get; set; }
    public Guid? LedgerEntryId { get; set; }
    public Guid? DailyClosingId { get; set; }
    public uint Version { get; set; }
}
