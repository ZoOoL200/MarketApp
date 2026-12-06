using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Pricing;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.DTOs.StockTransfers;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;
public sealed partial class SalesApiTests
{
    const string UsdUrl="/api/finance/usd-pricing";
    private async Task<UsdActivationPreview> UsdPreview()
    {
        var response=await _client.GetAsync(UsdUrl+"/preview");
        Assert.True(response.IsSuccessStatusCode,await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<UsdActivationPreview>())!;
    }
    private ActivateUsdPricingDto ActivationRequest(UsdActivationPreview p)=>new(){ClientOperationId=Guid.NewGuid(),ExchangeRateId=p.ExchangeRateId,PreviewHash=p.PreviewHash};
    private async Task<UsdActivationPreview> ActivateUsd(decimal rate=2000)
    {
        Role(AppRoles.FinanceManager,_owner);await ApproveRate(RateRequest(rate));var preview=await UsdPreview();
        var response=await _client.PostAsJsonAsync(UsdUrl+"/activate",ActivationRequest(preview));
        Assert.True(response.IsSuccessStatusCode,await response.Content.ReadAsStringAsync());return await UsdPreview();
    }
    [Fact]public async Task Usd_activation_requires_rate_and_explicit_fresh_preview()
    {
        Role(AppRoles.FinanceManager,_owner);Assert.Equal(HttpStatusCode.Conflict,(await _client.GetAsync(UsdUrl+"/preview")).StatusCode);
        await ApproveRate(RateRequest());var p=await UsdPreview();Assert.Equal(.05m,p.Rows.Single().BaselineUsd);Assert.Equal(.075m,p.Rows.Single().MinimumUsd);
        await ApproveRate(RateRequest(2500,1));Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(UsdUrl+"/activate",ActivationRequest(p))).StatusCode);
        await using var db=NewDb();Assert.Empty(await db.UsdPricingActivations.ToListAsync());Assert.Null((await db.BranchProductPrices.SingleAsync()).BaselineUsd);
    }
    [Fact]public async Task Usd_activation_is_once_only_idempotent_and_preserves_old_sale_and_entitlement()
    {
        var sale=await Post();Role(AppRoles.FinanceManager,_owner);await CloseLedger(CloseRequest());
        decimal entitlement;await using(var db=NewDb())entitlement=(await db.BranchFinanceAccounts.SingleAsync()).EntitlementSdg;
        await ApproveRate(RateRequest());var p=await UsdPreview();var request=ActivationRequest(p);
        for(var i=0;i<2;i++)Assert.Equal(HttpStatusCode.OK,(await _client.PostAsJsonAsync(UsdUrl+"/activate",request)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(UsdUrl+"/activate",ActivationRequest(p))).StatusCode);
        await ApproveRate(RateRequest(4000,1));
        await using var final=NewDb();var price=await final.BranchProductPrices.SingleAsync();Assert.Equal(200,price.BaselineUnitPrice);Assert.Equal(300,price.MinimumSellingPrice);Assert.Equal(.05m,price.BaselineUsd);
        var line=await final.SalesInvoiceLines.SingleAsync();Assert.Equal(100,line.BaselineUnitPriceSnapshot);Assert.Equal(170,line.SellingUnitPrice);Assert.Null(line.ExchangeRateIdSnapshot);
        Assert.Equal(entitlement,(await final.BranchFinanceAccounts.SingleAsync()).EntitlementSdg);Assert.Single(await final.UsdPricingActivations.ToListAsync());
        Assert.Equal(3,await final.BranchProductPriceHistories.CountAsync());
    }
    [Fact]public async Task Usd_activation_rejects_changed_price_and_below_baseline_rows()
    {
        Role(AppRoles.FinanceManager,_owner);await ApproveRate(RateRequest());var p=await UsdPreview();
        await using(var db=NewDb()){var price=await db.BranchProductPrices.SingleAsync();price.MinimumSellingPrice=90;await db.SaveChangesAsync();}
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(UsdUrl+"/activate",ActivationRequest(p))).StatusCode);
        p=await UsdPreview();Assert.False(p.CanActivate);Assert.NotNull(p.Rows.Single().Issue);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(UsdUrl+"/activate",ActivationRequest(p))).StatusCode);
        var row = p.Rows.Single();
        var correction = new EditUsdPriceDto { BaselineUsd = .05m, MinimumUsd = .08m,
            ExpectedRevision = row.Revision, ExchangeRateId = p.ExchangeRateId, Reason = "Repair legacy floor" };
        Assert.Equal(HttpStatusCode.OK, (await _client.PutAsJsonAsync(UsdUrl + "/prices/" + row.Id, correction)).StatusCode);
        var corrected = await UsdPreview();
        Assert.True(corrected.CanActivate);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync(UsdUrl + "/activate", ActivationRequest(corrected))).StatusCode);
    }
    [Theory][InlineData("BranchManager")][InlineData("Seller")][InlineData("SystemAuditor")][InlineData("SystemAdmin")]
    public async Task Usd_values_are_private_to_financial_roles(string role)
    {
        Role(role,_manager);foreach(var path in new[]{"status","preview"})Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync(UsdUrl+"/"+path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync(UsdUrl+"/activate",new ActivateUsdPricingDto())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await _client.PutAsJsonAsync(UsdUrl+"/prices/"+Guid.NewGuid(),new EditUsdPriceDto())).StatusCode);
    }
    [Fact]public async Task Usd_sales_freeze_currency_snapshot_reject_stale_catalog_and_return_at_original_price()
    {
        var p=await ActivateUsd();Role(AppRoles.Seller,_seller);var request=Request();request.Lines[0].PriceRevision=p.Rows.Single().Revision;
        var sale=await Post(request);Role(AppRoles.FinanceManager,_owner);await ApproveRate(RateRequest(4000,1));Role(AppRoles.Seller,_seller);
        var stale=Request();stale.Lines[0].PriceRevision=request.Lines[0].PriceRevision;
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(Base+"/sales",stale)).StatusCode);Assert.Equal(8,await Stock());
        var json=await _client.GetStringAsync(Base+"/sales/"+sale.Id);Assert.DoesNotContain("Usd",json,StringComparison.OrdinalIgnoreCase);Assert.DoesNotContain("baseline",json,StringComparison.OrdinalIgnoreCase);
        Role(AppRoles.BranchManager,_manager);Assert.Equal(HttpStatusCode.OK,(await ReturnSale(sale,ReturnRequest(sale,2))).StatusCode);Assert.Equal(10,await Stock());
        await using var db=NewDb();var line=await db.SalesInvoiceLines.SingleAsync();Assert.Equal(2000,line.SdgPerUsdSnapshot);Assert.Equal(.05m,line.BaselineUsdSnapshot);Assert.Equal(170,line.SellingUnitPrice);Assert.Equal(80,line.UnitCostUsdSnapshot);
    }
    [Fact]public async Task Owner_margin_converts_usd_cost_with_the_sale_rate_and_reports_both_currencies()
    {
        await using(var db=NewDb()){(await db.StockBalances.SingleAsync()).AverageUnitCostUsd=.04m;await db.SaveChangesAsync();}
        var p=await ActivateUsd();Role(AppRoles.Seller,_seller);var request=Request();request.Lines[0].PriceRevision=p.Rows.Single().Revision;
        var sale=await Post(request); // 2 units; baseline 0.05 USD = 100 SDG at 2000; cost 0.04 USD = 80 SDG at 2000
        Role(AppRoles.FinanceManager,_owner);await ApproveRate(RateRequest(4000,1)); // a later rate must not change past margins
        var line=Assert.Single((await _client.GetFromJsonAsync<List<SaleAccountingLineDto>>(Base+$"/sales/{sale.Id}/accounting"))!);
        Assert.Equal(.04m,line.UnitCostUsd);Assert.Equal(40m,line.StakeholderProfit);Assert.Equal(.02m,line.StakeholderProfitUsd);
        var url=$"/api/reports/stakeholder-profit?fromUtc={Uri.EscapeDataString(DateTime.UtcNow.AddDays(-1).ToString("O"))}&toUtc={Uri.EscapeDataString(DateTime.UtcNow.AddDays(1).ToString("O"))}";
        var owner=(await _client.GetFromJsonAsync<StakeholderProfitDto>(url))!;
        Assert.Equal(160m,owner.NetPurchaseCost);Assert.Equal(40m,owner.GrossProfit);Assert.Equal(.08m,owner.NetPurchaseCostUsd);Assert.Equal(.02m,owner.GrossProfitUsd);
    }
    [Fact]public async Task Usd_manager_edit_and_low_sale_are_rejected_with_persistent_alert_without_stock_changes()
    {
        var p=await ActivateUsd();var row=p.Rows.Single();Role(AppRoles.BranchManager,_manager);
        var response=await _client.PutAsJsonAsync(Base+$"/product-prices/{_product}/minimum-selling-price",new UpdateBranchPriceDto{Price=90,ExpectedRevision=row.Revision,Reason="Test price protection"});
        Assert.Equal(HttpStatusCode.Forbidden,response.StatusCode);
        var request=Request(1,99);request.Lines[0].PriceRevision=row.Revision;Role(AppRoles.Seller,_seller);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(Base+"/sales",request)).StatusCode);
        await using var db=NewDb();Assert.Equal(150,(await db.BranchProductPrices.SingleAsync()).MinimumSellingPrice);Assert.Empty(await db.SalesInvoices.ToListAsync());Assert.Equal(10,(await db.StockBalances.SingleAsync()).Quantity);
        var alerts=await db.AuditEvents.Where(x=>x.EntityType=="PriceProtection").ToListAsync();Assert.Single(alerts);
        foreach(var alert in alerts)Assert.True(await db.NotificationOutbox.AnyAsync(x=>x.AuditEventId==alert.Id));
    }
    [Fact]public async Task Usd_finance_can_edit_both_references_and_stale_rate_or_revision_is_rejected()
    {
        var p=await ActivateUsd();var row=p.Rows.Single();Role(AppRoles.FinanceManager,_owner);
        var edit=new EditUsdPriceDto{BaselineUsd=.06m,MinimumUsd=.09m,ExchangeRateId=p.ExchangeRateId,ExpectedRevision=row.Revision,Reason="New reference"};
        var result=await _client.PutAsJsonAsync(UsdUrl+"/prices/"+row.Id,edit);Assert.True(result.IsSuccessStatusCode,await result.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PutAsJsonAsync(UsdUrl+"/prices/"+row.Id,edit)).StatusCode);
        await using var db=NewDb();var price=await db.BranchProductPrices.SingleAsync();Assert.Equal(120,price.BaselineUnitPrice);Assert.Equal(180,price.MinimumSellingPrice);
    }
    [Fact]public async Task Usd_exchange_overflow_rolls_back_rate_and_all_prices()
    {
        await ActivateUsd(.000001m);var response=await _client.PostAsJsonAsync(ExchangeUrl,RateRequest(2000,1));Assert.Equal(HttpStatusCode.Conflict,response.StatusCode);
        await using var db=NewDb();Assert.Single(await db.ExchangeRates.ToListAsync());Assert.Equal(100,(await db.BranchProductPrices.SingleAsync()).BaselineUnitPrice);Assert.Equal(1,(await db.ExchangeRateStates.SingleAsync()).Version);
    }
    [Fact]public async Task Usd_transfer_preserves_draft_usd_agreement_across_exchange_change()
    {
        await ActivateUsd();var locations=await ScopeLocations();
        await using(var db=NewDb()){db.StockBalances.Add(new(){ProductId=_product,InventoryLocationId=locations.Central,Quantity=10,AverageUnitCostUsd=80});await db.SaveChangesAsync();}
        Role(AppRoles.WarehouseOperator,_owner);var request=TransferRequest(locations.Central,_location);request.Lines[0].BaselineUnitPrice=120;
        var response=await _client.PostAsJsonAsync("/api/stock-transfers",request);Assert.True(response.IsSuccessStatusCode,await response.Content.ReadAsStringAsync());var transfer=(await response.Content.ReadFromJsonAsync<StockTransferDto>())!;
        await PriceTransfer(transfer.Id,.06m,.075m,.09m);Role(AppRoles.WarehouseOperator,_owner);
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/stock-transfers/{transfer.Id}/ship",null)).StatusCode);
        Role(AppRoles.FinanceManager,_owner);await ApproveRate(RateRequest(4000,1));Role(AppRoles.BranchManager,_manager);
        response=await _client.PostAsync($"/api/stock-transfers/{transfer.Id}/receive",null);Assert.True(response.IsSuccessStatusCode,await response.Content.ReadAsStringAsync());
        await using var final=NewDb();var price=await final.BranchProductPrices.SingleAsync();Assert.Equal(.06m,price.BaselineUsd);Assert.Equal(240,price.BaselineUnitPrice);Assert.Equal(300,price.MinimumSellingPrice);
        Assert.Equal(120,(await final.StockTransferLines.SingleAsync()).BaselineUnitPrice);
    }
    [Fact]public async Task Usd_offline_reconciliation_uses_original_currency_history()
    {
        var preview=await ActivateUsd();var submission=Offline();submission.SoldAtUtc=DateTime.UtcNow;
        submission.Sale.Lines[0].PriceRevision=preview.Rows.Single().Revision;
        await ApproveRate(RateRequest(4000,1));Role(AppRoles.Seller,_seller);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(Base+"/sales/sync",submission)).StatusCode);
        Role(AppRoles.FinanceManager,_owner);
        var response=await _client.PostAsJsonAsync(Base+"/sales/reconcile",new ReconcileSaleDto{OriginalSellerUserId=_seller,Submission=submission});
        Assert.Equal(HttpStatusCode.Created,response.StatusCode);
        await using var db=NewDb();var line=await db.SalesInvoiceLines.SingleAsync();
        Assert.Equal(preview.ExchangeRateId,line.ExchangeRateIdSnapshot);Assert.Equal(2000,line.SdgPerUsdSnapshot);
        Assert.Equal(.05m,line.BaselineUsdSnapshot);Assert.Equal(100,line.BaselineUnitPriceSnapshot);Assert.Equal(170,line.SellingUnitPrice);
    }
    [Fact]public async Task Finance_recommendation_only_edit_preserves_baseline_across_exchange_change()
    {
        var p=await ActivateUsd(); var row=p.Rows.Single(); Role(AppRoles.FinanceManager,_owner);
        var response=await _client.PutAsJsonAsync(UsdUrl+"/prices/"+row.Id,new EditUsdPriceDto{BaselineUsd=row.BaselineUsd,MinimumUsd=.09m,ExpectedRevision=row.Revision,ExchangeRateId=p.ExchangeRateId,Reason="Recommended retail price"});
        Assert.Equal(HttpStatusCode.OK,response.StatusCode);
        Role(AppRoles.FinanceManager,_owner);await ApproveRate(RateRequest(4000,1));
        await using var db=NewDb();var price=await db.BranchProductPrices.SingleAsync();
        Assert.Equal(.09m,price.MinimumSellingUsd);Assert.Equal(360,price.MinimumSellingPrice);Assert.Equal(200,price.BaselineUnitPrice);
    }
    [Fact]public async Task Usd_legacy_transfer_receipt_does_not_overwrite_activated_reference()
    {
        var locations=await ScopeLocations();
        await using(var db=NewDb()){db.StockBalances.Add(new(){ProductId=_product,InventoryLocationId=locations.Central,Quantity=10,AverageUnitCostUsd=80});await db.SaveChangesAsync();}
        Role(AppRoles.WarehouseOperator,_owner);var request=TransferRequest(locations.Central,_location);request.Lines[0].BaselineUnitPrice=120;
        var response=await _client.PostAsJsonAsync("/api/stock-transfers",request);Assert.Equal(HttpStatusCode.Created,response.StatusCode);
        var transfer=(await response.Content.ReadFromJsonAsync<StockTransferDto>())!;
        // This shipment predates review. Ship with its historical local-only agreement.
        await using(var old=NewDb()){var head=await old.StockTransfers.Include(x=>x.Lines).SingleAsync(x=>x.Id==transfer.Id);
            head.FinanceReviewerId=_owner;head.Lines.Single().BaselineUnitPrice=120;await old.SaveChangesAsync();}
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/stock-transfers/{transfer.Id}/ship",null)).StatusCode);
        await ActivateUsd();Role(AppRoles.BranchManager,_manager);
        Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/stock-transfers/{transfer.Id}/receive",null)).StatusCode);
        await using var final=NewDb();var price=await final.BranchProductPrices.SingleAsync();
        Assert.Equal(.05m,price.BaselineUsd);Assert.Equal(100,price.BaselineUnitPrice);Assert.Equal(12,(await final.StockBalances.SingleAsync(x=>x.InventoryLocationId==_location&&x.ProductId==_product)).Quantity);
    }
    [Fact]public async Task Usd_floor_alert_links_match_finance_auditor_and_branch_access()
    {
        await using(var db=NewDb())
        {
            var finance=new Microsoft.AspNetCore.Identity.IdentityRole<Guid>{Id=Guid.NewGuid(),Name=AppRoles.FinanceManager,NormalizedName="FINANCEMANAGER"};
            var auditor=new Microsoft.AspNetCore.Identity.IdentityRole<Guid>{Id=Guid.NewGuid(),Name=AppRoles.SystemAuditor,NormalizedName="SYSTEMAUDITOR"};
            db.Roles.AddRange(finance,auditor);db.UserRoles.AddRange(new(){UserId=_owner,RoleId=finance.Id},new(){UserId=_otherSeller,RoleId=auditor.Id});await db.SaveChangesAsync();
        }
        var p = await ActivateUsd();
        var row = p.Rows.Single();
        var belowFloor = new EditUsdPriceDto { BaselineUsd = row.BaselineUsd, MinimumUsd = .045m,
            ExpectedRevision = row.Revision, ExchangeRateId = p.ExchangeRateId, Reason = "Test floor alert" };
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PutAsJsonAsync(UsdUrl + "/prices/" + row.Id, belowFloor)).StatusCode);
        await using var final=NewDb();var audit=await final.AuditEvents.SingleAsync(x=>x.EntityType=="PriceProtection");var outbox=await final.NotificationOutbox.SingleAsync(x=>x.AuditEventId==audit.Id);
        await MarketApp.Infrastructure.Monitoring.NotificationDispatcher.DispatchAsync(final,outbox.Id);
        var notices=await final.UserNotifications.Where(x=>x.AuditEventId==audit.Id).ToListAsync();
        Assert.Equal("/usd-pricing",notices.Single(x=>x.UserId==_owner).Link);Assert.Equal("/audit",notices.Single(x=>x.UserId==_otherSeller).Link);Assert.Equal("/pricing",notices.Single(x=>x.UserId==_manager).Link);
    }
    [Fact]
    public async Task Usd_first_branch_price_requires_finance_and_current_rate_and_records_one_revision()
    {
        var preview = await ActivateUsd();
        var url = $"{UsdUrl}/branches/{_otherBranch}/products/{_product}";
        var edit = new EditUsdPriceDto { BaselineUsd = 2, MinimumUsd = 3, ExchangeRateId = Guid.NewGuid(),
            ExpectedRevision = 0, Reason = "Initial branch price" };
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync(url, edit)).StatusCode);
        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(url, edit)).StatusCode);
        edit.ExchangeRateId = preview.ExchangeRateId;
        var response = await _client.PostAsJsonAsync(url, edit);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var row = (await response.Content.ReadFromJsonAsync<UsdPriceRow>())!;
        Assert.Equal(1, row.Revision);
        Assert.Equal(4000m, row.BaselineSdg);
        Assert.Equal(6000m, row.MinimumSdg);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(url, edit)).StatusCode);
        await using var db = NewDb();
        var history = await db.BranchProductPriceHistories.SingleAsync(x => x.BranchProductPriceId == row.Id);
        Assert.Equal(preview.ExchangeRateId, history.ExchangeRateId);
        Assert.Equal(3m, history.MinimumSellingUsd);
        Assert.Null(history.OldMinimumSellingPrice);
    }

    [Theory]
    [InlineData("baseline")]
    [InlineData("minimum-selling-price")]
    public async Task Usd_legacy_local_writes_are_retired(string field)
    {
        Role(AppRoles.FinanceManager, _owner);
        var path = $"{Base}/product-prices/{_product}";
        var response = await _client.PutAsJsonAsync($"{path}/{field}",
            new UpdateBranchPriceDto { Price = 200, ExpectedRevision = 1, Reason = "Legacy local input" });
        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync(path)).StatusCode);
        await using var db = NewDb();
        Assert.Equal(1, (await db.BranchProductPrices.SingleAsync()).Revision);
    }

    [PostgresFact]public async Task Usd_concurrent_activations_commit_only_once()
    {
        Role(AppRoles.FinanceManager,_owner);await ApproveRate(RateRequest());var p=await UsdPreview();
        var responses=await Task.WhenAll(_client.PostAsJsonAsync(UsdUrl+"/activate",ActivationRequest(p)),_client.PostAsJsonAsync(UsdUrl+"/activate",ActivationRequest(p)));
        Assert.Single(responses,x=>x.StatusCode==HttpStatusCode.OK);Assert.Single(responses,x=>x.StatusCode==HttpStatusCode.Conflict);
        await using var db=NewDb();Assert.Single(await db.UsdPricingActivations.ToListAsync());Assert.Equal(2,(await db.BranchProductPrices.SingleAsync()).Revision);
    }
}
