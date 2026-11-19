namespace MarketApp.Domain.Entity.Purchasing;
public enum PurchaseRateSource { CurrentApproved = 1, HistoricalManual = 2 }
// Immutable evidence, separate from today's exchange rate.
public sealed class PurchaseCurrencySnapshot
{
    public Guid Id { get; set; }
    public decimal SdgPerUsd { get; set; }
    public Guid? ExchangeRateId { get; set; }
    public PurchaseRateSource Source { get; set; }
    public DateTime CapturedAtUtc { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public string? Reason { get; set; }
    public Guid ClientOperationId { get; set; }
    public string? RequestHash { get; set; }
    public ICollection<PurchaseCurrencyLine> Lines { get; set; } = new List<PurchaseCurrencyLine>();
}
public sealed class PurchaseCurrencyLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PurchaseCurrencySnapshotId { get; set; }
    public Guid PurchaseInvoiceLineId { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCostSdg { get; set; }
    public decimal UnitCostUsd { get; set; }
}
