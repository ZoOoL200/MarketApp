namespace MarketApp.Domain.Entity.Purchasing;

// Supplier invoice currencies (BR-FIN-02). Finance can add more later; inventory cost is always USD.
public sealed class PurchaseCurrency
{
    public const string Usd = "USD";

    // ISO 4217 code, e.g. USD, EGP, CNY.
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
