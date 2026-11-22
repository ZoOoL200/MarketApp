using System.ComponentModel.DataAnnotations;
namespace MarketApp.Application.DTOs.Purchases;
public sealed class PurchaseCostQuery
{
    [Range(1,1000000)] public int PageNumber { get; set; } = 1;
    [Range(1,100)] public int PageSize { get; set; } = 25;
    [StringLength(100)] public string? Search { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public bool PendingOnly { get; set; }
}
public sealed class ApprovePurchaseCurrencyDto
{
    public Guid ClientOperationId { get; set; }
    public decimal SdgPerUsd { get; set; }
    [Required,StringLength(1000,MinimumLength=3)] public string Reason { get; set; } = "";
}
public sealed record PurchaseCostSummary(Guid Id,string Number,string SupplierName,DateOnly InvoiceDate,
    string Status,string CurrencyStatus,decimal? TotalSdg,decimal? TotalUsd);
public sealed record PurchaseCostLine(Guid Id,int LineNumber,Guid ProductId,string ProductName,
    decimal Quantity,decimal? UnitCostSdg,decimal? UnitCostUsd);
public sealed record PurchaseCostDetails(PurchaseCostSummary Invoice,decimal? SdgPerUsd,
    string? RateSource,Guid? ExchangeRateId,DateTime? CapturedAtUtc,Guid? ApprovedByUserId,
    string? Reason,Guid? ClientOperationId,IReadOnlyList<PurchaseCostLine> Lines);
