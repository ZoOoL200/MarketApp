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
    async Task ApprovePurchase(Guid id)
    {
        Role(AppRoles.FinanceManager,_owner);
        var response=await _client.PostAsJsonAsync($"{PurchaseCostsUrl}/{id}/review",new ReviewPurchaseDto{Approve=true});
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }
    async Task EnsureParityRateForCostFixture()
    {
        Role(AppRoles.FinanceManager,_owner);
        await using var db=NewDb();
        if(!await db.ExchangeRates.AnyAsync()) await ApproveRate(RateRequest(1m));
    }
    async Task FinishPurchase(Guid id){await ApprovePurchase(id);Role(AppRoles.PurchasingManager,_owner);Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/purchase-invoices/{id}/post",null)).StatusCode);Role(AppRoles.WarehouseOperator,_owner);Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/purchase-invoices/{id}/receive",null)).StatusCode);}
    [Fact]public async Task Purchase_currency_today_freezes_rate_and_cost_across_exchange_and_receipt()
    {
        var activation=await ActivateUsd();var locations=await ScopeLocations();var purchase=await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow),locations.Central);
        Assert.Equal("Captured",purchase.CurrencyStatus);var json=await _client.GetStringAsync($"/api/purchase-invoices/{purchase.Id}");
        foreach(var secret in new[]{"sdgPerUsd","unitCostUsd","exchangeRateId"})Assert.DoesNotContain(secret,json,StringComparison.OrdinalIgnoreCase);
        Role(AppRoles.FinanceManager,_owner);await ApproveRate(RateRequest(4000,1));await FinishPurchase(purchase.Id);Role(AppRoles.FinanceManager,_owner);
        var result=await _client.GetFromJsonAsync<PurchaseCostDetails>($"{PurchaseCostsUrl}/{purchase.Id}");Assert.Equal(2000,result!.SdgPerUsd);Assert.Equal(activation.ExchangeRateId,result.ExchangeRateId);Assert.Equal(370m,result.Invoice.TotalUsd);Assert.Equal(740000m,result.Invoice.TotalSdg);
        await using var db=NewDb();var balance=await db.StockBalances.SingleAsync(x=>x.InventoryLocationId==locations.Central);Assert.Equal(5,balance.Quantity);Assert.Equal(148000m,balance.AveragePurchaseUnitCost);Assert.Single(await db.PurchaseCurrencySnapshots.ToListAsync());Assert.Equal(2,await db.PurchaseCurrencyLines.CountAsync());
    }
    [Fact]public async Task Purchase_currency_backdated_waits_for_finance_and_approval_is_idempotent()
    {
        await ActivateUsd();var purchase=await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-3)));
        Assert.Equal("UsdOnly",purchase.CurrencyStatus);Assert.Null(purchase.FinanceApproved);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsync($"/api/purchase-invoices/{purchase.Id}/post",null)).StatusCode);
        Role(AppRoles.FinanceManager,_owner);
        var url=$"{PurchaseCostsUrl}/{purchase.Id}/review";
        Assert.Single((await _client.GetFromJsonAsync<PagedResult<PurchaseCostSummary>>(PurchaseCostsUrl+"?PendingOnly=true"))!.Items);
        await ApprovePurchase(purchase.Id);await ApprovePurchase(purchase.Id);
        Assert.Empty((await _client.GetFromJsonAsync<PagedResult<PurchaseCostSummary>>(PurchaseCostsUrl+"?PendingOnly=true"))!.Items);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(url,new ReviewPurchaseDto{Approve=false,Reason="wrong items"})).StatusCode);
        await FinishPurchase(purchase.Id);
        await using var db=NewDb();Assert.Empty(await db.PurchaseCurrencySnapshots.ToListAsync());Assert.All(await db.PurchaseInvoiceLines.ToListAsync(),x=>Assert.Null(x.UnitCost));
    }
    [Fact] public async Task No_rate_needed_and_returned_invoice_cannot_move_stock()
    {
        var p=await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow));Role(AppRoles.FinanceManager,_owner);var url=$"{PurchaseCostsUrl}/{p.Id}/review";
        Assert.Equal(HttpStatusCode.BadRequest,(await _client.PostAsJsonAsync(url,new ReviewPurchaseDto{Approve=false})).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsJsonAsync(url,new ReviewPurchaseDto{Approve=false,Reason="الكميات غير مطابقة"})).StatusCode);
        Role(AppRoles.PurchasingManager,_owner);Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsync($"/api/purchase-invoices/{p.Id}/post",null)).StatusCode);
        var read=await _client.GetFromJsonAsync<PurchaseInvoiceDto>($"/api/purchase-invoices/{p.Id}");Assert.False(read!.FinanceApproved);Assert.Equal("الكميات غير مطابقة",read.FinanceReviewReason);
        Role(AppRoles.WarehouseOperator,_owner);Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsync($"/api/purchase-invoices/{p.Id}/receive",null)).StatusCode);
        await using var db=NewDb();Assert.Empty(await db.StockMovements.ToListAsync());
    }
    [Theory][InlineData("SystemAdmin")][InlineData("Stakeholder")][InlineData("SystemAuditor")][InlineData("PurchasingManager")][InlineData("WarehouseOperator")][InlineData("BranchManager")][InlineData("Seller")]
    public async Task Purchase_currency_is_private_to_financial_roles(string role)
    {
        Role(role,_owner);var id=Guid.NewGuid();Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync(PurchaseCostsUrl)).StatusCode);Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync($"{PurchaseCostsUrl}/{id}")).StatusCode);Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync($"{PurchaseCostsUrl}/{id}/review",new ReviewPurchaseDto{Approve=true})).StatusCode);
    }
    [Fact]public async Task Purchase_currency_finance_cannot_post_or_receive()
    {
        await ActivateUsd();var purchase=await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)));Role(AppRoles.FinanceManager,_owner);
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsJsonAsync($"{PurchaseCostsUrl}/{purchase.Id}/review",new ReviewPurchaseDto{Approve=true})).StatusCode);
        foreach(var action in new[]{"post","receive"})Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsync($"/api/purchase-invoices/{purchase.Id}/{action}",null)).StatusCode);
    }
    [Fact]public async Task Purchase_currency_invalid_rate_and_future_date_do_not_write()
    {
        await ActivateUsd();var purchase=await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)));Role(AppRoles.FinanceManager,_owner);
        var invalid=await PurchaseRequest(purchase.InventoryLocationId);invalid.InputCurrency="SDG";Role(AppRoles.PurchasingManager,_owner);
        Assert.Equal(HttpStatusCode.BadRequest,(await _client.PostAsJsonAsync("/api/purchase-invoices",invalid)).StatusCode);
        var request=await PurchaseRequest(purchase.InventoryLocationId);request.InvoiceDate=DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));Role(AppRoles.PurchasingManager,_owner);Assert.Equal(HttpStatusCode.BadRequest,(await _client.PostAsJsonAsync("/api/purchase-invoices",request)).StatusCode);
        await using var db=NewDb();Assert.Single(await db.PurchaseInvoices.ToListAsync());Assert.Empty(await db.PurchaseCurrencySnapshots.ToListAsync());
    }
    [Fact]public async Task Purchase_currency_evidence_is_immutable_and_audit_redacts_values()
    {
        await ActivateUsd();await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow));await using var db=NewDb();var header=await db.PurchaseCurrencySnapshots.SingleAsync();header.SdgPerUsd=999;await Assert.ThrowsAsync<InvalidOperationException>(()=>db.SaveChangesAsync());db.ChangeTracker.Clear();
        var line=await db.PurchaseCurrencyLines.FirstAsync();line.UnitCostUsd=999;await Assert.ThrowsAsync<InvalidOperationException>(()=>db.SaveChangesAsync());db.ChangeTracker.Clear();var audit=await db.AuditEvents.SingleAsync(x=>x.EntityType=="PurchaseCurrencySnapshot");Assert.Contains("valueOmitted",audit.ChangesJson);Assert.DoesNotContain("2000",audit.ChangesJson);
    }
    [Fact]public async Task Purchase_currency_unrepresentable_local_value_keeps_usd()
    {
        await ActivateUsd(1000000000);var request=await PurchaseRequest((await ScopeLocations()).Central);Role(AppRoles.PurchasingManager,_owner);
        var r=await _client.PostAsJsonAsync("/api/purchase-invoices",request);Assert.Equal(HttpStatusCode.Created,r.StatusCode);
        await using var db=NewDb();Assert.Empty(await db.PurchaseCurrencySnapshots.ToListAsync());Assert.All(await db.PurchaseInvoiceLines.ToListAsync(),l=>{Assert.NotNull(l.EnteredUsd);Assert.Null(l.UnitCost);});
    }
    [Fact]public async Task Purchase_currency_notifications_route_each_role_without_showing_rate()
    {
        await using(var db=NewDb()){
            foreach(var pair in new[]{(AppRoles.FinanceManager,_owner),(AppRoles.SystemAuditor,_otherSeller),(AppRoles.PurchasingManager,_seller)}){var role=new Microsoft.AspNetCore.Identity.IdentityRole<Guid>{Id=Guid.NewGuid(),Name=pair.Item1,NormalizedName=pair.Item1.ToUpperInvariant()};db.Roles.Add(role);db.UserRoles.Add(new(){UserId=pair.Item2,RoleId=role.Id});}await db.SaveChangesAsync();}
        await ActivateUsd();var p=await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)));Role(AppRoles.FinanceManager,_owner);Assert.Equal(HttpStatusCode.OK,(await _client.PostAsJsonAsync($"{PurchaseCostsUrl}/{p.Id}/review",new ReviewPurchaseDto{Approve=true})).StatusCode);
        await using var final=NewDb();var audit=await final.AuditEvents.SingleAsync(x=>x.EntityType=="PurchaseInvoice"&&x.Action=="Added");var item=await final.NotificationOutbox.SingleAsync(x=>x.AuditEventId==audit.Id);await MarketApp.Infrastructure.Monitoring.NotificationDispatcher.DispatchAsync(final,item.Id);var notices=await final.UserNotifications.Where(x=>x.AuditEventId==audit.Id).ToListAsync();Assert.Equal("/purchase-costs/"+p.Id,notices.Single(x=>x.UserId==_owner).Link);Assert.Equal("/audit",notices.Single(x=>x.UserId==_otherSeller).Link);Assert.DoesNotContain(notices,x=>x.UserId==_seller);
        var approval=await final.AuditEvents.SingleAsync(x=>x.EntityType=="PurchaseInvoice" && x.Action=="Modified" && x.ChangesJson.Contains("FinanceApproved"));
        var approvalJob=await final.NotificationOutbox.SingleAsync(x=>x.AuditEventId==approval.Id);
        await MarketApp.Infrastructure.Monitoring.NotificationDispatcher.DispatchAsync(final,approvalJob.Id);
        var card=await final.UserNotifications.SingleAsync(x=>x.UserId==_seller && x.AuditEventId==approval.Id);
        Assert.Equal("/purchase-invoices/"+p.Id,card.Link);
        Assert.Contains("اعتمدت المالية",card.Title);
        Assert.NotNull(notices.Single(x=>x.UserId==_owner).ArchivedAtUtc);
        Assert.All(notices,x=>Assert.DoesNotContain("1500",x.Title));
    }
    [PostgresFact]public async Task Purchase_currency_concurrent_approvals_have_one_winner()
    {
        await ActivateUsd();var purchase=await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)));Role(AppRoles.FinanceManager,_owner);var url=$"{PurchaseCostsUrl}/{purchase.Id}/review";
        var responses=await Task.WhenAll(_client.PostAsJsonAsync(url,new ReviewPurchaseDto{Approve=true}),_client.PostAsJsonAsync(url,new ReviewPurchaseDto{Approve=false,Reason="wrong quantity"}));
        Assert.Single(responses,x=>x.StatusCode==HttpStatusCode.OK);Assert.Single(responses,x=>x.StatusCode==HttpStatusCode.Conflict);
        await using var db=NewDb();Assert.NotNull((await db.PurchaseInvoices.SingleAsync()).FinanceReviewerId);
    }
}
