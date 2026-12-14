using MarketApp.Application.DTOs.Sales;

namespace MarketApp.Cashier.Core.Sales;

/// <summary>A product as the register sells it: catalog data plus stock at the branch's single store (Ahmed 2026-12-06: one store per branch for now).</summary>
public sealed record SellableProduct(Guid Id, string Name, string Sku, decimal? MinimumPrice, int PriceRevision,
    decimal Available, string? Category = null, Guid? PhotoId = null, string? PhotoHash = null)
{
    /// <summary>The display photo is the first ready photo (the API already orders them by SortOrder, then Id).</summary>
    public static SellableProduct From(CatalogProductDto product, decimal available)
    {
        var photo = product.Photos?.FirstOrDefault();
        return new(product.Id, product.Name, product.Sku, product.MinimumSellingPrice, product.PriceRevision, available, product.CategoryName,
            photo?.Id, photo?.ContentHash);
    }

    /// <summary>A product with no approved minimum price cannot be sold (BR: pricing set by finance).</summary>
    public bool CanSell => MinimumPrice is > 0 && Available > 0;
}

public sealed class CartLine(SellableProduct product)
{
    public SellableProduct Product { get; private set; } = product;
    public decimal Quantity { get; internal set; } = 1;
    /// <summary>Empty until the seller types it (Ahmed 2026-12-06: price field starts empty).</summary>
    public decimal? UnitPrice { get; internal set; }
    public decimal Total => Quantity * (UnitPrice ?? 0);

    public string? QuantityProblem =>
        Quantity <= 0 ? "اكتب كمية أكبر من صفر"
        : decimal.Round(Quantity, 3) != Quantity ? "الكمية تقبل 3 خانات عشرية فقط"
        : Quantity > Product.Available ? $"المتاح في الفرع {Fmt.Qty(Product.Available)} فقط"
        : null;

    public string? PriceProblem =>
        UnitPrice is null ? null
        : Product.MinimumPrice is not decimal floor ? "لا يوجد سعر معتمد لهذا الصنف"
        : UnitPrice < floor ? $"لا يمكن البيع بأقل من {Fmt.Money(floor)} ج.س"
        : null;

    public bool PriceMissing => UnitPrice is null;
    public bool IsValid => QuantityProblem is null && PriceProblem is null && !PriceMissing;
    public string? Problem => QuantityProblem ?? PriceProblem ?? (PriceMissing ? "اكتب سعر الوحدة" : null);

    internal void Refresh(SellableProduct current) => Product = current;
}

public sealed class Cart
{
    private readonly List<CartLine> lines = [];
    public IReadOnlyList<CartLine> Lines => lines;
    public decimal Total => lines.Where(l => l.IsValid).Sum(l => l.Total);
    public bool IsEmpty => lines.Count == 0;
    public bool IsValid => lines.Count > 0 && lines.All(l => l.IsValid);

    /// <summary>Adds one piece; scanning the same product again increases its quantity.</summary>
    public CartLine Add(SellableProduct product)
    {
        if (!product.CanSell) throw new InvalidOperationException(product.MinimumPrice is > 0 ? "الصنف غير متوفر في المخزن." : "لا يوجد سعر معتمد لهذا الصنف.");
        var line = lines.FirstOrDefault(l => l.Product.Id == product.Id);
        if (line is null) lines.Add(line = new CartLine(product));
        else line.Quantity++;
        return line;
    }

    /// <summary>Any value is kept so the line can show its error (zero, too many decimals, over stock).</summary>
    public void SetQuantity(CartLine line, decimal quantity) => line.Quantity = quantity;

    public void SetPrice(CartLine line, decimal? price) => line.UnitPrice = price is < 0 ? null : price;
    public void Remove(CartLine line) => lines.Remove(line);
    /// <summary>Puts back a parked line.</summary>
    public void Restore(CartLine line) { if (!lines.Contains(line)) lines.Add(line); }
    public void Clear() => lines.Clear();

    /// <summary>Applies fresh catalog data (price revision, minimum, stock) after a refresh.</summary>
    public void Refresh(IReadOnlyDictionary<Guid, SellableProduct> catalog)
    {
        foreach (var line in lines.ToList())
            if (catalog.TryGetValue(line.Product.Id, out var current)) line.Refresh(current);
            else lines.Remove(line);
    }

    public CreateSaleDto ToSale(Guid inventoryLocationId, SalePaymentDto payment, Guid? clientSaleId = null)
    {
        if (!IsValid) throw new InvalidOperationException(lines.Select(l => l.Problem).FirstOrDefault(p => p != null) ?? "الفاتورة فارغة.");
        return new CreateSaleDto
        {
            ClientSaleId = clientSaleId ?? Guid.NewGuid(),
            InventoryLocationId = inventoryLocationId,
            Payment = payment,
            Lines = lines.Select(l => new CreateSaleLineDto
            {
                ProductId = l.Product.Id, Quantity = l.Quantity, SellingUnitPrice = l.UnitPrice!.Value,
                PriceRevision = l.Product.PriceRevision, SourceLocationId = inventoryLocationId
            }).ToList()
        };
    }
}
