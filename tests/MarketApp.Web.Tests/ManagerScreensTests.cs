using MarketApp.Web.Components.Layout;
using MarketApp.Web.Components.Pages;
using MarketApp.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace MarketApp.Web.Tests;

public sealed partial class PortalWebTests
{
    private static readonly string[] BranchManagerRoles = ["BranchManager"];
    private static readonly Guid Wiper = Guid.Parse("aaaaaaaa-0000-0000-0000-0000000000a1");

    private static object ManagerApi(HttpRequestMessage r)
    {
        var path = r.RequestUri!.AbsolutePath;
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(WaLocal(now));
        return path switch
        {
            "/api/auth/profile" => new { id = Manager, userName = "manager", fullName = "أحمد عثمان", email = "m@example.test", isActive = true, emailConfirmed = true, createdAtUtc = now, roles = BranchManagerRoles, branchIds = new[] { Bahri } },
            _ when path == $"/api/sales-reports/{Bahri}" => new { branchName = "بحري", from = today, through = today, days = new[] { new { day = today, salesCount = 38, grossSdg = 1_260_000m, returnsCount = 1, refundsSdg = 20_000m } } },
            _ when path == $"/api/branches/{Bahri}/daily-closings/preview" => new { branchId = Bahri, lastRecordAtUtc = now.AddMinutes(-15), salesCount = 38, cashSales = 830_000m, bankakSales = 430_000m, expectedCash = 600_000m, expectedBankak = 430_000m, cashFloat = 12_000m },
            _ when path == $"/api/branches/{Bahri}/withdrawals" => Paged(
                new { id = Guid.NewGuid(), number = "WD-120", branchId = Bahri, managerUserId = Manager, amount = 15_000m, paidFromDrawer = true, note = "مصاريف شخصية", requestedAtUtc = now.AddHours(-1), status = 1, isAdvance = false },
                new { id = Guid.NewGuid(), number = "WD-116", branchId = Bahri, managerUserId = Manager, amount = 40_000m, paidFromDrawer = false, note = "سفر", requestedAtUtc = now.AddDays(-1), status = 3, decisionNote = "الرصيد لا يكفي", decidedAtUtc = now.AddHours(-20), isAdvance = false }),
            _ when path == $"/api/branches/{Bahri}/goods-requests" => new[]
            {
                new { id = Guid.NewGuid(), number = "REQ-0017", branchId = Bahri, branchName = "بحري", status = "Fulfilled", createdByUserId = Manager, createdAtUtc = now.AddDays(-1).AddHours(-2), stockTransferId = Guid.NewGuid(),
                    lines = new[] { new { productId = Charger, productName = "شاحن USB مزدوج", quantity = 20m }, new { productId = Camera, productName = "كاميرا داش أمامية", quantity = 6m }, new { productId = Wiper, productName = "مساحات 22 بوصة", quantity = 24m } } }
            },
            _ when path == $"/api/branches/{Bahri}/daily-closings" => Paged(
                new { id = Guid.NewGuid(), number = "CL-BH-0512", clientClosingId = Guid.NewGuid(), branchId = Bahri, submittedByUserId = Manager, submittedAtUtc = now.AddHours(-11),
                    amounts = new { branchId = Bahri, lastRecordAtUtc = now.AddHours(-11), salesCount = 41, expectedCash = 700_000m, expectedBankak = 300_000m, cashFloat = 12_000m },
                    countedCash = 712_000m, cashDifference = 0m, status = 1 }),
            "/api/stock/matrix" => new
            {
                locations = new object[] { new { id = BahriShop, name = "رف البيع", branchId = Bahri, branchName = "بحري" } },
                rows = new
                {
                    items = new object[]
                    {
                        new { productId = Charger, productName = "شاحن USB مزدوج", sku = "CH-USB-2P", quantities = new Dictionary<Guid, decimal> { [BahriShop] = 3 }, total = 3m },
                        new { productId = Camera, productName = "كاميرا داش أمامية", sku = "CM-DSH-01", quantities = new Dictionary<Guid, decimal> { [BahriShop] = 0 }, total = 0m },
                        new { productId = Wiper, productName = "مساحات 22 بوصة", sku = "WP-22-HYB", quantities = new Dictionary<Guid, decimal> { [BahriShop] = 60 }, total = 60m },
                        new { productId = Guid.NewGuid(), productName = "صنف لم يصل الفرع", sku = "NEVER-01", quantities = new Dictionary<Guid, decimal>(), total = 0m }
                    },
                    totalCount = 4, pageNumber = 1, pageSize = 200
                },
                lowCount = 1, outCount = 1
            },
            "/api/stock-transfers" => Paged(
                new { id = Guid.NewGuid(), number = "TR-24-0087", sourceLocationId = Central, destinationLocationId = BahriShop, status = "InTransit", createdAtUtc = now.AddHours(-2), shippedAtUtc = now.AddHours(-1),
                    lines = new[] { new { id = Guid.NewGuid(), lineNumber = 1, productId = Charger, quantity = 20m }, new { id = Guid.NewGuid(), lineNumber = 2, productId = Wiper, quantity = 24m } } },
                new { id = Guid.NewGuid(), number = "TR-24-0090", sourceLocationId = Central, destinationLocationId = SouqShop, status = "InTransit", createdAtUtc = now, shippedAtUtc = now,
                    lines = new[] { new { id = Guid.NewGuid(), lineNumber = 1, productId = Camera, quantity = 5m } } }),
            _ when path == $"/api/branches/{Bahri}/catalog" => Paged(
                new { id = Charger, name = "شاحن USB مزدوج", sku = "CH-USB-2P", minimumSellingPrice = 3_000m, priceRevision = 2, photos = Array.Empty<object>() },
                new { id = Wiper, name = "مساحات 22 بوصة", sku = "WP-22-HYB", minimumSellingPrice = 4_000m, priceRevision = 1, photos = Array.Empty<object>() }),
            _ => OwnerApi(r)
        };
    }

