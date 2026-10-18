namespace MarketApp.Web.Models.Products;

public sealed record ProductPhotoItem(
    Guid Id,
    int SortOrder);

public sealed record ProductItem(
    Guid Id,
    string Name,
    string Sku,
    bool IsActive,
    Guid CategoryId,
    string CategoryName)
{
    public IReadOnlyList<ProductPhotoItem> Photos { get; init; } = [];
}

public sealed record ProductPage(
    IReadOnlyList<ProductItem> Items,
    int TotalCount,
    int PageNumber,
    int PageSize)
{
    public int TotalPages =>
        PageSize > 0
            ? (int)Math.Ceiling(TotalCount / (double)PageSize)
            : 0;
}

public sealed record ProductImageContent(
    byte[] Bytes,
    string ContentType);