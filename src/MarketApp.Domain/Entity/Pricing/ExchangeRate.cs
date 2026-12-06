namespace MarketApp.Domain.Entity.Pricing;

// Append-only approvals: 1 USD = SdgPerUsd SDG.
public sealed class ExchangeRate
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientOperationId { get; set; }
    public string RequestHash { get; set; } = "";
    public int Version { get; set; }
    public decimal SdgPerUsd { get; set; }
    public DateTime ApprovedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid ApprovedByUserId { get; set; }
    public string ApprovedByName { get; set; } = "";
    public string Reason { get; set; } = "";
}

// One concurrency anchor serializes approvals, including the first one.
public sealed class ExchangeRateState
{
    public int Id { get; set; } = 1;
    public Guid? CurrentRateId { get; set; }
    public int Version { get; set; }
}
