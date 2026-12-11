using MarketApp.Domain.Entity.Main;
using MarketApp.Domain.Enums;

namespace MarketApp.Domain.Entity.Purchasing;

public class PurchaseInvoice
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Number { get; set; } = string.Empty;

    public string? SupplierInvoiceNumber { get; set; }

    public Guid SupplierId { get; set; }

    // Navigation property to the Supplier entity
    public Supplier Supplier { get; set; } = null!;

    public Guid InventoryLocationId { get; set; }

    // Navigation property to the InventoryLocation entity
    public InventoryLocation InventoryLocation { get; set; } = null!;

    public DateOnly InvoiceDate { get; set; }

    public PurchaseInvoiceStatus Status { get; set; }
        = PurchaseInvoiceStatus.Draft;

    public string? Notes { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? ReceivedAtUtc { get; set; }
    public Guid? ReceivedByUserId { get; set; }
    public DateTime? PostedAtUtc { get; set; }

    public bool? FinanceApproved { get; set; }
    public Guid? FinanceReviewerId { get; set; }
    public DateTime? FinanceReviewedAtUtc { get; set; }
    public string? FinanceReviewReason { get; set; }

    // BR-FIN-02: one rate per invoice, stored with the original amounts.
    public string Currency { get; set; } = PurchaseCurrency.Usd;

    // Units of the invoice currency that equal 1 USD (1 for USD invoices).
    public decimal CurrencyPerUsd { get; set; } = 1m;
    // Set when finance closes the lines the supplier will not send; the invoice then counts only what arrived.
    public DateTime? ShortageClosedAtUtc { get; set; }
    public Guid? ShortageClosedByUserId { get; set; }
    public string? ShortageCloseReason { get; set; }
    // Approved 2026-12-11: «مدفوعة كاملة» (default) or «لم تُدفع كاملة» with the amount paid at purchase, in the invoice
    // currency. When the invoice is posted the paid amount becomes a supplier payment; the rest stays on the supplier balance.
    public bool PaidInFull { get; set; } = true;
    public decimal PaidUpfrontAmount { get; set; }
    public Guid? UpfrontPaymentId { get; set; }
    public uint Version { get; set; }

    // Navigation property to the collection of PurchaseInvoiceLine entities
    public ICollection<PurchaseInvoiceLine> Lines { get; set; }
        = new List<PurchaseInvoiceLine>();
}