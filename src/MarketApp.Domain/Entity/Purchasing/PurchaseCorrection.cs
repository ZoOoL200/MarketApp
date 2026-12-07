namespace MarketApp.Domain.Entity.Purchasing;

// BR-PUR-07: finance corrects a received invoice with a document; the original lines stay as they were.
// BR-PUR-11: the cost change moves the average of what is still in the receiving location; the part
// already distributed or sold becomes an owner adjustment in the month of the correction.
public sealed class PurchaseCorrection
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public Guid ClientCorrectionId { get; set; }
    public string RequestHash { get; set; } = "";
    public Guid PurchaseInvoiceId { get; set; }
    public PurchaseInvoice PurchaseInvoice { get; set; } = null!;
    public string Reason { get; set; } = "";
    // Change of the invoice total in the invoice currency; it moves the supplier balance (BR-PUR-09).
    public decimal TotalChange { get; set; }
    public decimal OwnerAdjustmentUsd { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public ICollection<PurchaseCorrectionLine> Lines { get; set; } = new List<PurchaseCorrectionLine>();
}

public sealed class PurchaseCorrectionLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PurchaseCorrectionId { get; set; }
    public PurchaseCorrection PurchaseCorrection { get; set; } = null!;
    public Guid PurchaseInvoiceLineId { get; set; }
    public decimal Quantity { get; set; }
    public decimal OldUnitPrice { get; set; }
    public decimal NewUnitPrice { get; set; }
    public decimal OldUnitCostUsd { get; set; }
    public decimal NewUnitCostUsd { get; set; }
    // Units of this line taken as still in the receiving location: its share of min(invoice quantity, stock there).
    public decimal QuantityStillInStock { get; set; }
    public decimal StockValueChangeUsd { get; set; }
    public decimal OwnerAdjustmentUsd { get; set; }
}

// BR-PUR-09: money finance paid a supplier, in the currency of his invoices.
public sealed class SupplierPayment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientPaymentId { get; set; }
    public string RequestHash { get; set; } = "";
    public Guid SupplierId { get; set; }
    public string Currency { get; set; } = PurchaseCurrency.Usd;
    public decimal Amount { get; set; }
    public DateOnly PaidOn { get; set; }
    public string? Reference { get; set; }
    public string Note { get; set; } = "";
    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? VoidedByUserId { get; set; }
    public DateTime? VoidedAtUtc { get; set; }
    public string? VoidReason { get; set; }
}
