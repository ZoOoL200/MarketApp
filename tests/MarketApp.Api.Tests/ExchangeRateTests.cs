using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Pricing;
using MarketApp.Infrastructure.Monitoring;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;
public sealed partial class SalesApiTests
{
    private const string ExchangeUrl="/api/finance/exchange-rates";
    private ApproveExchangeRateDto RateRequest(decimal amount=2000,int version=0)=>new(){ClientOperationId=Guid.NewGuid(),ExpectedVersion=version,SdgPerUsd=amount,Reason="Approved treasury reference"};
    private async Task<ExchangeRateDto> ApproveRate(ApproveExchangeRateDto request)
    {
        var response=await _client.PostAsJsonAsync(ExchangeUrl,request);
        Assert.True(response.IsSuccessStatusCode,await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ExchangeRateDto>())!;
    }
    [Fact]public async Task Exchange_rate_starts_unset_and_retains_all_approvals()
    {
        Role(AppRoles.FinanceManager,_owner);
        var initial=(await _client.GetFromJsonAsync<CurrentExchangeRateDto>(ExchangeUrl+"/current"))!;
        Assert.Equal(0,initial.Version);Assert.Null(initial.Rate);Assert.False(initial.ProductPricingConnected);
        var first=await ApproveRate(RateRequest());var second=await ApproveRate(RateRequest(2500,1));
        var current=(await _client.GetFromJsonAsync<CurrentExchangeRateDto>(ExchangeUrl+"/current"))!;
        Assert.Equal(second.Id,current.Rate!.Id);Assert.Equal(2500,current.Rate.SdgPerUsd);
        var history=(await _client.GetFromJsonAsync<PagedResult<ExchangeRateDto>>(ExchangeUrl+"?PageNumber=1&PageSize=1"))!;
        Assert.Equal(2,history.TotalCount);Assert.Equal(second.Id,Assert.Single(history.Items).Id);
        await using var db=NewDb();Assert.Equal(2000,(await db.ExchangeRates.FindAsync(first.Id))!.SdgPerUsd);
    }
    [Fact]public async Task Exchange_rate_retries_are_idempotent_and_stale_approvals_fail()
    {
        Role(AppRoles.FinanceManager,_owner);var request=RateRequest();var original=await ApproveRate(request);
        Assert.Equal(original.Id,(await ApproveRate(request)).Id);
        request.SdgPerUsd=2100;Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(ExchangeUrl,request)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(ExchangeUrl,RateRequest(2200))).StatusCode);
        var status=(await _client.GetFromJsonAsync<ExchangeRateOperationDto>(ExchangeUrl+"/operations/"+original.ClientOperationId))!;
        Assert.Equal(original.Id,status.Rate!.Id);
        Assert.Null((await _client.GetFromJsonAsync<ExchangeRateOperationDto>(ExchangeUrl+"/operations/"+Guid.NewGuid()))!.Rate);
        await using var db=NewDb();Assert.Single(await db.ExchangeRates.ToListAsync());
    }
    [Theory][InlineData("BranchManager")][InlineData("Seller")][InlineData("SystemAuditor")][InlineData("SystemAdmin")]
    public async Task Exchange_rate_is_private_to_owner_and_finance(string role)
    {
        Role(role,_manager);
        Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync(ExchangeUrl+"/current")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync(ExchangeUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync(ExchangeUrl,RateRequest())).StatusCode);
    }
    [Theory][InlineData("0")][InlineData("-1")][InlineData("0.0000001")][InlineData("1000000001")]
    public async Task Exchange_rate_rejects_invalid_precision_and_nonpositive_or_extreme_values(string text)
    {
        Role(AppRoles.FinanceManager,_owner);var amount=decimal.Parse(text,System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(HttpStatusCode.BadRequest,(await _client.PostAsJsonAsync(ExchangeUrl,RateRequest(amount))).StatusCode);
        await using var db=NewDb();Assert.Empty(await db.ExchangeRates.ToListAsync());
    }
    [Fact]public async Task Exchange_rate_preserves_product_prices_invoices_and_manager_entitlements_in_this_phase()
    {
        var sale=await Post();Role(AppRoles.FinanceManager,_owner);await CloseLedger(CloseRequest());
        decimal baseline,minimum,entitlement;int revision;
        await using(var db=NewDb())
        {
            var p=await db.BranchProductPrices.SingleAsync();baseline=p.BaselineUnitPrice!.Value;minimum=p.MinimumSellingPrice!.Value;revision=p.Revision;
            entitlement=(await db.BranchFinanceAccounts.SingleAsync()).EntitlementSdg;
        }
        await ApproveRate(RateRequest(3000));await ApproveRate(RateRequest(4000,1));
        await using(var db=NewDb())
        {
            var p=await db.BranchProductPrices.SingleAsync();Assert.Equal(baseline,p.BaselineUnitPrice);Assert.Equal(minimum,p.MinimumSellingPrice);Assert.Equal(revision,p.Revision);
            var invoice=await db.SalesInvoices.Include(x=>x.Lines).SingleAsync(x=>x.Id==sale.Id);Assert.Equal(170,invoice.Lines.Single().SellingUnitPrice);
            Assert.Equal(entitlement,(await db.BranchFinanceAccounts.SingleAsync()).EntitlementSdg);
        }
    }
    [Fact]public async Task Exchange_rate_evidence_is_immutable_and_audit_omits_rate_value()
    {
        Role(AppRoles.FinanceManager,_owner);var rate=await ApproveRate(RateRequest(2345.678901m));
        await using var db=NewDb();var audit=await db.AuditEvents.SingleAsync(x=>x.EntityType=="ExchangeRate"&&x.EntityId==rate.Id.ToString());
        Assert.DoesNotContain("2345.678901",audit.ChangesJson);Assert.Contains("valueOmitted",audit.ChangesJson);
        Assert.True(await db.NotificationOutbox.AnyAsync(x=>x.AuditEventId==audit.Id));
        var stored=await db.ExchangeRates.SingleAsync();stored.SdgPerUsd=10;
        await Assert.ThrowsAsync<InvalidOperationException>(()=>db.SaveChangesAsync());
    }
    [Fact]public async Task Exchange_rate_notifications_route_auditor_to_audit_and_finance_to_rate_without_value()
    {
        await using(var db=NewDb())
        {
            var finance=new IdentityRole<Guid>{Id=Guid.NewGuid(),Name=AppRoles.FinanceManager,NormalizedName="FINANCEMANAGER"};
            var auditor=new IdentityRole<Guid>{Id=Guid.NewGuid(),Name=AppRoles.SystemAuditor,NormalizedName="SYSTEMAUDITOR"};
            db.Roles.AddRange(finance,auditor);
            db.UserRoles.AddRange(new(){UserId=_owner,RoleId=finance.Id},new(){UserId=_otherSeller,RoleId=auditor.Id});
            await db.SaveChangesAsync();
        }
        Role(AppRoles.FinanceManager,_owner);var rate=await ApproveRate(RateRequest());
        await using(var db=NewDb())
        {
            var audit=await db.AuditEvents.SingleAsync(x=>x.EntityType=="ExchangeRate"&&x.EntityId==rate.Id.ToString());
            var outbox=await db.NotificationOutbox.SingleAsync(x=>x.AuditEventId==audit.Id);
            await NotificationDispatcher.DispatchAsync(db,outbox.Id);await NotificationDispatcher.DispatchAsync(db,outbox.Id);
            var notices=await db.UserNotifications.Where(x=>x.AuditEventId==audit.Id).ToListAsync();Assert.Equal(2,notices.Count);
            Assert.Equal("/exchange-rates",notices.Single(x=>x.UserId==_owner).Link);
            Assert.Equal("/audit",notices.Single(x=>x.UserId==_otherSeller).Link);
            Assert.All(notices,x=>Assert.DoesNotContain("2000",x.Title));
        }
    }
    [PostgresFact]public async Task Concurrent_exchange_rate_approvals_have_one_winner()
    {
        Role(AppRoles.FinanceManager,_owner);
        var responses=await Task.WhenAll(_client.PostAsJsonAsync(ExchangeUrl,RateRequest(2000)),_client.PostAsJsonAsync(ExchangeUrl,RateRequest(3000)));
        Assert.Single(responses,r=>r.StatusCode==HttpStatusCode.OK);Assert.Single(responses,r=>r.StatusCode==HttpStatusCode.Conflict);
        await using var db=NewDb();Assert.Single(await db.ExchangeRates.ToListAsync());
    }
}
