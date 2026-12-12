namespace MarketApp.Domain.Entity.Purchasing;

// One delivery counted into stock for a purchase invoice. An invoice may have several when the supplier sends a shortage later.
public class PurchaseReceipt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    // Readable reference, e.g. GR-20261212-0001; Id stays the internal key.
    public string Number { get; set; } = string.Empty;
    public Guid ClientReceiptId { get; set; }
    public string RequestHash { get; set; } = string.Empty;
    public Guid PurchaseInvoiceId { get; set; }
    public PurchaseInvoice PurchaseInvoice { get; set; } = null!;
    public Guid ReceivedByUserId { get; set; }
    public DateTime ReceivedAtUtc { get; set; } = DateTime.UtcNow;
    public ICollection<PurchaseReceiptLine> Lines { get; set; } = new List<PurchaseReceiptLine>();
}

public class PurchaseReceiptLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PurchaseReceiptId { get; set; }
    public Guid PurchaseInvoiceLineId { get; set; }
    public decimal Quantity { get; set; }
}
