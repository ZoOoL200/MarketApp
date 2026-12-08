using System.ComponentModel.DataAnnotations;
namespace MarketApp.Application.DTOs.Pricing;
public record UsdPriceRow(Guid Id,Guid BranchId,string BranchName,Guid ProductId,string ProductName,Guid CategoryId,string CategoryName,
    int Revision,decimal? BaselineSdg,decimal? MinimumSdg,decimal? BaselineUsd,decimal? MinimumUsd,decimal? ConvertedBaselineSdg,decimal? ConvertedMinimumSdg,string? Issue);
public record UsdActivationPreview(bool IsActive,Guid ExchangeRateId,decimal SdgPerUsd,string PreviewHash,IReadOnlyList<UsdPriceRow> Rows,bool CanActivate);
public sealed class ActivateUsdPricingDto
{
    public Guid ClientOperationId { get; set; }
    public Guid ExchangeRateId { get; set; }
    [Required,StringLength(64,MinimumLength=64)]public string PreviewHash { get; set; }="";
}
public record UsdActivationDto(Guid ClientOperationId,Guid ExchangeRateId,int ConvertedPrices,DateTime ActivatedAtUtc);
public record UsdActivationStatus(bool IsActive,UsdActivationDto? Activation);
public sealed class EditUsdPriceDto
{
    [Range(0,int.MaxValue)]public int ExpectedRevision { get; set; }
    public Guid ExchangeRateId { get; set; }
    [Range(typeof(decimal),"0","1000000000000000")]public decimal? BaselineUsd { get; set; }
    [Range(typeof(decimal),"0","1000000000000000")]public decimal? MinimumUsd { get; set; }
    [Required,StringLength(500,MinimumLength=3)]public string Reason { get; set; }="";
}
// Products and prices board of one branch (finance): its price, cost and stock side by side.
// CostUsd = the branch's moving average; when the branch holds none yet, the central store's (CostFromCentral).
public record PriceBoardRow(Guid ProductId, string ProductName, string Sku, Guid? PriceId, int Revision,
    decimal? BaselineSdg, decimal? MinimumSdg, decimal? BaselineUsd, decimal? MinimumUsd, DateTime? UpdatedAtUtc,
    decimal? CostUsd, bool CostFromCentral, decimal BranchStock, decimal TotalStock);
