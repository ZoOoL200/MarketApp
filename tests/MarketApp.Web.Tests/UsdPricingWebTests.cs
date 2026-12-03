using System.Security.Claims;
using MarketApp.Application.DTOs.Pricing;
using MarketApp.Web.Components.Pages;
using MarketApp.Web.Services;
namespace MarketApp.Web.Tests;
public sealed partial class PortalWebTests
{
    [Theory][InlineData("Stakeholder",false)][InlineData("FinanceManager",true)][InlineData("BranchManager",false)][InlineData("Seller",false)][InlineData("SystemAuditor",false)]
    public void Usd_pricing_navigation_is_financial_only(string role,bool expected)
    {
        var user=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role,role)],"Test"));
        Assert.Equal(expected,PortalNavigation.For(user).Any(x=>x.Url=="usd-pricing"));
    }
    [Fact]public async Task Usd_preview_explains_full_scope_and_does_not_offer_activation_when_blocked()
    {
        var row=new UsdPriceRow(Guid.NewGuid(),Guid.NewGuid(),"فرع الاختبار",Guid.NewGuid(),"منتج اختبار",Guid.NewGuid(),"فئة",1,100,90,.05m,.045m,100,90,"البيع أقل من الأساس");
        using var stub=new ApiStub{Respond=r=>r.RequestUri!.AbsolutePath.EndsWith("/status")?(object)new UsdActivationStatus(false,null):new UsdActivationPreview(false,Guid.NewGuid(),2000,new string('A',64),[row],false)};
        var html=await RenderScope<UsdPricing>(stub,["FinanceManager"]);
        Assert.Contains("البيع أقل من الأساس",html);Assert.Contains("لا يحددان نطاق التحويل",html);Assert.Contains("اعتماد التحويل مرة واحدة",html);Assert.Contains("disabled",html);
    }
    [Fact]
    public async Task Usd_active_empty_catalog_offers_first_branch_price_without_existing_rows()
    {
        using var stub = new ApiStub { Respond = request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            return request.RequestUri!.AbsolutePath.EndsWith("/status")
                ? (object)new UsdActivationStatus(true, null)
                : new UsdActivationPreview(true, Guid.NewGuid(), 2000, new string('A', 64), [], false);
        } };
        var html = await RenderScope<UsdPricing>(stub, ["FinanceManager"]);
        Assert.Contains("تسعير منتج في فرع", html);
        Assert.Contains("لا توجد أسعار مطابقة", html);
    }

    [Fact]public async Task Exchange_page_warns_that_new_rate_changes_future_selling_prices_after_activation()
    {
        using var stub=new ApiStub{Respond=r=>r.RequestUri!.AbsolutePath.EndsWith("/current")?(object)new CurrentExchangeRateDto(1,null,true):new{items=Array.Empty<object>(),totalCount=0,pageNumber=1,pageSize=25}};
        var html=await RenderScope<ExchangeRates>(stub,["FinanceManager"]);Assert.Contains("مرتبط بأسعار الأساس والبيع",html);Assert.Contains("جميع الفروع",html);
    }
}
