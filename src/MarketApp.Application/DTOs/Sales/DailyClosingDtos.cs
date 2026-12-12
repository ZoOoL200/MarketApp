using System.ComponentModel.DataAnnotations;
using MarketApp.Domain.Enums;

namespace MarketApp.Application.DTOs.Sales;

public sealed class SubmitDailyClosingDto
{
    public Guid ClientClosingId { get; set; }
    // BR-CLS-05: the cash the manager counted in the drawer, float included.
    [Range(typeof(decimal), "0", "100000000000")] public decimal CountedCash { get; set; }
    [StringLength(1000)] public string? Note { get; set; }
}
public sealed class ConfirmDailyClosingDto
{
    // Optional. A surplus stays in the drawer as أمانة (held cash) without a note.
    [StringLength(1000)] public string? Note { get; set; }
}
public sealed class ReturnDailyClosingDto
{
    // Why the owner sends the closing back; its records open again for a new count.
    [Required, StringLength(1000, MinimumLength = 3)] public string Reason { get; set; } = "";
}
public sealed class ReleaseHeldCashDto
{
    public Guid ClientOperationId { get; set; }
    [Range(typeof(decimal), "0.01", "100000000000")] public decimal Amount { get; set; }
    [Required, StringLength(1000, MinimumLength = 3)] public string Reason { get; set; } = "";
}
public record HeldCashMovementDto(Guid Id, Guid BranchId, string Kind, decimal Change, decimal BalanceAfter,
    Guid? DailyClosingId, string Reason, Guid CreatedByUserId, DateTime CreatedAtUtc);
public sealed class SetCashFloatDto
{
    [Range(typeof(decimal), "0", "1000000000")] public decimal CashFloat { get; set; }
}
public sealed class DailyClosingQuery
{
    [Range(1, 1000000)] public int PageNumber { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 25;
    public DailyClosingStatus? Status { get; set; }
    // Part of the readable number, e.g. DC-KRT-20261212.
    [StringLength(100)] public string? Search { get; set; }
}

// What the branch owes right now: everything that no earlier closing took (BR-CLS-10).
public record DailyClosingPreviewDto(Guid BranchId, DateTime? FirstRecordAtUtc, DateTime? LastRecordAtUtc,
    int SalesCount, int ReturnsCount, int ExpensesCount,
    decimal CashSales, decimal BankakSales, decimal CashRefunds, decimal BankakRefunds,
    decimal DrawerExpenses, decimal DrawerWithdrawals, decimal CashFloat,
    decimal ExpectedCash, decimal ExpectedBankak)
{
    // BR-CLS-02/03: the whole remittance, cash and Bankak together.
    public decimal TotalDue => ExpectedCash + ExpectedBankak;
    // Held surpluses (أمانة) that stay in the drawer with the float; the count includes them.
    public decimal HeldCash { get; init; }
    // Expenses paid by Bankak (DrawerExpenses is the cash ones); already taken out of ExpectedBankak.
    public decimal BankakExpenses { get; init; }
    public int WithdrawalsCount { get; init; }
    // BR-SAL-13: cash of offline sales held for review; it stays in the drawer like the float until they are posted or voided.
    public decimal PendingOfflineCash { get; init; }
    public int PendingOfflineSales { get; init; }
}

public record DailyClosingDto(Guid Id, string Number, Guid ClientClosingId, Guid BranchId,
    Guid SubmittedByUserId, DateTime SubmittedAtUtc, DailyClosingPreviewDto Amounts,
    decimal CountedCash, decimal CashDifference, string? ManagerNote, DailyClosingStatus Status,
    Guid? ConfirmedByUserId, DateTime? ConfirmedAtUtc, string? ConfirmationNote)
{
    public decimal Shortage => CashDifference < 0 ? -CashDifference : 0;
    public decimal Surplus => CashDifference > 0 ? CashDifference : 0;
    public Guid? ShortageLedgerEntryId { get; init; }
    public Guid? ReturnedByUserId { get; init; }
    public DateTime? ReturnedAtUtc { get; init; }
    public string? ReturnReason { get; init; }
}
