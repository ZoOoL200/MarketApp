using System.Globalization;

namespace MarketApp.Web.Models.StockTransfers;

public sealed record StockTransferLineItem(
    Guid Id,
    int LineNumber,
    Guid ProductId,
    decimal Quantity,
    decimal BaselineUnitPrice,
    decimal BaselineAmount);

public sealed record StockTransferItem(
    Guid Id,
    string Number,
    Guid SourceLocationId,
    Guid DestinationLocationId,
    string Status,
    string? Notes,
    DateTime CreatedAtUtc,
    DateTime? ShippedAtUtc,
    DateTime? ReceivedAtUtc,
    string? ReturnReason,
    DateTime? ReturnRequestedAtUtc,
    DateTime? ReturnedAtUtc,
    decimal TotalBaselineAmount,
    IReadOnlyList<StockTransferLineItem> Lines)
{
    public bool NoLocalValuation {get;init;}
    public string? WaitingFor {get;init;}
    public string? SourceLocationName {get;init;}
    public string? DestinationLocationName {get;init;}
}

public sealed record StockTransferPage(
    IReadOnlyList<StockTransferItem> Items,
    int TotalCount,
    int PageNumber,
    int PageSize)
{
    public int TotalPages =>
        PageSize > 0
            ? (int)Math.Ceiling(TotalCount / (double)PageSize)
            : 0;
}

public static class StockTransferDisplay
{
    public static string StatusText(string status) =>
        status switch
        {
            "Draft" => "مسودة",
            "InTransit" => "قيد النقل",
            "Received" => "تم الاستلام",
            "Cancelled" => "ملغي",
            "ReturnRequested" => "مطلوب إرجاعه",
            "Returned" => "أُعيد إلى المصدر",
            _ => "حالة غير معروفة"
        };

    public static string StatusClass(string status) =>
        status switch
        {
            "Draft" or "InTransit" or "ReturnRequested" =>
                "purchase-status-draft",

            "Received" or "Returned" =>
                "purchase-status-posted",

            _ => "purchase-status-unknown"
        };

    public static string CreatedAt(DateTime value) =>
        value.ToString(
            "yyyy-MM-dd HH:mm",
            CultureInfo.InvariantCulture);

    public static string Amount(decimal value) =>
        value.ToString(
            "#,0.00#####",
            CultureInfo.InvariantCulture);
}