namespace MarketApp.Domain.Enums;

public enum PurchaseInvoiceStatus
{
    Draft = 1,
    Posted = 2,
    Received = 3,
    // Some lines are short; the rest is awaited from the supplier or closed by finance (Ahmed, 2026-12-08).
    PartiallyReceived = 4
}