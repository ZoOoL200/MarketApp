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
    // Required when the drawer had a surplus: BR-CLS-07 holds it for the owner's review.
    [StringLength(1000)] public string? Note { get; set; }
}
public sealed class SetCashFloatDto
{
    [Range(typeof(decimal), "0", "1000000000")] public decimal CashFloat { get; set; }
}
public sealed class DailyClosingQuery
{
    [Range(1, 1000000)] public int PageNumber { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 25;
    public DailyClosingStatus? Status { get; set; }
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
}

public record DailyClosingDto(Guid Id, string Number, Guid ClientClosingId, Guid BranchId,
    Guid SubmittedByUserId, DateTime SubmittedAtUtc, DailyClosingPreviewDto Amounts,
    decimal CountedCash, decimal CashDifference, string? ManagerNote, DailyClosingStatus Status,
    Guid? ConfirmedByUserId, DateTime? ConfirmedAtUtc, string? ConfirmationNote)
{
    public decimal Shortage => CashDifference < 0 ? -CashDifference : 0;
    public decimal Surplus => CashDifference > 0 ? CashDifference : 0;
}
