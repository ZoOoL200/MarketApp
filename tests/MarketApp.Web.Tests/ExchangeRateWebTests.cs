using System.Security.Claims;
using MarketApp.Web.Components.Pages;
using MarketApp.Web.Services;
namespace MarketApp.Web.Tests;
public sealed partial class PortalWebTests
{
    [Theory][InlineData("Stakeholder",false)][InlineData("FinanceManager",true)][InlineData("BranchManager",false)][InlineData("Seller",false)][InlineData("SystemAuditor",false)]
    public void Exchange_rate_navigation_follows_financial_permissions(string role,bool allowed)
    {
        var user=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role,role)],"Test"));
        Assert.Equal(allowed,PortalNavigation.For(user).Any(x=>x.Url=="exchange-rates"));
    }
    [Fact]public async Task Exchange_rate_screen_explains_unset_value_and_unconnected_product_pricing()
    {
        using var stub=new ApiStub{Respond=r=>r.RequestUri!.AbsolutePath.EndsWith("/current")?(object)new{version=0,rate=(object?)null,productPricingConnected=false}:new{items=Array.Empty<object>(),totalCount=0,pageNumber=1,pageSize=25}};
        var html=await RenderScope<ExchangeRates>(stub,["FinanceManager"]);
        Assert.Contains("لم يُعتمد سعر بعد",html);Assert.Contains("لم يُربط بعد بأسعار المنتجات",html);
        Assert.DoesNotContain("تعذر",html);Assert.Equal(2,stub.Requests.Count);
    }
}
