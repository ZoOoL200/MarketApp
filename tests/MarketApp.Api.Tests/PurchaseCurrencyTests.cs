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
    async Task<PurchaseInvoiceDto> ForeignPurchase(string currency,decimal? rate,decimal[] unitPrices,int[] quantities,DateOnly? date=null,Action<CreatePurchaseInvoiceDto>? tweak=null)
    {
        Guid central;await using(var db=NewDb())central=await db.InventoryLocations.Where(l=>l.Code=="CW").Select(l=>l.Id).SingleOrDefaultAsync();
        if(central==Guid.Empty)central=(await ScopeLocations()).Central;
        var request=await PurchaseRequest(central);request.InputCurrency=currency;request.CurrencyPerUsd=rate;
        if(date is DateOnly d)request.InvoiceDate=d;
        request.Lines=unitPrices.Select((price,i)=>new CreatePurchaseInvoiceLineDto{ProductId=_product,Quantity=quantities[i],UnitCost=price}).ToList();
        tweak?.Invoke(request);
        Role(AppRoles.PurchasingManager,_owner);var response=await _client.PostAsJsonAsync("/api/purchase-invoices",request);
        Assert.True(response.StatusCode==HttpStatusCode.Created,await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<PurchaseInvoiceDto>())!;
    }
    [Fact]public async Task Usd_purchase_cost_is_usd_and_ignores_later_exchange_rate_changes()
    {
        await ActivateUsd();var locations=await ScopeLocations();var purchase=await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow),locations.Central);
        Assert.Equal("USD",purchase.Currency);Assert.Equal(1m,purchase.CurrencyPerUsd);Assert.Equal(370m,purchase.TotalAmount);Assert.Equal(370m,purchase.TotalUsd);
        Role(AppRoles.FinanceManager,_owner);await ApproveRate(RateRequest(4000,1));await FinishPurchase(purchase.Id);Role(AppRoles.FinanceManager,_owner);
        var result=await _client.GetFromJsonAsync<PurchaseCostDetails>($"{PurchaseCostsUrl}/{purchase.Id}");Assert.Equal(370m,result!.Invoice.TotalUsd);Assert.Equal("USD",result.Invoice.Currency);
        await using var db=NewDb();var balance=await db.StockBalances.SingleAsync(x=>x.InventoryLocationId==locations.Central);
        Assert.Equal(5,balance.Quantity);Assert.Equal(74m,balance.AverageUnitCostUsd); // (3×70 + 2×80) / 5 in USD, not SDG
        Assert.Equal(74m,(await db.StockCostHistories.SingleAsync(h=>h.InventoryLocationId==locations.Central)).AverageUnitCostUsd);
    }
    [Fact]public async Task Egp_purchase_keeps_original_amounts_and_converts_cost_with_its_own_rate()
    {
        var purchase=await ForeignPurchase("EGP",50m,[3500m,4000m],[3,2]);
        Assert.Equal("EGP",purchase.Currency);Assert.Equal(50m,purchase.CurrencyPerUsd);Assert.Equal(18500m,purchase.TotalAmount);Assert.Equal(370m,purchase.TotalUsd);
        Assert.Equal([3500m,4000m],purchase.Lines.Select(l=>l.UnitCost!.Value));Assert.Equal([70m,80m],purchase.Lines.Select(l=>l.UnitCostUsd!.Value));
        await FinishPurchase(purchase.Id);
        await using var db=NewDb();var lines=await db.PurchaseInvoiceLines.OrderBy(l=>l.LineNumber).ToListAsync();
        Assert.Equal([3500m,4000m],lines.Select(l=>l.UnitPrice));Assert.Equal([70m,80m],lines.Select(l=>l.UnitCostUsd));
        Assert.Equal(74m,(await db.StockBalances.SingleAsync(b=>b.InventoryLocation.Code=="CW")).AverageUnitCostUsd);
        var stored=await db.PurchaseInvoices.SingleAsync();Assert.Equal("EGP",stored.Currency);Assert.Equal(50m,stored.CurrencyPerUsd);
    }
    [Fact]public async Task Moving_weighted_average_mixes_usd_and_cny_invoices_in_usd()
    {
        var usd=await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow));await FinishPurchase(usd.Id); // 5 @ 74 USD
        var cny=await ForeignPurchase("CNY",7.2m,[720m],[5]);Assert.Equal(100m,cny.Lines.Single().UnitCostUsd); // 720 CNY / 7.2 = 100 USD
        await FinishPurchase(cny.Id);
        await using var db=NewDb();var balance=await db.StockBalances.SingleAsync(b=>b.InventoryLocation.Code=="CW");
        Assert.Equal(10m,balance.Quantity);Assert.Equal(87m,balance.AverageUnitCostUsd); // (5×74 + 5×100) / 10
        Assert.Equal([74m,87m],(await db.StockCostHistories.Where(h=>h.InventoryLocationId==balance.InventoryLocationId).OrderBy(h=>h.QuantityAtChange).ToListAsync()).Select(h=>h.AverageUnitCostUsd!.Value));
    }
    [Fact]public async Task Usd_conversion_rounds_to_six_decimals()
    {
        var purchase=await ForeignPurchase("EGP",48.5m,[100m],[3]);
        Assert.Equal(2.061856m,purchase.Lines.Single().UnitCostUsd); // 100 / 48.5 = 2.0618556…
    }
    [Fact]public async Task Backdated_purchase_no_longer_waits_for_a_past_rate()
    {
        await ActivateUsd();var purchase=await CurrencyPurchase(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-3)));
        Assert.Equal(370m,purchase.TotalUsd);Assert.All(purchase.Lines,l=>Assert.NotNull(l.UnitCostUsd));
        await FinishPurchase(purchase.Id);
        await using var db=NewDb();Assert.Equal(74m,(await db.StockBalances.SingleAsync(b=>b.InventoryLocation.Code=="CW")).AverageUnitCostUsd);
    }
    [Fact]public async Task Finance_review_queue_lists_pending_purchases_and_approval_is_idempotent()
    {
        var purchase=await ForeignPurchase("CNY",7m,[70m],[1]);Role(AppRoles.FinanceManager,_owner);
        var pending=Assert.Single((await _client.GetFromJsonAsync<PagedResult<PurchaseCostSummary>>(PurchaseCostsUrl+"?PendingOnly=true"))!.Items);
        Assert.Equal("CNY",pending.Currency);Assert.Equal(70m,pending.TotalAmount);Assert.Equal(10m,pending.TotalUsd);
        await ApprovePurchase(purchase.Id);await ApprovePurchase(purchase.Id);
        Assert.Empty((await _client.GetFromJsonAsync<PagedResult<PurchaseCostSummary>>(PurchaseCostsUrl+"?PendingOnly=true"))!.Items);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync($"{PurchaseCostsUrl}/{purchase.Id}/review",new ReviewPurchaseDto{Approve=false,Reason="wrong items"})).StatusCode);
    }
    [Theory]
    [InlineData("SDG",null)][InlineData("EUR",3.0)][InlineData("egp",50.0)][InlineData("US",null)][InlineData("EGP",null)][InlineData("CNY",0.0)][InlineData("USD",2.0)][InlineData("EGP",-5.0)][InlineData("EGP",50.1234567)]
    public async Task Invalid_currency_or_rate_writes_nothing(string currency,double? rate)
    {
        var request=await PurchaseRequest((await ScopeLocations()).Central);request.InputCurrency=currency;request.CurrencyPerUsd=rate is null?null:(decimal)rate;
        Role(AppRoles.PurchasingManager,_owner);Assert.Equal(HttpStatusCode.BadRequest,(await _client.PostAsJsonAsync("/api/purchase-invoices",request)).StatusCode);
        await using var db=NewDb();Assert.Empty(await db.PurchaseInvoices.ToListAsync());
    }
    [Fact]public async Task Finance_can_add_a_new_purchase_currency_without_code_changes()
    {
        Role(AppRoles.PurchasingManager,_owner);
        Assert.Equal(["USD","CNY","EGP"],(await _client.GetFromJsonAsync<List<PurchaseCurrencyDto>>("/api/purchase-currencies"))!.Select(c=>c.Code));
        var aed=new SavePurchaseCurrencyDto{Code="AED",Name="درهم إماراتي"};
        Assert.Equal(HttpStatusCode.Forbidden,(await _client.PutAsJsonAsync("/api/purchase-currencies",aed)).StatusCode);
        Role(AppRoles.FinanceManager,_owner);
        Assert.Equal(HttpStatusCode.OK,(await _client.PutAsJsonAsync("/api/purchase-currencies",aed)).StatusCode);
        var purchase=await ForeignPurchase("AED",3.6725m,[36.725m],[2]);
        Assert.Equal("AED",purchase.Currency);Assert.Equal(10m,purchase.Lines.Single().UnitCostUsd);
        await FinishPurchase(purchase.Id);
        await using(var db=NewDb())Assert.Equal(10m,(await db.StockBalances.SingleAsync(b=>b.InventoryLocation.Code=="CW")).AverageUnitCostUsd);
        // Paused: no new invoices, but old invoices keep their currency.
        Role(AppRoles.FinanceManager,_owner);aed.IsActive=false;
        Assert.Equal(HttpStatusCode.OK,(await _client.PutAsJsonAsync("/api/purchase-currencies",aed)).StatusCode);
        Guid central;await using(var db=NewDb())central=await db.InventoryLocations.Where(l=>l.Code=="CW").Select(l=>l.Id).SingleAsync();
        var request=await PurchaseRequest(central);request.InputCurrency="AED";request.CurrencyPerUsd=3.6725m;
        Role(AppRoles.PurchasingManager,_owner);Assert.Equal(HttpStatusCode.BadRequest,(await _client.PostAsJsonAsync("/api/purchase-invoices",request)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await _client.GetAsync("/api/purchase-invoices/rate-suggestion?currency=AED")).StatusCode);
        Assert.Equal("AED",(await _client.GetFromJsonAsync<PurchaseInvoiceDto>($"/api/purchase-invoices/{purchase.Id}"))!.Currency);
    }
    [Theory][InlineData("USD",false)][InlineData("SDG",true)][InlineData("aed",true)][InlineData("EURO",true)]
    public async Task Invalid_currency_changes_are_refused(string code,bool active)
    {
        Role(AppRoles.FinanceManager,_owner);
        var r=await _client.PutAsJsonAsync("/api/purchase-currencies",new SavePurchaseCurrencyDto{Code=code,Name="Test currency",IsActive=active});
        Assert.True(r.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict,r.StatusCode.ToString());
        await using var db=NewDb();Assert.Equal(3,await db.PurchaseCurrencies.CountAsync(c=>c.IsActive));
    }
    [Fact]public async Task Rate_suggestion_returns_the_last_rate_of_the_same_currency()
    {
        Role(AppRoles.PurchasingManager,_owner);
        Assert.Null((await _client.GetFromJsonAsync<PurchaseRateSuggestion>("/api/purchase-invoices/rate-suggestion?currency=EGP"))!.CurrencyPerUsd);
        await ForeignPurchase("EGP",48m,[100m],[1]);var last=await ForeignPurchase("EGP",50m,[100m],[1]);await ForeignPurchase("CNY",7.2m,[100m],[1]);
        Role(AppRoles.PurchasingManager,_owner);
        var egp=(await _client.GetFromJsonAsync<PurchaseRateSuggestion>("/api/purchase-invoices/rate-suggestion?currency=EGP"))!;
        Assert.Equal(50m,egp.CurrencyPerUsd);Assert.Equal(last.Number,egp.FromInvoiceNumber);
        Assert.Equal(7.2m,(await _client.GetFromJsonAsync<PurchaseRateSuggestion>("/api/purchase-invoices/rate-suggestion?currency=CNY"))!.CurrencyPerUsd);
        Assert.Equal(1m,(await _client.GetFromJsonAsync<PurchaseRateSuggestion>("/api/purchase-invoices/rate-suggestion?currency=USD"))!.CurrencyPerUsd);
        Assert.Equal(HttpStatusCode.BadRequest,(await _client.GetAsync("/api/purchase-invoices/rate-suggestion?currency=SDG")).StatusCode);
        foreach(var role in new[]{AppRoles.WarehouseOperator,AppRoles.Seller,AppRoles.BranchManager}){Role(role,_owner);Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync("/api/purchase-invoices/rate-suggestion?currency=EGP")).StatusCode);}
    }
    [Fact]public async Task Warehouse_sees_quantities_but_not_currency_amounts()
    {
        var purchase=await ForeignPurchase("EGP",50m,[3500m],[2]);Role(AppRoles.WarehouseOperator,_owner);
        var read=(await _client.GetFromJsonAsync<PurchaseInvoiceDto>($"/api/purchase-invoices/{purchase.Id}"))!;
        Assert.Null(read.TotalAmount);Assert.Null(read.TotalUsd);Assert.Null(read.CurrencyPerUsd);Assert.All(read.Lines,l=>{Assert.Null(l.UnitCost);Assert.Null(l.UnitCostUsd);Assert.Equal(2m,l.Quantity);});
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
    [Fact]public async Task Future_dated_purchase_is_refused()
    {
        var request=await PurchaseRequest((await ScopeLocations()).Central);var sudanToday=MarketApp.Application.Services.SaleReceiptNumber.BusinessDay(DateTime.UtcNow);
        request.InvoiceDate=sudanToday.AddDays(1);Role(AppRoles.PurchasingManager,_owner);
        Assert.Equal(HttpStatusCode.BadRequest,(await _client.PostAsJsonAsync("/api/purchase-invoices",request)).StatusCode);
        await using(var db=NewDb())Assert.Empty(await db.PurchaseInvoices.ToListAsync());
        // UAT BUG-05: the Sudan calendar day is "today", even when UTC is still on the day before.
        request.InvoiceDate=sudanToday;var today=await _client.PostAsJsonAsync("/api/purchase-invoices",request);
        Assert.True(today.IsSuccessStatusCode,await today.Content.ReadAsStringAsync());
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
