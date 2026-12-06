using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Pricing;
using MarketApp.Web.Components.Pages;
using MarketApp.Web.Services;
namespace MarketApp.Web.Tests;
public sealed partial class PortalWebTests
{
    [Theory][InlineData("Stakeholder",false)][InlineData("FinanceManager",true)][InlineData("BranchManager",false)][InlineData("Seller",false)][InlineData("SystemAdmin",false)][InlineData("SystemAuditor",false)]
    public void Bulk_navigation_is_financial_only(string role,bool allowed)
    {
        var user=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role,role)],"Test"));Assert.Equal(allowed,PortalNavigation.For(user).Any(x=>x.Url=="bulk-pricing"));
    }
    [Fact]public async Task Bulk_opening_page_is_read_only_and_explains_scope()
    {
        using var stub=new ApiStub{Respond=r=>{Assert.Equal(HttpMethod.Get,r.Method);return r.RequestUri!.AbsolutePath.EndsWith("options")?(object)new BulkPriceOptions([],[]):new PagedResult<BulkPriceSummary>([],0,1,25);}};
        var html=await RenderScope<BulkPricing>(stub,["FinanceManager"]);Assert.Contains("معاينة الأسعار دون حفظ",html);Assert.Contains("جميع التصنيفات",html);Assert.Contains("لا ينشئ أسعاراً",html);Assert.Contains("لا توجد تعديلات جماعية",html);Assert.DoesNotContain("تعذر",html);
    }
    [Fact]public async Task Bulk_receipt_route_displays_original_rates_without_writing()
    {
        var id=Guid.NewGuid();var receipt=new BulkPriceReceipt(id,DateTime.UtcNow,Guid.NewGuid(),Guid.NewGuid(),2000,new(){Value=10},"مراجعة الأسعار",1,[new(Guid.NewGuid(),Guid.NewGuid(),"منتج",Guid.NewGuid(),"تصنيف",Guid.NewGuid(),"الفرع",2,.05m,.075m,150,.0825m,165,true,null)]);
        using var stub=new ApiStub{Respond=r=>{Assert.Equal(HttpMethod.Get,r.Method);return r.RequestUri!.AbsolutePath.EndsWith(id.ToString())?(object)receipt:r.RequestUri.AbsolutePath.EndsWith("options")?new BulkPriceOptions([],[]):new PagedResult<BulkPriceSummary>([],0,1,25);}};
        var html=await RenderScope<BulkPricing>(stub,["FinanceManager"],new(){{"OperationId",(Guid?)id}});Assert.DoesNotContain(id.ToString(),html);Assert.Contains("سجل اعتماد محفوظ",html);Assert.Contains("150.00",html);Assert.DoesNotContain("150.000",html);Assert.Contains("165.00",html);Assert.DoesNotContain("165.000",html);Assert.Contains("ليست بالضرورة الأسعار الحالية",html);
    }
}
