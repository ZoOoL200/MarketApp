using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Purchases;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;
public sealed partial class SalesApiTests
{
    const string PurchaseCostsUrl="/api/finance/purchase-costs";
    async Task<PurchaseInvoiceDto> CurrencyPurchase(DateOnly date,Guid? location=null)
    {
        var central=location??(await ScopeLocations()).Central;
        var request=await PurchaseRequest(central);request.InvoiceDate=date;Role(AppRoles.PurchasingManager,_owner);
        var response=await _client.PostAsJsonAsync("/api/purchase-invoices",request);
        Assert.True(response.StatusCode==HttpStatusCode.Created,await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<PurchaseInvoiceDto>())!;
    }
    async Task FinishPurchase(Guid id){Role(AppRoles.PurchasingManager,_owner);Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/purchase-invoices/{id}/post",null)).StatusCode);Role(AppRoles.WarehouseOperator,_owner);Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/purchase-invoices/{id}/receive",null)).StatusCode);}
    static ApprovePurchaseCurrencyDto HistoricalApproval(decimal rate=1500)=>new(){ClientOperationId=Guid.NewGuid(),SdgPerUsd=rate,Reason="Verified original supplier document"};
    [Fact]public async Task Purchase_currency_today_freezes_rate_and_cost_across_exchange_and_receipt()
    {
        var activation=await ActivateUsd();var locations=await ScopeLocations();var purchase=await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow),locations.Central);
        Assert.Equal("Captured",purchase.CurrencyStatus);var json=await _client.GetStringAsync($"/api/purchase-invoices/{purchase.Id}");
        foreach(var secret in new[]{"sdgPerUsd","unitCostUsd","exchangeRateId"})Assert.DoesNotContain(secret,json,StringComparison.OrdinalIgnoreCase);
        Role(AppRoles.Stakeholder,_owner);await ApproveRate(RateRequest(4000,1));await FinishPurchase(purchase.Id);Role(AppRoles.FinanceManager,_owner);
        var result=await _client.GetFromJsonAsync<PurchaseCostDetails>($"{PurchaseCostsUrl}/{purchase.Id}");Assert.Equal(2000,result!.SdgPerUsd);Assert.Equal(activation.ExchangeRateId,result.ExchangeRateId);Assert.Equal(.185m,result.Invoice.TotalUsd);Assert.Equal(370,result.Invoice.TotalSdg);
        await using var db=NewDb();var balance=await db.StockBalances.SingleAsync(x=>x.InventoryLocationId==locations.Central);Assert.Equal(5,balance.Quantity);Assert.Equal(74,balance.AveragePurchaseUnitCost);Assert.Single(await db.PurchaseCurrencySnapshots.ToListAsync());Assert.Equal(2,await db.PurchaseCurrencyLines.CountAsync());
    }
    [Fact]public async Task Purchase_currency_backdated_waits_for_finance_and_approval_is_idempotent()
    {
        await ActivateUsd();var purchase=await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-3)));Assert.Equal("PendingApproval",purchase.CurrencyStatus);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsync($"/api/purchase-invoices/{purchase.Id}/post",null)).StatusCode);
        await using(var db=NewDb()){Assert.Empty(await db.PurchaseCurrencySnapshots.ToListAsync());Assert.Empty(await db.StockMovements.ToListAsync());}
        Role(AppRoles.FinanceManager,_owner);Assert.Single((await _client.GetFromJsonAsync<PagedResult<PurchaseCostSummary>>(PurchaseCostsUrl+"?PendingOnly=true"))!.Items);
        var approval=HistoricalApproval();var url=$"{PurchaseCostsUrl}/{purchase.Id}/approve-currency";
        for(int i=0;i<2;i++)Assert.Equal(HttpStatusCode.OK,(await _client.PostAsJsonAsync(url,approval)).StatusCode);
        await FinishPurchase(purchase.Id);Role(AppRoles.FinanceManager,_owner);Assert.Equal(HttpStatusCode.OK,(await _client.PostAsJsonAsync(url,approval)).StatusCode);
        approval.SdgPerUsd=1600;Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(url,approval)).StatusCode);
        var result=await _client.GetFromJsonAsync<PurchaseCostDetails>($"{PurchaseCostsUrl}/{purchase.Id}");Assert.Equal(1500,result!.SdgPerUsd);Assert.Equal("HistoricalManual",result.RateSource);Assert.Equal(_owner,result.ApprovedByUserId);
        Assert.Empty((await _client.GetFromJsonAsync<PagedResult<PurchaseCostSummary>>(PurchaseCostsUrl+"?PendingOnly=true"))!.Items);
        await using var final=NewDb();Assert.Equal(2000,(await final.ExchangeRates.SingleAsync()).SdgPerUsd);Assert.Single(await final.PurchaseCurrencySnapshots.ToListAsync());
    }
    [Fact]public async Task Purchase_currency_legacy_invoice_is_not_retrofitted()
    {
        var purchase=await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-5)));Assert.Equal("LegacySdg",purchase.CurrencyStatus);await ActivateUsd();await FinishPurchase(purchase.Id);Role(AppRoles.FinanceManager,_owner);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync($"{PurchaseCostsUrl}/{purchase.Id}/approve-currency",HistoricalApproval())).StatusCode);
        var result=await _client.GetFromJsonAsync<PurchaseCostDetails>($"{PurchaseCostsUrl}/{purchase.Id}");Assert.Null(result!.SdgPerUsd);Assert.Null(result.Invoice.TotalUsd);Assert.All(result.Lines,x=>Assert.Null(x.UnitCostUsd));
    }
    [Theory][InlineData("SystemAdmin")][InlineData("SystemAuditor")][InlineData("PurchasingManager")][InlineData("WarehouseOperator")][InlineData("BranchManager")][InlineData("Seller")]
    public async Task Purchase_currency_is_private_to_financial_roles(string role)
    {
        Role(role,_owner);var id=Guid.NewGuid();Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync(PurchaseCostsUrl)).StatusCode);Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync($"{PurchaseCostsUrl}/{id}")).StatusCode);Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync($"{PurchaseCostsUrl}/{id}/approve-currency",HistoricalApproval())).StatusCode);
    }
    [Fact]public async Task Purchase_currency_finance_cannot_post_or_receive()
    {
        await ActivateUsd();var purchase=await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)));Role(AppRoles.FinanceManager,_owner);
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsJsonAsync($"{PurchaseCostsUrl}/{purchase.Id}/approve-currency",HistoricalApproval())).StatusCode);
        foreach(var action in new[]{"post","receive"})Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsync($"/api/purchase-invoices/{purchase.Id}/{action}",null)).StatusCode);
    }
    [Fact]public async Task Purchase_currency_invalid_rate_and_future_date_do_not_write()
    {
        await ActivateUsd();var purchase=await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)));Role(AppRoles.FinanceManager,_owner);
        foreach(var rate in new[]{0m,-1m,.0000001m,1000000001m})Assert.Equal(HttpStatusCode.BadRequest,(await _client.PostAsJsonAsync($"{PurchaseCostsUrl}/{purchase.Id}/approve-currency",HistoricalApproval(rate))).StatusCode);
        var request=await PurchaseRequest(purchase.InventoryLocationId);request.InvoiceDate=DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));Role(AppRoles.PurchasingManager,_owner);Assert.Equal(HttpStatusCode.BadRequest,(await _client.PostAsJsonAsync("/api/purchase-invoices",request)).StatusCode);
        await using var db=NewDb();Assert.Single(await db.PurchaseInvoices.ToListAsync());Assert.Empty(await db.PurchaseCurrencySnapshots.ToListAsync());
    }
    [Fact]public async Task Purchase_currency_evidence_is_immutable_and_audit_redacts_values()
    {
        await ActivateUsd();await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow));await using var db=NewDb();var header=await db.PurchaseCurrencySnapshots.SingleAsync();header.SdgPerUsd=999;await Assert.ThrowsAsync<InvalidOperationException>(()=>db.SaveChangesAsync());db.ChangeTracker.Clear();
        var line=await db.PurchaseCurrencyLines.FirstAsync();line.UnitCostUsd=999;await Assert.ThrowsAsync<InvalidOperationException>(()=>db.SaveChangesAsync());db.ChangeTracker.Clear();var audit=await db.AuditEvents.SingleAsync(x=>x.EntityType=="PurchaseCurrencySnapshot");Assert.Contains("valueOmitted",audit.ChangesJson);Assert.DoesNotContain("2000",audit.ChangesJson);
    }
    [Fact]public async Task Purchase_currency_tiny_positive_value_rolls_back_creation()
    {
        await ActivateUsd(1000000000);var request=await PurchaseRequest((await ScopeLocations()).Central);request.Lines[1].UnitCost=.0001m;Role(AppRoles.PurchasingManager,_owner);Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync("/api/purchase-invoices",request)).StatusCode);await using var db=NewDb();Assert.Empty(await db.PurchaseInvoices.ToListAsync());Assert.Empty(await db.PurchaseCurrencySnapshots.ToListAsync());
    }
    [Fact]public async Task Purchase_currency_notifications_route_each_role_without_showing_rate()
    {
        await using(var db=NewDb()){
            foreach(var pair in new[]{(AppRoles.FinanceManager,_owner),(AppRoles.SystemAuditor,_otherSeller),(AppRoles.PurchasingManager,_seller)}){var role=new Microsoft.AspNetCore.Identity.IdentityRole<Guid>{Id=Guid.NewGuid(),Name=pair.Item1,NormalizedName=pair.Item1.ToUpperInvariant()};db.Roles.Add(role);db.UserRoles.Add(new(){UserId=pair.Item2,RoleId=role.Id});}await db.SaveChangesAsync();}
        await ActivateUsd();var p=await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)));Role(AppRoles.FinanceManager,_owner);Assert.Equal(HttpStatusCode.OK,(await _client.PostAsJsonAsync($"{PurchaseCostsUrl}/{p.Id}/approve-currency",HistoricalApproval())).StatusCode);
        await using var final=NewDb();var audit=await final.AuditEvents.SingleAsync(x=>x.EntityType=="PurchaseCurrencySnapshot");var item=await final.NotificationOutbox.SingleAsync(x=>x.AuditEventId==audit.Id);await MarketApp.Infrastructure.Monitoring.NotificationDispatcher.DispatchAsync(final,item.Id);var notices=await final.UserNotifications.Where(x=>x.AuditEventId==audit.Id).ToListAsync();Assert.Equal("/purchase-costs/"+p.Id,notices.Single(x=>x.UserId==_owner).Link);Assert.Equal("/audit",notices.Single(x=>x.UserId==_otherSeller).Link);Assert.Equal("/purchase-invoices/"+p.Id,notices.Single(x=>x.UserId==_seller).Link);Assert.All(notices,x=>Assert.DoesNotContain("1500",x.Title));
    }
    [PostgresFact]public async Task Purchase_currency_concurrent_approvals_have_one_winner()
    {
        await ActivateUsd();var purchase=await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)));Role(AppRoles.FinanceManager,_owner);var url=$"{PurchaseCostsUrl}/{purchase.Id}/approve-currency";var responses=await Task.WhenAll(_client.PostAsJsonAsync(url,HistoricalApproval(1500)),_client.PostAsJsonAsync(url,HistoricalApproval(1700)));Assert.Single(responses,x=>x.StatusCode==HttpStatusCode.OK);Assert.Single(responses,x=>x.StatusCode==HttpStatusCode.Conflict);await using var db=NewDb();Assert.Single(await db.PurchaseCurrencySnapshots.ToListAsync());
    }
}
