using MarketApp.Web.Components.Layout;
using MarketApp.Web.Components.Pages;
using MarketApp.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace MarketApp.Web.Tests;

public sealed partial class PortalWebTests
{
    private static readonly string[] KeeperRoles = ["WarehouseOperator"];

    private static object KeeperApi(HttpRequestMessage r)
    {
        var path = r.RequestUri!.AbsolutePath;
        var query = r.RequestUri.Query;
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now);
        return path switch
        {
            "/api/goods-requests" => new[]
            {
                new { id = Guid.NewGuid(), number = "REQ-0018", branchId = Souq, branchName = "السوق العربي", status = "Open", createdByUserId = Manager, createdAtUtc = now.AddHours(-2),
                    lines = new[] { new { productId = Charger, productName = "شاحن USB مزدوج", quantity = 12m } } }
            },
            "/api/purchase-invoices" when query.Contains("Status=Receivable") => Paged(
                new { id = Guid.NewGuid(), number = "PI-24-0030", supplierId = Cairo, supplierName = "شركة النيل للإكسسوارات", inventoryLocationId = Central, inventoryLocationName = "المخزن المركزي",
                    invoiceDate = today, status = "Posted", createdAtUtc = now,
                    lines = new object[]
                    {
                        new { id = Guid.NewGuid(), lineNumber = 1, productId = Charger, productName = "شاحن USB مزدوج", productSku = "CH-USB-2P", quantity = 100m, outstandingQuantity = 100m },
                        new { id = Guid.NewGuid(), lineNumber = 2, productId = Camera, productName = "كاميرا داش أمامية", productSku = "CM-DSH-01", quantity = 60m, outstandingQuantity = 60m }
                    } },
                new { id = Guid.NewGuid(), number = "PI-24-0027", supplierId = Cairo, supplierName = "شركة النيل للإكسسوارات", inventoryLocationId = Central, inventoryLocationName = "المخزن المركزي",
                    invoiceDate = today.AddDays(-4), status = "PartiallyReceived", createdAtUtc = now.AddDays(-4), receivedAtUtc = now.AddDays(-2),
                    lines = new object[]
                    {
                        new { id = Guid.NewGuid(), lineNumber = 1, productId = Camera, productName = "كاميرا داش أمامية", productSku = "CM-DSH-01", quantity = 40m, receivedQuantity = 32m, outstandingQuantity = 8m }
                    } }),
            "/api/purchase-invoices" => Paged(
                new { id = Guid.NewGuid(), number = "PI-24-0029", supplierId = Shenzhen, supplierName = "مؤسسة الريان", inventoryLocationId = Central, invoiceDate = today.AddDays(-10), status = "Received",
                    createdAtUtc = now.AddDays(-10), receivedAtUtc = now.AddDays(-9), lines = new object[] { new { id = Guid.NewGuid(), lineNumber = 1, productId = Charger, quantity = 12m, receivedQuantity = 12m } } }),
            "/api/stock/matrix" => new
            {
                locations = new object[] { new { id = Central, name = "المخزن المركزي" }, new { id = BahriShop, name = "رف البيع", branchId = Bahri, branchName = "بحري" } },
                rows = new
                {
                    items = new object[]
                    {
                        new { productId = Charger, productName = "شاحن USB مزدوج", sku = "CH-USB-2P", quantities = new Dictionary<Guid, decimal> { [Central] = 80, [BahriShop] = 3 }, total = 83m },
                        new { productId = Camera, productName = "كاميرا داش أمامية", sku = "CM-DSH-01", quantities = new Dictionary<Guid, decimal> { [Central] = 10, [BahriShop] = 5 }, total = 15m }
                    },
                    totalCount = 2, pageNumber = 1, pageSize = 200
                },
                lowCount = 1, outCount = 0
            },
            _ => StockApi(r)
        };
    }

    [Fact]
    public async Task Keeper_home_shows_requests_to_prepare_shipments_and_central_stock()
    {
        using var stub = new ApiStub { Respond = KeeperApi };
        var html = await RenderScope<KeeperDashboard>(stub, KeeperRoles);
        Assert.Contains("REQ-0018", html);
        Assert.Contains("goodsRequest=", html);
        Assert.Contains("TR-24-0087", html);                 // in transit from central
        Assert.Contains("90", html);                         // 80 + 10 units in central
        Assert.Contains("كاميرا داش أمامية", html);          // 10 in central: low (≤ 20)
        Assert.Contains("في الفروع 5", html);
        Assert.DoesNotContain("تعذر", html);
        Write(await RenderScope<MainLayout>(stub, KeeperRoles, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<KeeperDashboard>(0); b.CloseComponent(); }) } }, uri: "/"), "keeper-home");
    }

    [Fact]
    public async Task Purchase_receiving_asks_for_a_count_and_hides_prices()
    {
        using var stub = new ApiStub { Respond = KeeperApi };
        var html = await RenderScope<PurchaseReceiving>(stub, KeeperRoles);
        Assert.Contains("PI-24-0030", html);
        Assert.Contains("PI-24-0029", html);
        Assert.Contains("لم يُعدّ", html);
        Assert.Contains("املأ الفارغ بالمطلوب", html);
        Assert.Contains("اكتب الكمية التي وصلت لكل صنف", html);
        Assert.Contains("PI-24-0027", html);                 // short delivery still waiting for the supplier
        Assert.Contains("ناقص · بانتظار المورّد", html);
        Assert.Contains("8 وحدة متبقية", html);
        Assert.DoesNotContain("$", html);
        Write(await RenderScope<MainLayout>(stub, KeeperRoles, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<PurchaseReceiving>(0); b.CloseComponent(); }) } }, uri: "/purchase-receiving"), "purchase-receiving");

        // A short invoice asks only for what is still missing.
        using var partial = new ApiStub { Respond = r => r.RequestUri!.Query.Contains("Status=Receivable")
            ? Paged(((System.Collections.IEnumerable)((dynamic)KeeperApi(r)).items).Cast<object>().Skip(1).ToArray()) : KeeperApi(r) };
        html = await RenderScope<PurchaseReceiving>(partial, KeeperRoles);
        Assert.Contains("المتبقي", html);
        Assert.Contains("استُلم 32 من 40", html);
        Assert.Contains("عُدّ ما أرسله المورّد من الناقص فقط", html);
        Write(await RenderScope<MainLayout>(partial, KeeperRoles, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<PurchaseReceiving>(0); b.CloseComponent(); }) } }, uri: "/purchase-receiving"), "purchase-receiving-partial");
    }
}
