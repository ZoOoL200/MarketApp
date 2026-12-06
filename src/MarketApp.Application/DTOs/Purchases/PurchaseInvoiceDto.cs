namespace MarketApp.Application.DTOs.Purchases;

public record PurchaseInvoiceLineDto(
    Guid Id,
    int LineNumber,
    Guid ProductId,
    decimal Quantity,
    decimal? UnitCost,
    decimal? LineAmount)
{
    // UnitCost and LineAmount are in the invoice currency; these are their USD equivalents.
    public decimal? UnitCostUsd { get; init; }
    public decimal? LineAmountUsd { get; init; }
    public string? ProductName { get; init; }

    public string? ProductSku { get; init; }
}

public record PurchaseInvoiceDto(
    Guid Id,
    string Number,
    string? SupplierInvoiceNumber,
    Guid SupplierId,
    Guid InventoryLocationId,
    DateOnly InvoiceDate,
    string Status,
    string? Notes,
    DateTime CreatedAtUtc,
    DateTime? PostedAtUtc,
    decimal? TotalAmount,
    IReadOnlyList<PurchaseInvoiceLineDto> Lines)
{
    public bool? FinanceApproved { get; init; }
    public string? FinanceReviewReason { get; init; }
    public string Currency { get; init; } = "USD";
    public decimal? CurrencyPerUsd { get; init; }
    public decimal? TotalUsd { get; init; }
    public DateTime? ReceivedAtUtc { get; init; }
    public Guid? ReceivedByUserId { get; init; }
    public string? SupplierName { get; init; }

    public string? InventoryLocationName { get; init; }
}