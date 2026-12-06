using System.ComponentModel.DataAnnotations;
namespace MarketApp.Application.DTOs.Pricing;
public sealed class ApproveExchangeRateDto
{
    public Guid ClientOperationId { get; set; }
    [Range(typeof(decimal),"0.000001","1000000000")]
    public decimal SdgPerUsd { get; set; }
    [Range(0,int.MaxValue)] public int ExpectedVersion { get; set; }
    [Required,StringLength(1000,MinimumLength=3)] public string Reason { get; set; } = "";
}
public record ExchangeRateDto(Guid Id,Guid ClientOperationId,int Version,decimal SdgPerUsd,
    DateTime ApprovedAtUtc,Guid ApprovedByUserId,string ApprovedByName,string Reason);
public record CurrentExchangeRateDto(int Version,ExchangeRateDto? Rate,bool ProductPricingConnected=false);
public record ExchangeRateOperationDto(ExchangeRateDto? Rate);