    private static DateTime WaLocal(DateTime utc) => MarketApp.Web.Services.WaFormat.Local(utc);

    [Fact]
    public async Task Manager_home_shows_branch_kpis_requests_shipments_and_low_stock()
    {
        using var stub = new ApiStub { Respond = ManagerApi };
        var html = await RenderScope<ManagerDashboard>(stub, BranchManagerRoles);
        Assert.Contains("فرع بحري", html);
        Assert.Contains("1,240,000", html);                 // net of today: 1,260,000 − 20,000
        Assert.Contains("612,000", html);                   // drawer: expected 600,000 + float 12,000
        Assert.Contains("WD-120", html);
        Assert.Contains("TR-24-0087", html);
        Assert.DoesNotContain("TR-24-0090", html);          // another branch's shipment
        Assert.Contains("كاميرا داش أمامية", html);         // out at the branch
        Assert.DoesNotContain("صنف لم يصل الفرع", html);    // never carried: not "out"
        Assert.DoesNotContain("تعذر", html);
        Write(await RenderScope<MainLayout>(stub, BranchManagerRoles, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<ManagerDashboard>(0); b.CloseComponent(); }) } }, uri: "/"), "manager-home");
    }

    [Fact]
    public async Task My_requests_lists_withdrawals_goods_and_closings_with_the_owner_decision()
    {
        using var stub = new ApiStub { Respond = ManagerApi };
        var html = await RenderScope<MyRequests>(stub, BranchManagerRoles);
        Assert.Contains("WD-120", html);
        Assert.Contains("REQ-0017", html);
        Assert.Contains("CL-BH-0512", html);
        Assert.Contains("بانتظار المالك", html);
        Assert.Contains("مرفوض", html);
        Assert.Contains("شُحن", html);
        Assert.Contains("ينتظر قرار المالك", html);          // detail of the newest, still pending
        Write(await RenderScope<MainLayout>(stub, BranchManagerRoles, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<MyRequests>(0); b.CloseComponent(); }) } }, uri: "/my-requests"), "my-requests");
    }

    [Fact]
    public async Task Branch_stock_shows_minimum_price_incoming_and_status()
    {
        using var stub = new ApiStub { Respond = ManagerApi };
        var html = await RenderScope<BranchStock>(stub, BranchManagerRoles);
        Assert.Contains("3,000 ج.س", html);
        Assert.Contains("+ 20", html);
        Assert.Contains("كمية قليلة", html);
        Assert.Contains("نفدت", html);
        Assert.Contains("متوفر", html);
        Assert.DoesNotContain("صنف لم يصل الفرع", html);
        Write(await RenderScope<MainLayout>(stub, BranchManagerRoles, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<BranchStock>(0); b.CloseComponent(); }) } }, uri: "/branch-stock"), "branch-stock");
    }
}
