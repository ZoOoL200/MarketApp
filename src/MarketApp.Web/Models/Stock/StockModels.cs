namespace MarketApp.Web.Models.Stock;

public sealed record StockBalanceItem(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string Sku,
    Guid InventoryLocationId,
    string InventoryLocationName,
    string InventoryLocationCode,
    decimal Quantity);

public sealed record StockBalancePage(
    IReadOnlyList<StockBalanceItem> Items,
    int TotalCount,
    int PageNumber,
    int PageSize)
{
    public int TotalPages =>
        PageSize > 0
            ? (int)Math.Ceiling(TotalCount / (double)PageSize)
            : 0;
}