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
    [Theory][InlineData("FinanceManager",true)][InlineData("BranchManager",false)]
    public async Task Product_report_page_starts_with_scope_options_and_no_financial_writes(string role,bool finance)
    {
        using var stub=new ApiStub{Respond=r=>{Assert.Equal(HttpMethod.Get,r.Method);return new ProductReportOptions(finance,[new(Guid.NewGuid(),"فرع الاختبار")],[]);}};
        var html=await RenderScope<ProductReports>(stub,[role]);Assert.Contains("فرع الاختبار",html);Assert.Contains("السنة السابقة",html);Assert.Contains("لا نوزع مصروفات",html);Assert.Contains("أسعار وقت البيع",html);Assert.Contains("مستحقات المدير",html);Assert.DoesNotContain("تعذر",html);Assert.Single(stub.Requests);Assert.Equal("/api/product-reports/options",stub.Requests[0].Path);
        Assert.Equal(finance,html.Contains("هامش المالك الأساسي ="));
    }
}
