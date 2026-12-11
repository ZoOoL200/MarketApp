using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Branches;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Web.Components.Pages.Reports;
using MarketApp.Web.Services;
namespace MarketApp.Web.Tests;

// Reports catalog batch 2: pages only read and keep cost figures from branch managers.
public sealed partial class PortalWebTests
{
    private static object Branches() => new PagedResult<BranchDto>([new BranchDto(ReportBranch, "بحري", "BH", null, null, true)], 1, 1, 100);

    [Theory]
    [InlineData("WarehouseOperator", "reports/item-card", true)]
    [InlineData("WarehouseOperator", "reports/transfers", true)]
    [InlineData("WarehouseOperator", "reports/losses", false)]
    [InlineData("BranchManager", "reports/purchases", false)]
    [InlineData("FinanceManager", "reports/purchases", true)]
    [InlineData("BranchManager", "reports/losses", true)]
    public void Batch2_report_links_follow_roles(string role, string url, bool expected)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "Test"));
        Assert.Equal(expected, PortalNavigation.For(user).Any(x => x.Url == url));
    }

    [Fact]
    public async Task Product_profit_page_hides_owner_margin_from_managers()
    {
        var row = new ProductProfitRow(Guid.NewGuid(), "مساحات", "WP-1", "إكسسوارات", 10, 1, 1_000m, 300m, 110m, 80m, 30m, null);
        using var stub = new ApiStub { Respond = r => r.RequestUri!.AbsolutePath switch
        {
            "/api/branches" => Branches(),
            "/api/product-reports/options" => new ProductReportOptions(false, [], []),
            _ => new ProductProfitDto(DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow, false, 1, [row], [])
        } };
        var html = await RenderScope<ProductProfitReport>(stub, ["BranchManager"]);
        Assert.Contains("مساحات", html); Assert.Contains("الأعلى ربحاً", html); Assert.DoesNotContain("هامش المالك", html);
        Assert.Contains("top=20", stub.Requests[^1].Path);
    }

    [Fact]
    public async Task Dead_stock_page_suggests_where_the_item_sells()
    {
        using var stub = new ApiStub { Respond = r => r.RequestUri!.AbsolutePath == "/api/finance/branch-choices" ? Branches()
            : new DeadStockDto(DateTime.UtcNow, 60, true, [new(Guid.NewGuid(), "غطاء مقعد", "SC-1", ReportBranch, "بحري", 4, null, null, "أمدرمان", 120m)], 1, 4, 120m) };
        var html = await RenderScope<DeadStockReport>(stub, ["FinanceManager"]);
        Assert.Contains("غطاء مقعد", html); Assert.Contains("أمدرمان", html); Assert.Contains("لم يُبع في هذا الفرع", html); Assert.Contains("$120.00", html);
        Assert.Contains("days=60", stub.Requests[^1].Path);
    }

    [Fact]
    public async Task Item_card_asks_for_a_product_before_reading_movements()
    {
        using var stub = new ApiStub { Respond = _ => new ItemCardChoicesDto([new(Guid.NewGuid(), "بحري · المحل")], [new(Guid.NewGuid(), "شاحن", "CH-1")]) };
        var html = await RenderScope<ItemCardReport>(stub, ["BranchManager"]);
        Assert.Contains("اختر الصنف والموقع", html); Assert.Contains("شاحن — CH-1", html);
        Assert.Equal("/api/reports/item-card/choices", Assert.Single(stub.Requests).Path);
    }

    [Fact]
    public async Task Losses_page_names_who_bears_each_loss_without_cost_for_managers()
    {
        using var stub = new ApiStub { Respond = r => r.RequestUri!.AbsolutePath == "/api/branches" ? Branches()
            : new LossReportDto(DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow, false,
                [new("مرتجع معيب", "المدير", 1, 1, 100m, null)], [new(DateTime.UtcNow, "مرتجع معيب", "بحري", "شاحن", 1, 100m, "المدير", "SR-1", null)]) };
        var html = await RenderScope<LossesReport>(stub, ["BranchManager"]);
        Assert.Contains("مرتجع معيب", html); Assert.Contains("المدير", html); Assert.DoesNotContain("بالتكلفة", html);
    }

    [Fact]
    public async Task Expenses_page_reads_months_in_local_form()
    {
        using var stub = new ApiStub { Respond = r => r.RequestUri!.AbsolutePath == "/api/finance/branch-choices" ? Branches()
            : new ExpenseReportDto(DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow, true, 90m, 70m, [new("2026-12", "بحري", "إيجار", "مصروف فرع", 1, 30m)]) };
        var html = await RenderScope<ExpensesReport>(stub, ["FinanceManager"]);
        Assert.Contains("12/2026", html); Assert.Contains("إيجار", html); Assert.Contains("مصروفات المالك", html);
    }

    [Fact]
    public async Task Purchases_and_transfers_pages_render_their_totals()
    {
        using var p = new ApiStub { Respond = _ => new PurchaseReportDto(DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow, [new(Guid.NewGuid(), "مورد الصين", "CNY", 2, 700m, 700m, 100m, 0, 350m)], 100m) };
        var html = await RenderScope<PurchasesReport>(p, ["FinanceManager"]);
        Assert.Contains("مورد الصين", html); Assert.Contains("كشف الحساب", html); Assert.Contains("$100.00", html);
        using var t = new ApiStub { Respond = r => r.RequestUri!.AbsolutePath.StartsWith("/api/reports") ? new TransferReportDto(DateTime.UtcNow, DateTime.UtcNow, DateTime.UtcNow, false, 1, 1, 0, 0, 0, null,
            [new(Guid.NewGuid(), "TR-9", "المركزي", "بحري", "في الطريق", DateTime.UtcNow, DateTime.UtcNow, null, 5, 3, 0, 0, 0, null)]) : Branches() };
        var t1 = await RenderScope<TransfersReport>(t, ["WarehouseOperator"]);
        Assert.Contains("TR-9", t1); Assert.Contains("5 يوم", t1); Assert.Contains("أكثر من 3 أيام", t1);
    }
}
