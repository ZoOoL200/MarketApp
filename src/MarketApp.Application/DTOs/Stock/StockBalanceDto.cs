using MarketApp.Application.Common;
namespace MarketApp.Application.DTOs.Stock;

public record StockBalanceDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string Sku,
    Guid InventoryLocationId,
    string InventoryLocationName,
    string InventoryLocationCode,
    decimal Quantity);

public record PurchaseStockRow(Guid ProductId, string ProductName, decimal Quantity);

// Stock overview: one row per product, one column per stock location the caller can see.
public record StockMatrixLocation(Guid Id, string Name, Guid? BranchId, string? BranchName);
public record StockMatrixRow(Guid ProductId, string ProductName, string Sku, IReadOnlyDictionary<Guid, decimal> Quantities, decimal Total);
public record StockMatrixDto(IReadOnlyList<StockMatrixLocation> Locations, PagedResult<StockMatrixRow> Rows, int LowCount, int OutCount)
{
    // Shared with the cashier app: 5 or fewer units in a branch is "low".
    public const decimal LowStock = 5;
}
public sealed class StockMatrixQuery
{
    [System.ComponentModel.DataAnnotations.Range(1, 1000000)] public int PageNumber { get; set; } = 1;
    [System.ComponentModel.DataAnnotations.Range(1, 200)] public int PageSize { get; set; } = 50;
    [System.ComponentModel.DataAnnotations.StringLength(200)] public string? Search { get; set; }
    // all | low (some branch has 1..5) | out (some branch has none)
    [System.ComponentModel.DataAnnotations.RegularExpression("^(all|low|out)$")] public string Filter { get; set; } = "all";
}
