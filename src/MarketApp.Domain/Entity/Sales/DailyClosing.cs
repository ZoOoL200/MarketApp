using MarketApp.Domain.Entity.Main;
using MarketApp.Domain.Enums;

namespace MarketApp.Domain.Entity.Sales;

// BR-CLS-01..10: one remittance of the branch's money to the owner. A closing takes every
// sale, return and drawer expense of the branch that no earlier closing took (BR-CLS-10),
// so late offline sales and a missed day fall into the next closing, never into a gap.
public class DailyClosing
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public Guid ClientClosingId { get; set; }
    public string RequestHash { get; set; } = "";
    public Guid BranchId { get; set; }
    public Branch Branch { get; set; } = null!;
    public Guid SubmittedByUserId { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    // Range of the records taken, for display only; membership is by DailyClosingId.
    public DateTime? FirstRecordAtUtc { get; set; }
    public DateTime? LastRecordAtUtc { get; set; }
    public int SalesCount { get; set; }
    public int ReturnsCount { get; set; }
    public int ExpensesCount { get; set; }
    public decimal CashSalesSdg { get; set; }
    public decimal BankakSalesSdg { get; set; }
    public decimal CashRefundsSdg { get; set; }
    public decimal BankakRefundsSdg { get; set; }
    public decimal DrawerExpensesSdg { get; set; }
    // Branch expenses paid by Bankak; they lower the Bankak remittance (DrawerExpensesSdg is cash only).
    public decimal BankakExpensesSdg { get; set; }
    // Approved manager withdrawals paid from the drawer (BR-CLS-02); filled from batch 3.
    public decimal DrawerWithdrawalsSdg { get; set; }
    // BR-CLS-09: the fixed float left in the drawer, copied from the branch at submission.
    public decimal CashFloatSdg { get; set; }
    // Earlier surpluses kept in the drawer as أمانة (Ahmed 2026-12-07); counted cash includes them.
    public decimal HeldCashSdg { get; set; }
    // BR-SAL-13: cash of held offline sales sits in the drawer but belongs to no posted sale yet.
    public decimal PendingOfflineCashSdg { get; set; }
    public decimal ExpectedCashSdg { get; set; }
    public decimal ExpectedBankakSdg { get; set; }
    public decimal CountedCashSdg { get; set; }
    // (Counted − float) − expected. Negative = shortage (BR-CLS-04), positive = surplus (BR-CLS-07).
    public decimal CashDifferenceSdg { get; set; }
    // BR-CLS-04: the manager-ledger deduction posted when the owner confirmed a shortage.
    public Guid? ShortageLedgerEntryId { get; set; }
    public string? ManagerNote { get; set; }
    public DailyClosingStatus Status { get; set; } = DailyClosingStatus.Submitted;
    public Guid? ConfirmedByUserId { get; set; }
    public DateTime? ConfirmedAtUtc { get; set; }
    public string? ConfirmationNote { get; set; }
    public Guid? ReturnedByUserId { get; set; }
    public DateTime? ReturnedAtUtc { get; set; }
    public string? ReturnReason { get; set; }
    public uint Version { get; set; }
}
