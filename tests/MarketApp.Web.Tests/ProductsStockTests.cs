using MarketApp.Web.Components.Layout;
using MarketApp.Web.Components.Pages;
using Microsoft.AspNetCore.Components;

namespace MarketApp.Web.Tests;

public sealed partial class PortalWebTests
{
    private static readonly Guid Central = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid BahriShop = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid SouqShop = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly Guid Charger = Guid.Parse("88888888-8888-8888-8888-888888888888");
    private static readonly Guid Camera = Guid.Parse("99999999-9999-9999-9999-999999999999");

    private static object StockApi(HttpRequestMessage r)
    {
        var path = r.RequestUri!.AbsolutePath;
        var now = DateTime.UtcNow;
        return path switch
        {
            "/api/stock/matrix" => new
            {
                locations = new object[] { new { id = Central, name = "المخزن المركزي" }, new { id = BahriShop, name = "رف البيع", branchId = Bahri, branchName = "بحري" }, new { id = SouqShop, name = "رف البيع", branchId = Souq, branchName = "السوق العربي" } },
                rows = new
                {
                    items = new object[]
                    {
                        new { productId = Charger, productName = "شاحن USB مزدوج", sku = "CH-USB-2P", quantities = new Dictionary<Guid, decimal> { [Central] = 80, [BahriShop] = 3 }, total = 83m },
                        new { productId = Camera, productName = "كاميرا داش أمامية", sku = "CM-DSH-01", quantities = new Dictionary<Guid, decimal> { [Central] = 10, [BahriShop] = 12, [SouqShop] = 2 }, total = 24m }
                    },
                    totalCount = 2, pageNumber = 1, pageSize = 50
                },
                lowCount = 2, outCount = 1
            },
            "/api/stock-transfers" => Paged(
                new { id = Guid.NewGuid(), number = "TR-24-0087", sourceLocationId = Central, destinationLocationId = BahriShop, sourceLocationName = "المخزن المركزي", destinationLocationName = "فرع بحري",
                    status = "InTransit", createdAtUtc = now.AddHours(-2), shippedAtUtc = now.AddHours(-1),
                    lines = new[] { new { id = Guid.NewGuid(), lineNumber = 1, productId = Charger, quantity = 20m }, new { id = Guid.NewGuid(), lineNumber = 2, productId = Camera, quantity = 6m } } },
                new { id = Guid.NewGuid(), number = "TR-24-0081", sourceLocationId = Central, destinationLocationId = SouqShop, sourceLocationName = "المخزن المركزي", destinationLocationName = "فرع السوق العربي",
                    status = "Received", createdAtUtc = now.AddDays(-5), shippedAtUtc = now.AddDays(-5), receivedAtUtc = now.AddDays(-4),
                    lines = new[] { new { id = Guid.NewGuid(), lineNumber = 1, productId = Charger, quantity = 10m, shortQuantity = 2m, damagedQuantity = 0m } } }),
            _ when path == $"/api/products/{Charger}" => new { id = Charger, name = "شاحن USB مزدوج", sku = "CH-USB-2P" },
            _ when path == $"/api/products/{Camera}" => new { id = Camera, name = "كاميرا داش أمامية", sku = "CM-DSH-01" },
            "/api/finance/branch-choices" => OwnerApi(new HttpRequestMessage(HttpMethod.Get, "http://api/api/branches")),
            "/api/finance/usd-pricing/status" => new { isActive = true },
            _ when path == $"/api/finance/usd-pricing/board/{Bahri}" => new object[]
            {
                new { productId = Charger, productName = "شاحن USB مزدوج", sku = "CH-USB-2P", priceId = Guid.NewGuid(), revision = 3, baselineSdg = 2900m, minimumSdg = 3000m,
                    baselineUsd = 1.18m, minimumUsd = 1.22m, updatedAtUtc = now.AddDays(-6), costUsd = 1.10m, costFromCentral = false, branchStock = 3m, totalStock = 83m },
                new { productId = Camera, productName = "كاميرا داش أمامية", sku = "CM-DSH-01", revision = 0, costUsd = 14.5m, costFromCentral = true, branchStock = 0m, totalStock = 24m }
            },
            _ => OwnerApi(r)
        };
    }

    [Fact]
    public async Task Stock_overview_shows_every_location_and_marks_low_and_empty_branches()
    {
        using var stub = new ApiStub { Respond = StockApi };
        var html = await RenderScope<StockOverview>(stub, Owner);
        Assert.Contains("المخزن المركزي", html);
        Assert.Contains("السوق العربي", html);
        Assert.Contains("كمية قليلة في فرع · 2", html);
        Assert.Contains("نفدت في فرع · 1", html);
        Assert.Contains("wa-warn-text wa-strong\">3<", html);   // 3 at Bahri: low
        Assert.Contains("نفدت</td>", html);                    // no chargers at Souq
        Assert.Contains("83", html);
        Write(await RenderScope<MainLayout>(stub, Owner, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<StockOverview>(0); b.CloseComponent(); }) } }, uri: "/stock"), "stock");
    }

    [Fact]
    public async Task Distribution_lists_shipments_and_details_the_first_with_counts()
    {
        using var stub = new ApiStub { Respond = StockApi };
        var html = await RenderScope<StockTransfers>(stub, Owner);
        Assert.Contains("TR-24-0087", html);
        Assert.Contains("في الطريق", html);
        Assert.Contains("استُلمت بفرق", html);
        Assert.Contains("لم يُعدّ بعد", html);
        Assert.Contains("كاميرا داش أمامية", html);
        Assert.Contains("فتح الشحنة والإجراءات", html);
        Write(await RenderScope<MainLayout>(stub, Owner, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<StockTransfers>(0); b.CloseComponent(); }) } }, uri: "/stock-transfers"), "transfers");
    }

    [Fact]
    public async Task Price_board_shows_branch_prices_cost_and_owner_margin()
    {
        using var stub = new ApiStub { Respond = StockApi };
        var html = await RenderScope<PriceBoard>(stub, Owner);
        Assert.Contains("3,000 ج.س", html);
        Assert.Contains("$1.10", html);
        Assert.Contains("≈ 2,695 ج.س", html);                 // 1.10 × 2,450
        Assert.Contains("$0.08", html);                        // 1.18 − 1.10 in USD
        Assert.Contains("≈ 196 ج.س · 7%", html);              // 0.08 × 2,450; 0.08 ÷ 1.18
        Assert.Contains("غير مسعّر", html);
        Assert.Contains("المركزي", html);
        Assert.Contains(">تسعير<", html);
        Write(await RenderScope<MainLayout>(stub, Owner, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<PriceBoard>(0); b.CloseComponent(); }) } }, uri: "/price-board"), "products");
    }
}
