using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
namespace MarketApp.Application.DTOs.Finance;
public sealed class ProductReportQuery
{
    public DateTime FromUtc { get; set; }
    public DateTime ToUtc { get; set; }
    public Guid? BranchId { get; set; }
    public Guid? CategoryId { get; set; }
    public Guid? ProductId { get; set; }
    // R-04 (approved 2026-12-11): filter and group by seller and payment method.
    public Guid? SellerId { get; set; }
    public string? Payment { get; set; }
    [StringLength(100)] public string? Search { get; set; }
    public string GroupBy { get; set; } = "Product";
    public string Period { get; set; } = "Month";
    [Range(1, 1000000)] public int PageNumber { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 25;
}
public record ReportChoice(Guid Id, string Name);
public record ReportProductChoice(Guid Id, string Name, string Sku);
public record ProductReportOptions(bool CanViewFinancials, IReadOnlyList<ReportChoice> Branches, IReadOnlyList<ReportChoice> Categories)
{
    public IReadOnlyList<ReportChoice> Sellers { get; init; } = [];
}
public record ProductReportTotals(decimal SoldQuantity, decimal ReturnedQuantity, decimal RestockedQuantity,
    decimal SalesRevenueSdg, decimal RefundsSdg, decimal NetRevenueSdg, decimal NetBaselineSdg, decimal BranchGrossProfitSdg);
public record ProductReportFinancials(decimal? NetPurchaseCostSdg, decimal? OwnerBaseMarginSdg, int MissingCostEntries);
public record ProductReportRow(Guid Id, string Name, string? Sku, ProductReportTotals Totals, decimal? BranchExpensesSdg, decimal? BranchNetProfitSdg,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProductReportFinancials? Financials);
public record ProductReportPeriod(DateTime FromUtc, DateTime ToUtc, ProductReportTotals Totals,
    decimal? BranchExpensesSdg, decimal? BranchNetProfitSdg,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProductReportFinancials? Financials);
public record ProductReportDto(DateTime FromUtc, DateTime ToUtc, DateTime GeneratedAtUtc, string GroupBy, string Period,
    ProductReportTotals Totals, bool HasProductFilter, decimal? BranchExpensesSdg, decimal? BranchNetProfitSdg,
    IReadOnlyList<ProductReportRow> Rows, int TotalCount, int PageNumber, int PageSize,
    IReadOnlyList<ProductReportPeriod> Periods,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProductReportFinancials? Financials);
