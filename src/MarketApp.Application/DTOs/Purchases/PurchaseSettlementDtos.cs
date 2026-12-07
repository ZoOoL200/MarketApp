using System.ComponentModel.DataAnnotations;

namespace MarketApp.Application.DTOs.Purchases;

public sealed class CreatePurchaseCorrectionDto
{
    public Guid ClientCorrectionId { get; set; }
    [Required, StringLength(1000, MinimumLength = 3)] public string Reason { get; set; } = "";
    [Required, MinLength(1), MaxLength(200)] public List<PurchaseCorrectionLineRequest> Lines { get; set; } = [];
}
public sealed class PurchaseCorrectionLineRequest
{
    public Guid PurchaseInvoiceLineId { get; set; }
    // The correct unit price in the invoice currency, as the supplier should have billed it.
    [Range(typeof(decimal), "0.0001", "1000000000")] public decimal NewUnitPrice { get; set; }
}
public record PurchaseCorrectionLineDto(Guid PurchaseInvoiceLineId, decimal Quantity, decimal OldUnitPrice, decimal NewUnitPrice,
    decimal OldUnitCostUsd, decimal NewUnitCostUsd, decimal QuantityStillInStock, decimal StockValueChangeUsd, decimal OwnerAdjustmentUsd);
public record PurchaseCorrectionDto(Guid Id, string Number, Guid ClientCorrectionId, Guid PurchaseInvoiceId,
    string Reason, decimal TotalChange, decimal OwnerAdjustmentUsd, Guid CreatedByUserId, DateTime CreatedAtUtc,
    IReadOnlyList<PurchaseCorrectionLineDto> Lines);

public sealed class CreateSupplierPaymentDto
{
    public Guid ClientPaymentId { get; set; }
    [Required, RegularExpression("^[A-Z]{3}$")] public string Currency { get; set; } = "USD";
    [Range(typeof(decimal), "0.0001", "1000000000000")] public decimal Amount { get; set; }
    public DateOnly PaidOn { get; set; }
    [StringLength(150)] public string? Reference { get; set; }
    [Required, StringLength(1000, MinimumLength = 3)] public string Note { get; set; } = "";
}
public sealed class VoidSupplierPaymentDto
{
    [Required, StringLength(1000, MinimumLength = 3)] public string Reason { get; set; } = "";
}
public record SupplierPaymentDto(Guid Id, Guid ClientPaymentId, Guid SupplierId, string Currency, decimal Amount, DateOnly PaidOn,
    string? Reference, string Note, Guid CreatedByUserId, DateTime CreatedAtUtc, DateTime? VoidedAtUtc, string? VoidReason);
// BR-PUR-09: one balance per invoice currency. Positive = the company owes the supplier.
public record SupplierCurrencyBalanceDto(string Currency, decimal ReceivedInvoices, decimal Corrections, decimal Payments)
{
    public decimal Balance => ReceivedInvoices + Corrections - Payments;
}
public record SupplierBalanceDto(Guid SupplierId, string SupplierName, IReadOnlyList<SupplierCurrencyBalanceDto> Currencies);
