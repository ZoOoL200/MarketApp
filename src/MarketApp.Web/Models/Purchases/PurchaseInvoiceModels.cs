using System.Globalization;

namespace MarketApp.Web.Models.Purchases;

public sealed record PurchaseInvoiceLineItem(
    Guid Id,
    int LineNumber,
    Guid ProductId,
    decimal Quantity,
    decimal? UnitCost,
    decimal? LineAmount)
{
    public decimal? EnteredUsd { get; init; }
    public string? ProductName { get; init; }

    public string? ProductSku { get; init; }
}

public sealed record PurchaseInvoiceItem(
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
    IReadOnlyList<PurchaseInvoiceLineItem> Lines)
{
    public bool? FinanceApproved { get; init; }
    public string? FinanceReviewReason { get; init; }
    public string CurrencyStatus { get; init; } = "LegacySdg";
    public DateTime? ReceivedAtUtc { get; init; }
    public Guid? ReceivedByUserId { get; init; }
    public string? SupplierName { get; init; }

    public string? InventoryLocationName { get; init; }
}

public sealed record PurchaseInvoicePage(
    IReadOnlyList<PurchaseInvoiceItem> Items,
    int TotalCount,
    int PageNumber,
    int PageSize)
{
    public int TotalPages =>
        PageSize > 0
            ? (int)Math.Ceiling(TotalCount / (double)PageSize)
            : 0;
}

public static class PurchaseInvoiceDisplay
{
    public static string StatusText(string status) => status switch
    {
        "Draft" => "مسودة",
        "Posted" => "مرحّلة بانتظار الاستلام",
        "PartiallyReceived" => "مستلمة جزئياً · بانتظار الناقص",
        "Received" => "مستلمة",
        _ => "حالة غير معروفة"
    };

    public static string StatusClass(string status) => status switch
    {
        "Draft" => "purchase-status-draft",
        "Posted" => "purchase-status-posted",
        "PartiallyReceived" => "purchase-status-posted",
        "Received" => "purchase-status-posted",
        _ => "purchase-status-unknown"
    };

    public static string Date(DateOnly value) =>
        value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string Utc(DateTime? value) =>
        value.HasValue
            ? value.Value.ToString(
                "yyyy-MM-dd HH:mm",
                CultureInfo.InvariantCulture)
            : "—";

    public static string Quantity(decimal value) =>
        value.ToString("#,0.00", CultureInfo.InvariantCulture);

    public static string UnitCost(decimal value) =>
        value.ToString("N2", CultureInfo.InvariantCulture);

    public static string Amount(decimal value) =>
        value.ToString("#,0.00", CultureInfo.InvariantCulture);

    public static string Text(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "غير مسجل" : value;
}