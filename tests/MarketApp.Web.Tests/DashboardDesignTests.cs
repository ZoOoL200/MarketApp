using System.Net;
using MarketApp.Web.Components.Shared;

namespace MarketApp.Web.Tests;
public sealed partial class PortalWebTests
{
    [Theory]
    [InlineData("PurchasingManager")]
    [InlineData("WarehouseOperator")]
    [InlineData("SystemAdmin")]
    [InlineData("Seller")]
    public async Task Dashboard_does_not_request_financial_data_for_non_financial_roles(string role)
    {
        using var stub = new ApiStub();
        await RenderScope<DashboardSummary>(stub, [role]);
        Assert.Empty(stub.Requests);
    }
    [Fact]
    public async Task Owner_dashboard_preserves_unknown_costs_and_warns_about_incomplete_profit()
    {
        using var stub = new ApiStub { Respond = r => r.RequestUri!.AbsolutePath == "/api/branches"
            ? (object)new { items=Array.Empty<object>(), totalCount=0, pageNumber=1, pageSize=100 }
            : new { grossProfit=(decimal?)null, isComplete=false } };
        var html = await RenderScope<DashboardSummary>(stub, ["Stakeholder"]);
        Assert.Contains("غير متاح", html);
        Assert.Contains("الربح غير مكتمل", html);
        Assert.DoesNotContain("التقرير التفصيلي",html);
        Assert.Contains(stub.Requests,r=>r.Path.StartsWith("/api/owner/profit-summary?"));
        Assert.DoesNotContain(stub.Requests,r=>r.Path.Contains("/finance/") || r.Path.Contains("stakeholder-profit"));
    }
    [Fact]
    public async Task Manager_dashboard_uses_an_available_branch_and_never_requests_owner_costs()
    {
        var branch = Guid.NewGuid();
        using var stub = new ApiStub { Respond = r => r.RequestUri!.AbsolutePath == "/api/branches"
            ? new { items = new[] { new { id = branch, name = "فرع الاختبار", code = "B1", isActive = true } }, totalCount = 1, pageNumber = 1, pageSize = 100 }
            : new { branchId = branch, fromUtc = DateTime.UtcNow.Date, toUtc = DateTime.UtcNow, saleCount = 1, salesRevenue = 90m, refunds = 0m, netRevenue = 90m, netBaselineValue = 60m, grossProfit = 30m, expensesTotal = 5m, netProfit = 25m }
        };
        var html = await RenderScope<DashboardSummary>(stub, ["BranchManager"]);
        Assert.Contains("فرع الاختبار", html);
        Assert.Contains("صافي ربح الفرع", html);
        Assert.Contains("25.00", html);
        Assert.DoesNotContain("تكلفة الشراء", html);
        Assert.Contains(stub.Requests, r => r.Path.StartsWith($"/api/branches/{branch}/reports/profit?"));
        Assert.DoesNotContain(stub.Requests, r => r.Path.Contains("stakeholder-profit"));
    }
    [Fact]
    public async Task Manager_without_a_branch_does_not_request_a_report()
    {
        using var stub = new ApiStub();
        var html = await RenderScope<DashboardSummary>(stub, ["BranchManager"]);
        Assert.Contains("لا يوجد فرع متاح", html);
        Assert.Single(stub.Requests);
        Assert.DoesNotContain(stub.Requests, r => r.Path.Contains("reports"));
    }
    [Fact]
    public async Task Dashboard_failed_request_shows_an_error_instead_of_zero_profit()
    {
        using var stub = new ApiStub { Respond = _ => throw new HttpRequestException("Network unavailable") };
        var html = await RenderScope<DashboardSummary>(stub, ["Stakeholder"]);
        Assert.Contains("تعذر تحميل الملخص", html);
        Assert.DoesNotContain("workspace-metric-primary", html);
    }
}
