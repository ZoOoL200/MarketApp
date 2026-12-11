using System.ComponentModel.DataAnnotations;

namespace MarketApp.Application.DTOs.Purchases;

public class CreatePurchaseInvoiceDto : IValidatableObject
{
    // The supplier invoice currency (BR-FIN-02): a code from the purchase currency list.
    // SDG is refused so a local amount is never read as USD.
    [System.Text.Json.Serialization.JsonRequired, Required, RegularExpression("^(?!SDG$)[A-Z]{3}$")]
    public string InputCurrency { get; set; } = "USD";

    // Units of InputCurrency per 1 USD, one rate for the whole invoice.
    // Must be omitted or 1 for USD; required and positive for every other currency.
    [Range(typeof(decimal), "0.000001", "1000000")]
    public decimal? CurrencyPerUsd { get; set; }

    public Guid SupplierId { get; set; }

    // True (default): the supplier was paid in full. False: PaidAmount (invoice currency, may be 0) was paid now;
    // the rest stays on the supplier balance and is settled later with supplier payments.
    public bool PaidInFull { get; set; } = true;
    [Range(typeof(decimal), "0", "1000000000000")]
    public decimal? PaidAmount { get; set; }

    public Guid InventoryLocationId { get; set; }

    public DateOnly InvoiceDate { get; set; }

    [StringLength(100)]
    public string? SupplierInvoiceNumber { get; set; }

    [StringLength(1000)]
    public string? Notes { get; set; }

    [Required]
    [MinLength(1)]
    [MaxLength(200)]
    public List<CreatePurchaseInvoiceLineDto> Lines { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(
        ValidationContext validationContext)
    {
        if (SupplierId == Guid.Empty)
        {
            yield return new ValidationResult(
                "Supplier is required.",
                [nameof(SupplierId)]);
        }

        if (InventoryLocationId == Guid.Empty)
        {
            yield return new ValidationResult(
                "Inventory location is required.",
                [nameof(InventoryLocationId)]);
        }

        if (InvoiceDate == default ||
            InvoiceDate == DateOnly.MaxValue)
        {
            yield return new ValidationResult(
                "A valid invoice date is required.",
                [nameof(InvoiceDate)]);
        }

        if (InputCurrency == "USD" && CurrencyPerUsd is not null && CurrencyPerUsd != 1m)
        {
            yield return new ValidationResult(
                "A USD invoice uses a rate of 1.",
                [nameof(CurrencyPerUsd)]);
        }

        if (InputCurrency != "USD" && CurrencyPerUsd is null)
        {
            yield return new ValidationResult(
                "أدخل سعر صرف عملة الفاتورة مقابل الدولار.",
                [nameof(CurrencyPerUsd)]);
        }

        if (CurrencyPerUsd is decimal rate && decimal.Round(rate, 6) != rate)
        {
            yield return new ValidationResult(
                "Exchange rate supports at most 6 decimal places.",
                [nameof(CurrencyPerUsd)]);
        }

        if (Lines is not null && Lines.Any(line => line is null))
        {
            yield return new ValidationResult(
                "Invoice lines cannot contain null entries.",
                [nameof(Lines)]);
        }
    }
}

public class CreatePurchaseInvoiceLineDto : IValidatableObject
{
    public Guid ProductId { get; set; }

    [Range(typeof(decimal), "0.001", "1000000000")]
    public decimal Quantity { get; set; }

    // Unit price in the invoice currency (InputCurrency).
    [Range(typeof(decimal), "0", "1000000000")]
    public decimal UnitCost { get; set; }

    public IEnumerable<ValidationResult> Validate(
        ValidationContext validationContext)
    {
        if (ProductId == Guid.Empty)
        {
            yield return new ValidationResult(
                "Product is required.",
                [nameof(ProductId)]);
        }

        if (decimal.Round(Quantity, 3) != Quantity)
        {
            yield return new ValidationResult(
                "Quantity supports at most 3 decimal places.",
                [nameof(Quantity)]);
        }

        if (decimal.Round(UnitCost, 4) != UnitCost)
        {
            yield return new ValidationResult(
                "Unit cost supports at most 4 decimal places.",
                [nameof(UnitCost)]);
        }
    }
}