using System.Security.Claims;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Web.Components.Pages;
using MarketApp.Web.Services;
namespace MarketApp.Web.Tests;
public sealed partial class PortalWebTests
{
    [Theory][InlineData("Stakeholder",false)][InlineData("FinanceManager",true)][InlineData("BranchManager",true)][InlineData("Seller",false)][InlineData("SystemAuditor",false)][InlineData("SystemAdmin",false)]
    public void Product_report_navigation_matches_roles(string role,bool expected)
    {
        var user=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role,role)],"Test"));Assert.Equal(expected,PortalNavigation.For(user).Any(x=>x.Url=="product-reports"));
    }

    private static ProductReportDto SalesAnalysis(bool finance)
    {
        var totals = new ProductReportTotals(12, 1, 1, 1_200_000m, 100_000m, 1_100_000m, 900_000m, 200_000m);
        var fin = finance ? new ProductReportFinancials(700_000m, 200_000m, 0) : null;
        return new(DateTime.UtcNow.AddDays(-3), DateTime.UtcNow, DateTime.UtcNow, "Seller", "Day", totals, true, null, null,
            [new(Guid.NewGuid(), "البائع أحمد", null, totals, null, null, fin)], 1, 1, 25, [new(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow, totals, null, null, fin)], fin);
    }

    [Theory][InlineData("FinanceManager",true)][InlineData("BranchManager",false)]
    public async Task Sales_analysis_reads_options_then_the_month_in_Sudan_time_without_writes(string role,bool finance)
    {
        using var stub=new ApiStub{Respond=r=>{Assert.Equal(HttpMethod.Get,r.Method);return r.RequestUri!.AbsolutePath.EndsWith("/options")
            ? new ProductReportOptions(finance,[new(Guid.NewGuid(),"فرع الاختبار")],[]){Sellers=[new(Guid.NewGuid(),"البائع أحمد")]}
            : SalesAnalysis(finance);}};
        var html=await RenderScope<ProductReports>(stub,[role]);
        Assert.Contains("تحليل المبيعات",html);Assert.Contains("فرع الاختبار",html);Assert.Contains("البائع أحمد",html);Assert.Contains("طريقة الدفع",html);
        Assert.Contains("أسعار وقت البيع",html);Assert.Contains("1,100,000",html);Assert.Contains("Excel",html);Assert.DoesNotContain("تعذر",html);
        Assert.Equal(2,stub.Requests.Count);Assert.Equal("/api/product-reports/options",stub.Requests[0].Path);
        // The month starts at Sudan midnight (UTC+2), so the instant sent is 22:00 UTC of the previous day.
        Assert.Contains("T22%3A00%3A00",stub.Requests[1].Path);
        Assert.Equal(finance,html.Contains("هامش المالك"));
    }
}
