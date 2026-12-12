using System.ComponentModel.DataAnnotations;
namespace MarketApp.Application.DTOs.Sales;
public sealed class InitializeStockCostDto
{
    public Guid ClientChangeId { get; set; }
    public Guid ProductId { get; set; }
    public Guid InventoryLocationId { get; set; }
    [Range(typeof(decimal), "0", "999999999999999.999")] public decimal ExpectedQuantity { get; set; }
    [Required, Range(typeof(decimal), "0", "1000000000")] public decimal? UnitCostUsd { get; set; }
    [Required, StringLength(1000, MinimumLength = 3)] public string Reason { get; set; } = "";
}
public sealed class RecordHistoricalCostDto
{
    [Required, Range(typeof(decimal), "0", "1000000000")] public decimal? UnitCostUsd { get; set; }
    [Required, StringLength(1000, MinimumLength = 3)] public string Reason { get; set; } = "";
}
public sealed class CreateExpenseDto
{
    public Guid ClientExpenseId { get; set; }
    [Required, RegularExpression("^(Salary|Rent|Other)$")] public string Category { get; set; } = "Other";
    public Guid? EmployeeUserId { get; set; }
    [Range(typeof(decimal), "0.0001", "1000000000000")] public decimal Amount { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    [Required, StringLength(1000, MinimumLength = 3)] public string Description { get; set; } = "";
    // BR-CLS-02: cash taken from the branch drawer; the next daily closing subtracts it.
    // The branch manager's expenses are drawer expenses unless he says otherwise.
    public bool? PaidFromDrawer { get; set; }
    // Cash (default) or Bankak. Bankak lowers the Bankak remittance in the closing instead of the cash.
    public MarketApp.Domain.Enums.PaymentMethod? PaymentMethod { get; set; }
}
public sealed class ConvertExpenseDto
{
    [Required, StringLength(1000, MinimumLength = 3)] public string Reason { get; set; } = "";
}
public sealed class ExpenseRegisterQuery
{
    [Range(1, 1000000)] public int PageNumber { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 25;
    [RegularExpression("^(Branch|Owner)$")] public string? ChargedTo { get; set; }
    public Guid? BranchId { get; set; }
    public DateTime? FromUtc { get; set; }
    public DateTime? ToUtc { get; set; }
    public bool IncludeVoided { get; set; }
    // Matches the readable number (EX-...) or the description.
    [StringLength(100)] public string? Search { get; set; }
}
// BR-EXP-08: one register for every expense, with who bears it.
public record ExpenseRegisterRowDto(Guid Id, string ChargedTo, Guid? BranchId, string? BranchName, string Category,
    decimal Amount, DateTime OccurredAtUtc, string Description, bool PaidFromDrawer, Guid CreatedByUserId,
    DateTime CreatedAtUtc, DateTime? VoidedAtUtc, string? VoidReason, Guid? ConvertedToWithdrawalId)
{
    public string Number { get; init; } = "";
}
public sealed class VoidExpenseDto
{
    [Required, StringLength(1000, MinimumLength = 3)] public string Reason { get; set; } = "";
}
public record StockCostDto(Guid ProductId, Guid InventoryLocationId, decimal Quantity, decimal? AverageUnitCostUsd);
public record ExpenseDto(Guid Id, Guid BranchId, Guid ClientExpenseId, string Category, Guid? EmployeeUserId,
    decimal Amount, DateTime OccurredAtUtc, string Description, Guid CreatedByUserId, DateTime CreatedAtUtc,
    Guid? VoidedByUserId, DateTime? VoidedAtUtc, string? VoidReason)
{
    public bool PaidFromDrawer { get; init; }
    public MarketApp.Domain.Enums.PaymentMethod PaymentMethod { get; init; } = MarketApp.Domain.Enums.PaymentMethod.Cash;
    public Guid? DailyClosingId { get; init; }
    public Guid? ConvertedToWithdrawalId { get; init; }
    public string Number { get; init; } = "";
}
public record SaleAccountingLineDto(Guid Id, Guid ProductId, decimal Quantity, decimal ReturnedQuantity,
    decimal? UnitCostUsd, decimal BaselineUnitPrice, decimal SellingUnitPrice, decimal? StakeholderProfit,
    decimal BranchGrossProfit, Guid? CostRecordedByUserId, DateTime? CostRecordedAtUtc, string? CostReason)
{
    // StakeholderProfit is in SDG (USD cost at the sale's own rate); this is the same margin in USD.
    public decimal? StakeholderProfitUsd { get; init; }
}
public record StakeholderBranchProfitDto(Guid BranchId, string BranchName, decimal BaselineSalesValue,
    decimal ReturnedBaselineValue, decimal NetBaselineValue, decimal? NetPurchaseCost, decimal? GrossProfit, int MissingCostEntries)
{
    // SDG figures above convert USD cost at each sale's rate; these are the USD originals (BR-FIN-01).
    public decimal? NetPurchaseCostUsd { get; init; }
    public decimal? GrossProfitUsd { get; init; }
}
public record StakeholderProfitDto(DateTime FromUtc, DateTime ToUtc, Guid? BranchId, decimal NetBaselineValue,
    decimal? NetPurchaseCost, decimal? GrossProfit, int MissingCostEntries, IReadOnlyList<StakeholderBranchProfitDto> Branches)
{
    public decimal CentralDamage { get; init; }
    public decimal? NetPurchaseCostUsd { get; init; }
    public decimal? GrossProfitUsd { get; init; }
    public decimal? AfterDamage => GrossProfit - CentralDamage;
    // BR-PUR-11: cost change of units already distributed or sold, recorded in the month of the correction (all-branch view only).
    // Positive = the goods cost more than recorded, so the owner's USD profit goes down.
    public decimal PurchaseCorrectionsUsd { get; init; }
    public decimal? GrossProfitUsdAfterCorrections => GrossProfitUsd - PurchaseCorrectionsUsd;
    // BR-TRF: shortage or damage declared when a transfer is received, valued at its shipped USD cost (owner's loss).
    public decimal TransferLossUsd { get; init; }
    public int TransferLossMissingCost { get; init; }
    public decimal? GrossProfitUsdAfterAdjustments => GrossProfitUsd - PurchaseCorrectionsUsd - TransferLossUsd;
}
