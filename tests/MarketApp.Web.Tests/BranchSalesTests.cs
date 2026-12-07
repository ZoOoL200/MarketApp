using MarketApp.Web.Components.Layout;
using MarketApp.Web.Components.Pages;
using MarketApp.Web.Services;
using Microsoft.AspNetCore.Components;

namespace MarketApp.Web.Tests;

public sealed partial class PortalWebTests
{
    private static readonly Guid Seller = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private static object Sale(string number, Guid seller, int method, decimal total, int minutesAgo, decimal returned = 0) => new
    {
        id = Guid.NewGuid(), number, clientSaleId = Guid.NewGuid(), branchId = Bahri, inventoryLocationId = Guid.NewGuid(),
        soldByUserId = seller, soldAtUtc = DateTime.UtcNow.AddMinutes(-minutesAgo), createdAtUtc = DateTime.UtcNow, total,
        paymentMethod = method, cashAmount = method == 1 ? total : method == 3 ? total / 2 : 0m, bankakAmount = method == 1 ? 0m : method == 3 ? total / 2 : total,
        bankakReference = method == 1 ? null : "BK-7781",
        lines = new[]
        {
            new { id = Guid.NewGuid(), productId = Guid.NewGuid(), productName = "شاحن USB مزدوج", sku = "CH-1", quantity = 2m, sellingUnitPrice = total / 4, total = total / 2, returnedQuantity = returned },
            new { id = Guid.NewGuid(), productId = Guid.NewGuid(), productName = "حامل جوال", sku = "HL-1", quantity = 1m, sellingUnitPrice = total / 2, total = total / 2, returnedQuantity = 0m }
        }
    };

    // Owner screens of batch 3 on top of the owner fixtures: two branches' sales, staff and drawers.
    private static object BranchApi(HttpRequestMessage r)
    {
        var path = r.RequestUri!.AbsolutePath;
        if (path == "/api/finance/branch-choices") return OwnerApi(new HttpRequestMessage(HttpMethod.Get, "http://api/api/branches"));
        if (path == $"/api/branches/{Bahri}/sales")
            return r.RequestUri.Query.Contains("payment=2")
                ? Paged(Sale("INV-24-00410", Manager, 2, 16000m, 30))
                : Paged(Sale("INV-24-00411", Seller, 1, 10500m, 5), Sale("INV-24-00410", Manager, 2, 16000m, 30), Sale("INV-24-00409", Seller, 3, 12000m, 50, returned: 1));
        if (path == $"/api/branches/{Souq}/sales")
            return r.RequestUri.Query.Contains("payment=2") ? Paged() : Paged(Sale("SQ-24-01208", Guid.NewGuid(), 1, 42000m, 10));
        if (path.EndsWith("/staff")) return new[] { new { id = Seller, fullName = "حامد يوسف", userName = "hamed" } };
        if (path == $"/api/branches/{Bahri}/daily-closings/preview")
            return new { branchId = Bahri, salesCount = 38, returnsCount = 0, expensesCount = 1, cashSales = 650000m, bankakSales = 590000m, cashRefunds = 0m, bankakRefunds = 0m,
                drawerExpenses = 38000m, drawerWithdrawals = 0m, cashFloat = 100000m, expectedCash = 612000m, expectedBankak = 590000m, heldCash = 4000m };
        if (path == $"/api/branches/{Bahri}/daily-closings")
            return Paged(new { id = Guid.NewGuid(), number = "CL-BH-0512", clientClosingId = Guid.NewGuid(), branchId = Bahri, submittedByUserId = Manager,
                submittedAtUtc = DateTime.UtcNow.AddHours(-12), amounts = new { branchId = Bahri }, countedCash = 0m, cashDifference = 0m, status = 1 });
        return OwnerApi(r);
    }

    [Fact]
    public async Task Sales_list_merges_branches_names_the_seller_and_sums_by_payment()
    {
        using var stub = new ApiStub { Respond = BranchApi };
        var html = await RenderScope<Sales>(stub, Owner);
        Assert.Contains("كل الفروع", html);
        Assert.Contains("SQ-24-01208", html);                   // the other branch is merged in
        Assert.True(html.IndexOf("INV-24-00411", StringComparison.Ordinal) < html.IndexOf("SQ-24-01208", StringComparison.Ordinal)); // newest first
        Assert.Contains("حامد يوسف", html);                     // seller from the staff list
        Assert.Contains("أحمد عثمان", html);                    // manager from the finance directory
        Assert.Contains("80,500 ج.س", html);                   // 10,500 + 16,000 + 12,000 + 42,000
        Assert.Contains("52,500 ج.س", html);                   // cash invoices: 10,500 + 42,000
        Assert.Contains("28,000 ج.س", html);                   // Bankak and mixed: 16,000 + 12,000
        Assert.Contains("مرتجع جزئي", html);
        Assert.Contains(stub.Requests, q => q.Path.StartsWith($"/api/finance/branch-managers"));
        Write(await RenderScope<MainLayout>(stub, Owner, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<Sales>(0); b.CloseComponent(); }) } }, uri: "/sales"), "sales");
    }

    [Fact]
    public async Task Sales_link_from_branch_monitoring_opens_on_that_branch()
    {
        using var stub = new ApiStub { Respond = BranchApi };
        var html = await RenderScope<Sales>(stub, Owner, uri: $"/sales?branch={Souq}");
        Assert.Contains("SQ-24-01208", html);
        Assert.DoesNotContain("INV-24-00411", html);
        Assert.DoesNotContain(stub.Requests, q => q.Path.StartsWith($"/api/branches/{Bahri}/sales"));
    }

    [Fact]
    public async Task Branch_monitor_shows_sales_drawer_connection_and_closing_per_branch()
    {
        using var stub = new ApiStub { Respond = BranchApi };
        var html = await RenderScope<BranchMonitor>(stub, Owner);
        Assert.Contains("فرع بحري", html);
        Assert.Contains("المدير: أحمد عثمان", html);
        Assert.Contains("1,240,000", html);
        Assert.Contains("716,000 ج.س", html);                  // 612,000 expected + 100,000 float + 4,000 held
        Assert.Contains("بانتظار اعتمادك", html);
        Assert.Contains("غير متصل منذ ساعة", html);
        Assert.Contains("فواتير لم تُرسل بعد", html);
        Assert.Contains($"/sales?branch={Bahri}", html);
        Assert.Contains("الموافقات · 2", html);                 // Bahri: a withdrawal and a closing
        Assert.Contains("الموافقات · 1", html);                 // Souq: a goods request
        Assert.DoesNotContain("تعذر", html);
        Write(await RenderScope<MainLayout>(stub, Owner, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<BranchMonitor>(0); b.CloseComponent(); }) } }, uri: "/branch-monitor"), "branches");
    }

    [Fact]
    public void Relative_time_reads_naturally()
    {
        var now = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal("منذ 5 دقائق", WaFormat.Ago(now.AddMinutes(-5), now));
        Assert.Equal("منذ ساعة", WaFormat.Ago(now.AddMinutes(-65), now));
        Assert.Equal("منذ ساعتين", WaFormat.Ago(now.AddHours(-2), now));
        Assert.Equal("منذ 15 ساعة", WaFormat.Ago(now.AddHours(-15), now));
        Assert.Equal("منذ 12 يوماً", WaFormat.Ago(now.AddDays(-12), now));
    }
}
