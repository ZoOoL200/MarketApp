using System.Text.Json.Serialization;
namespace MarketApp.Application.DTOs.Finance;

// Reports catalog batch 2 (D1 approved 2026-12-11; batch 2 asked for 2026-12-11). Same rules as batch 1:
// Sudan days sent as UTC instants with an exclusive end; cost, owner margin and rent never reach a branch manager.

// R-05 ربحية المنتجات: top and bottom products by branch margin (S − B, net of returns).
public record ProductProfitRow(Guid ProductId, string ProductName, string Sku, string CategoryName, decimal SoldQuantity, decimal ReturnedQuantity,
    decimal NetSalesSdg, decimal BranchMarginSdg, decimal AveragePriceSdg, decimal AverageBaselineSdg, decimal MarginPercent,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? OwnerMarginSdg);
public record ProductProfitDto(DateTime FromUtc, DateTime ToUtc, DateTime GeneratedAtUtc, bool CanViewFinancials, int ProductCount,
    IReadOnlyList<ProductProfitRow> Top, IReadOnlyList<ProductProfitRow> Bottom);

// R-08 المخزون الراكد: stock in a branch with no sale there for at least N days.
public record DeadStockRow(Guid ProductId, string ProductName, string Sku, Guid BranchId, string BranchName, decimal Quantity,
    DateTime? LastSoldAtUtc, int? DaysSinceSale, string? SellsInBranch,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ValueUsd);
public record DeadStockDto(DateTime GeneratedAtUtc, int Days, bool CanViewFinancials, IReadOnlyList<DeadStockRow> Rows, int TotalCount, decimal Quantity,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ValueUsd);

// R-09 كارت الصنف: opening balance, every movement with its document, closing balance.
public record ItemCardRow(DateTime OccurredAtUtc, string Kind, string? Document, decimal In, decimal Out, decimal Balance);
public record ItemCardDto(Guid ProductId, string ProductName, string Sku, Guid LocationId, string LocationName, DateTime FromUtc, DateTime ToUtc,
    decimal Opening, decimal TotalIn, decimal TotalOut, decimal Closing, IReadOnlyList<ItemCardRow> Rows);

// R-10 التحويلات.
public record TransferReportRow(Guid Id, string Number, string Source, string Destination, string Status, DateTime CreatedAtUtc, DateTime? ShippedAtUtc,
    DateTime? ReceivedAtUtc, int? DaysInTransit, decimal Quantity, decimal ShortQuantity, decimal DamagedQuantity, decimal LossBaselineSdg,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? LossCostUsd);
public record TransferReportDto(DateTime FromUtc, DateTime ToUtc, DateTime GeneratedAtUtc, bool CanViewFinancials, int InTransit, int InTransitOverDays,
    decimal ShortQuantity, decimal DamagedQuantity, decimal LossBaselineSdg,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? LossCostUsd,
    IReadOnlyList<TransferReportRow> Rows);

// R-11 المشتريات والموردون (finance only).
public record PurchaseSupplierRow(Guid SupplierId, string SupplierName, string Currency, int Invoices, decimal OrderedAmount, decimal ReceivedAmount,
    decimal AmountUsd, decimal PendingShortageQuantity, decimal BalanceDue);
public record PurchaseReportDto(DateTime FromUtc, DateTime ToUtc, DateTime GeneratedAtUtc, IReadOnlyList<PurchaseSupplierRow> Rows, decimal TotalUsd);
public record SupplierStatementRow(DateOnly Day, string Kind, string Document, decimal Debit, decimal Credit, decimal Balance);
public record SupplierStatementDto(Guid SupplierId, string SupplierName, string Currency, DateTime FromUtc, DateTime ToUtc,
    decimal Opening, decimal Debits, decimal Credits, decimal Closing, IReadOnlyList<SupplierStatementRow> Rows);

// R-12 المصروفات.
public record ExpenseReportRow(string Month, string? BranchName, string Category, string Source, int Count, decimal AmountSdg);
public record ExpenseReportDto(DateTime FromUtc, DateTime ToUtc, DateTime GeneratedAtUtc, bool CanViewFinancials, decimal BranchExpensesSdg,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? OwnerExpensesSdg,
    IReadOnlyList<ExpenseReportRow> Rows);

// R-14 التالف والعجز والخسائر: value at baseline, cost for finance, and who bears it under the approved rules.
public record LossReportRow(DateTime OccurredAtUtc, string Kind, string? BranchName, string ProductName, decimal Quantity, decimal BaselineSdg,
    string BorneBy, string? Reference,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CostUsd);
public record LossSummaryRow(string Kind, string BorneBy, int Count, decimal Quantity, decimal BaselineSdg,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CostUsd);
public record LossReportDto(DateTime FromUtc, DateTime ToUtc, DateTime GeneratedAtUtc, bool CanViewFinancials,
    IReadOnlyList<LossSummaryRow> Summary, IReadOnlyList<LossReportRow> Rows);

// Choices for the item card: locations the caller may open and active products.
public record ItemCardChoicesDto(IReadOnlyList<ReportChoice> Locations, IReadOnlyList<ReportProductChoice> Products);
