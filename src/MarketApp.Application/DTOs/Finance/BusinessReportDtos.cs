using System.Text.Json.Serialization;
namespace MarketApp.Application.DTOs.Finance;

// Reports catalog (approved 2026-12-11). Periods are Sudan business days sent as UTC instants; the end is exclusive.
// Fields that only finance may read are null for everyone else and left out of the JSON.

// R-02 صافي ربح المالك = owner margin (B − C, SDG at each sale's rate) − central damage + 2/3 of every branch net − owner expenses.
// USD-only adjustments (purchase corrections, transfer losses) are listed separately and not converted.
public record OwnerNetBranchDto(Guid BranchId, string BranchName, decimal OwnerMarginSdg, decimal? OwnerMarginUsd,
    decimal BranchNetSdg, decimal ManagerShareSdg, decimal OwnerShareSdg);
public record OwnerNetDto(DateTime FromUtc, DateTime ToUtc, DateTime GeneratedAtUtc,
    decimal OwnerMarginSdg, decimal? OwnerMarginUsd, decimal CentralDamageSdg, decimal BranchNetSdg, decimal ManagerShareSdg,
    decimal OwnerShareSdg, decimal OwnerExpensesSdg, decimal OwnerNetSdg,
    decimal PurchaseCorrectionsUsd, decimal TransferLossUsd, int MissingCostEntries,
    bool IsFinal, DateTime? ClosedThroughUtc, IReadOnlyList<OwnerNetBranchDto> Branches);

// R-03 أداء الفروع. Manager share for a period = 1/3 of the cumulative positive net at its end minus the same at its start,
// so carried losses are honoured; owner share = period net − manager share (BR-PRF-10).
public record BranchPerformanceRow(Guid BranchId, string BranchName, int SalesCount, decimal SalesSdg, decimal RefundsSdg, decimal NetSalesSdg,
    decimal BranchMarginSdg, decimal VisibleExpensesSdg, decimal BranchNetSdg, decimal ManagerShareSdg, decimal OwnerShareSdg,
    decimal? PreviousNetSalesSdg, decimal? PreviousBranchNetSdg,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? OwnerMarginSdg);
public record BranchPerformanceDto(DateTime FromUtc, DateTime ToUtc, DateTime? PreviousFromUtc, DateTime GeneratedAtUtc, bool CanViewFinancials,
    IReadOnlyList<BranchPerformanceRow> Rows, BranchPerformanceRow Totals);

// R-06 قيمة المخزون (finance only).
public record StockValueRow(Guid LocationId, string LocationName, Guid? BranchId, string? BranchName, decimal Quantity, decimal ValueUsd, decimal? ValueSdg, int MissingCost);
public record StockValueDto(DateTime GeneratedAtUtc, decimal? SdgPerUsd, IReadOnlyList<StockValueRow> Rows, decimal Quantity, decimal ValueUsd, decimal? ValueSdg, int MissingCost);

// R-07 النواقص وأيام التغطية.
public record StockCoverRow(Guid ProductId, string ProductName, string Sku, Guid BranchId, string BranchName, decimal Quantity, decimal SoldInWindow,
    decimal AveragePerDay, decimal? DaysOfCover, decimal SuggestedQuantity, decimal AvailableElsewhere, string Status);
public record StockCoverDto(DateTime GeneratedAtUtc, int WindowDays, int TargetDays, IReadOnlyList<StockCoverRow> Rows, int TotalCount);

// R-13 الإقفالات والنقدية.
public record ClosingReportRow(Guid Id, string Number, Guid BranchId, string BranchName, DateTime SubmittedAtUtc, string Status,
    decimal CashSalesSdg, decimal BankakSalesSdg, decimal RefundsSdg, decimal ExpensesSdg, decimal WithdrawalsSdg,
    decimal ExpectedCashSdg, decimal CountedCashSdg, decimal CashDifferenceSdg, decimal HeldCashSdg);
public record ClosingBranchSummary(Guid BranchId, string BranchName, int Closings, decimal CashSalesSdg, decimal BankakSalesSdg,
    decimal ShortageSdg, decimal SurplusSdg, DateTime? LastClosingAtUtc, bool Overdue);
public record ClosingReportDto(DateTime FromUtc, DateTime ToUtc, DateTime GeneratedAtUtc, IReadOnlyList<ClosingBranchSummary> Branches,
    IReadOnlyList<ClosingReportRow> Rows);

// Seller shift summary (cashier): the seller's own sales for the current Sudan day. No baseline, cost or profit.
public record SellerDaySummaryDto(DateOnly Day, int SalesCount, decimal SalesSdg, decimal CashSdg, decimal BankakSdg, int ReturnsCount, decimal RefundsSdg);

// R-01: today against the same weekday last week, per branch.
public record TodayCompareRow(Guid BranchId, string BranchName, decimal TodaySdg, decimal LastWeekSdg);
public record TodayCompareDto(DateOnly Day, IReadOnlyList<TodayCompareRow> Rows);

// Month close fixes the 1/3 and 2/3 split of every branch for that month.
public record MonthShareDto(Guid BranchId, string BranchName, Guid? ManagerUserId, decimal BranchNetSdg, decimal ManagerShareSdg, decimal OwnerShareSdg, string? Note);
