using System.ComponentModel.DataAnnotations;
using MarketApp.Application.DTOs.Products;
using MarketApp.Domain.Enums;

namespace MarketApp.Application.DTOs.Sales;

public sealed class CreateSaleDto
{
    public Guid ClientSaleId { get; set; }
    public Guid InventoryLocationId { get; set; }
    [StringLength(1000)] public string? Notes { get; set; }
    [Required, MinLength(1), MaxLength(100)] public List<CreateSaleLineDto> Lines { get; set; } = [];
    // BR-FIN-07: required; the cashier screen defaults to Bankak with a quick switch to cash.
    [Required] public SalePaymentDto? Payment { get; set; }
}
public sealed class SalePaymentDto
{
    [Required] public PaymentMethod? Method { get; set; }
    // Mixed only: the cash part. Bankak takes the rest of the total.
    [Range(typeof(decimal), "0.01", "100000000000")] public decimal? CashAmount { get; set; }
    // Optional transfer reference (Ahmed 2026-12-07); allowed only when Bankak takes part.
    [StringLength(100)] public string? BankakReference { get; set; }
}
public sealed class CreateSaleLineDto
{
    // Keep hashes compatible with pending invoices from single-location clients.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid? SourceLocationId { get; set; }
    public Guid ProductId { get; set; }
    [Range(typeof(decimal), "0.001", "1000000")] public decimal Quantity { get; set; }
    [Range(typeof(decimal), "0", "1000000000")] public decimal SellingUnitPrice { get; set; }
    [Range(1, int.MaxValue)] public int PriceRevision { get; set; }
}
public sealed class PageQuery
{
    [Range(1, 1000000)] public int PageNumber { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 25;
    [StringLength(200)] public string? Search { get; set; }
}
// Seller-safe DTOs deliberately contain no baseline, gross profit or manager share.
public record SaleLineDto(Guid Id, Guid ProductId, string ProductName, string Sku,
    decimal Quantity, decimal SellingUnitPrice, decimal Total)
{
    public Guid SourceLocationId { get; init; }
    public string SourceLocationName { get; init; } = "";
    public bool BelowRecommendedPrice { get; init; }
    public decimal ReturnedQuantity { get; init; }
}
public record SaleDto(Guid Id, string Number, Guid ClientSaleId, Guid BranchId,
    Guid InventoryLocationId, Guid SoldByUserId, DateTime SoldAtUtc, DateTime CreatedAtUtc,
    string? Notes, decimal Total, IReadOnlyList<SaleLineDto> Lines)
{
    public bool IsOffline { get; init; }
    public Guid? ReconciledByUserId { get; init; }
    public DateTime? ReconciledAtUtc { get; init; }
    public PaymentMethod PaymentMethod { get; init; }
    public decimal CashAmount { get; init; }
    public decimal BankakAmount { get; init; }
    public string? BankakReference { get; init; }
    public Guid? DailyClosingId { get; init; }
    // Shown on receipts and reprints; empty when the account no longer exists.
    public string SoldByName { get; init; } = "";
}
public record RegisterSaleDto(string Number, DateTime SoldAtUtc, decimal Total, bool IsOffline);
public record PostedSaleDto(bool AlreadyProcessed, SaleDto Sale);
public record CatalogProductDto(Guid Id, string Name, string Sku,
    decimal? MinimumSellingPrice, int PriceRevision, IReadOnlyList<ProductPhotoDto> Photos)
{
    public decimal? SuggestedSellingPrice { get; init; }
    public string? CategoryName { get; init; }
}
public record CatalogStockDto(Guid ProductId, Guid InventoryLocationId, decimal Quantity);
/// <summary>Quantity of a product on its way to a branch location in shipped (in-transit) transfers.</summary>
public record CatalogIncomingDto(Guid ProductId, Guid InventoryLocationId, decimal Quantity);

public record CatalogLocationDto(Guid Id, string Name, string Code);
