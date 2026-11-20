namespace MarketApp.Domain.Entity.Pricing;
// Immutable receipt: one key identifies one actor and exact request.
public sealed class BulkPriceChange
{
    public Guid Id { get; set; }
    public Guid AppliedByUserId { get; set; }
    public DateTime AppliedAtUtc { get; set; }
    public Guid ExchangeRateId { get; set; }
    public string RequestHash { get; set; } = "";
    public string PreviewHash { get; set; } = "";
    public int MatchedCount { get; set; }
    public int ChangedCount { get; set; }
    public string Reason { get; set; } = "";
    public string ResultJson { get; set; } = "";
}
