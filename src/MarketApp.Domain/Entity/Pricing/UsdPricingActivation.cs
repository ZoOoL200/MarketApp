namespace MarketApp.Domain.Entity.Pricing;
public sealed class UsdPricingActivation
{
    public int Id { get; set; } = 1;
    public Guid ClientOperationId { get; set; }
    public string RequestHash { get; set; } = "";
    public string PreviewHash { get; set; } = "";
    public Guid ExchangeRateId { get; set; }
    public int ConvertedPrices { get; set; }
    public Guid ActivatedByUserId { get; set; }
    public DateTime ActivatedAtUtc { get; set; }
}
