using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Purchases;
using MarketApp.Web.Components.Pages;
using MarketApp.Web.Components.Purchases;
using MarketApp.Web.Services;
namespace MarketApp.Web.Tests;
public sealed partial class PortalWebTests
{
    [Theory][InlineData("Stakeholder",false)][InlineData("FinanceManager",true)][InlineData("PurchasingManager",false)][InlineData("WarehouseOperator",false)][InlineData("BranchManager",false)][InlineData("SystemAuditor",false)]
    public void Purchase_currency_navigation_is_financial_only(string role,bool expected){var user=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role,role)],"Test"));Assert.Equal(expected,PortalNavigation.For(user).Any(x=>x.Url=="purchase-costs"));}
    [Fact]public async Task Purchase_currency_pending_hides_post_and_financial_values()
    {
        var id=Guid.NewGuid();using var stub=new ApiStub{Respond=_=>new{id,number="PI-PENDING",supplierId=Guid.NewGuid(),inventoryLocationId=Guid.NewGuid(),invoiceDate="2026-11-01",status="Draft",currencyStatus="PendingApproval",createdAtUtc=DateTime.UtcNow,totalAmount=370,lines=Array.Empty<object>()}};var html=await RenderScope<PurchaseInvoiceDetails>(stub,["PurchasingManager"],new(){{"InvoiceId",id}});Assert.Contains("بانتظار موافقة المالية",html);Assert.DoesNotContain("ترحيل إلى مسؤول المخزن",html);Assert.DoesNotContain("جنيه لكل دولار",html);Assert.DoesNotContain(stub.Requests,r=>r.Path.StartsWith("/api/finance"));
    }
    [Theory][InlineData("Pending",true)][InlineData("Accepted",false)][InlineData("Returned",false)]
    public async Task Purchase_currency_finance_only_offers_approval_for_pending_drafts(string state,bool approval)
    {
        var id=Guid.NewGuid();var row=new PurchaseCostSummary(id,"PI-TEST","مورد الاختبار",new DateOnly(2026,11,1),"Draft",state,370,370m){FinanceApproved=state=="Pending"?(bool?)null:state=="Accepted"};var detail=new PurchaseCostDetails(row,state=="Captured"?2000:null,state=="Captured"?"CurrentApproved":null,null,null,null,null,null,[]);using var stub=new ApiStub{Respond=r=>r.RequestUri!.AbsolutePath.EndsWith(id.ToString())?(object)detail:new PagedResult<PurchaseCostSummary>([row],1,1,25)};var html=await RenderScope<PurchaseCosts>(stub,["FinanceManager"],new(){{"InvoiceId",(Guid?)id}});Assert.Equal(approval,html.Contains("الموافقة على الفاتورة"));Assert.DoesNotContain("العودة إلى عمليات الفاتورة",html);Assert.DoesNotContain("تعذر",html);Assert.DoesNotContain(stub.Requests,r=>r.Path.Contains("approve-currency"));
    }
}
