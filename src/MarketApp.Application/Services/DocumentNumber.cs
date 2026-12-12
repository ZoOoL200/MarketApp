using System.Globalization;

namespace MarketApp.Application.Services;

/// <summary>
/// Readable document references, following the sales receipt numbers (KRT-20261212-0001) with a type prefix:
/// <c>{TYPE}-{yyyyMMdd}-{0001}</c> for central (owner) documents and <c>{TYPE}-{BRANCH}-{yyyyMMdd}-{0001}</c> for branch
/// documents. The day is the Sudan business day; the sequence restarts every day for each prefix and is handed out by
/// the server inside the saving transaction (see IUnitOfWork.NextDocumentNumberAsync). The GUID stays the internal key.
/// </summary>
public static class DocumentNumber
{
    public const string Purchase = "PO", Receipt = "GR", Transfer = "TR", Expense = "EX", Withdrawal = "WD",
        Closing = "DC", GoodsRequest = "RQ";

    public static string Prefix(string type, string? branchCode, DateTime atUtc)
    {
        var day = SaleReceiptNumber.BusinessDay(atUtc).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var code = branchCode?.Trim();
        return string.IsNullOrEmpty(code) ? $"{type}-{day}" : $"{type}-{code}-{day}";
    }

    public static string Format(string prefix, long sequence) =>
        prefix + "-" + sequence.ToString("D4", CultureInfo.InvariantCulture);
}
