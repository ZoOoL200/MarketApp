using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Pricing;
using MarketApp.Domain.Entity.Main;
using MarketApp.Domain.Entity.Pricing;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;
public sealed partial class SalesApiTests
{
    const string BulkUrl="/api/finance/bulk-pricing";
    static BulkPriceSelection BulkPercent(decimal value=10)=>new(){Value=value};
    async Task<BulkPricePreview> BulkPreview(BulkPriceSelection selection)
    {
        var response=await _client.PostAsJsonAsync(BulkUrl+"/preview",selection);
        Assert.True(response.IsSuccessStatusCode,await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<BulkPricePreview>())!;
    }
    static ApplyBulkPricesDto BulkRequest(BulkPricePreview preview,BulkPriceSelection selection)=>new(){ClientOperationId=Guid.NewGuid(),ExchangeRateId=preview.ExchangeRateId,PreviewHash=preview.PreviewHash,Selection=selection,Reason="Approved catalog review"};
    async Task<BulkPriceReceipt> ApplyBulk(ApplyBulkPricesDto request)
    {
        var response=await _client.PostAsJsonAsync(BulkUrl+"/apply",request);
        Assert.True(response.IsSuccessStatusCode,await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<BulkPriceReceipt>())!;
    }
    async Task<Guid> ExtraBulkPrice(Guid branch,Guid? category=null,bool active=true,decimal minimum=200)
    {
        await using var db=NewDb();var c=category??Guid.NewGuid();
        if(category is null)db.Categories.Add(new Category{Id=c,Name="Other category"});
        var product=new Product{Name="Extra product",Sku=Guid.NewGuid().ToString(),CategoryId=c,IsActive=active};db.Products.Add(product);
        db.BranchProductPrices.Add(new BranchProductPrice{ProductId=product.Id,BranchId=branch,BaselineUnitPrice=100,MinimumSellingPrice=minimum,Revision=1,BaselineRevision=1});
        await db.SaveChangesAsync();return product.Id;
    }
    [Theory][InlineData("Seller")][InlineData("BranchManager")][InlineData("PurchasingManager")][InlineData("WarehouseOperator")][InlineData("SystemAdmin")][InlineData("SystemAuditor")]
    public async Task Bulk_prices_are_financial_only(string role)
    {
        Role(role,_manager);
        foreach(var path in new[]{"options","operations","operations/"+Guid.NewGuid()})Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync(BulkUrl+"/"+path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync(BulkUrl+"/preview",BulkPercent())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync(BulkUrl+"/apply",new ApplyBulkPricesDto())).StatusCode);
    }
    [Fact]public async Task Bulk_requires_activation_and_preview_never_writes()
    {
        Role(AppRoles.FinanceManager,_owner);Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(BulkUrl+"/preview",BulkPercent())).StatusCode);
        await ActivateUsd();var p=await BulkPreview(BulkPercent());Assert.True(p.CanApply);Assert.Equal(165,p.Rows.Single().NewMinimumSdg);
        var response=await _client.GetAsync(BulkUrl+"/options");Assert.True(response.IsSuccessStatusCode,await response.Content.ReadAsStringAsync());
        await using var db=NewDb();Assert.Equal(150,(await db.BranchProductPrices.SingleAsync()).MinimumSellingPrice);Assert.Empty(await db.BulkPriceChanges.ToListAsync());Assert.Equal(2,await db.BranchProductPriceHistories.CountAsync());
    }
    [Fact]public async Task Bulk_is_idempotent_and_preserves_baseline_old_sale_and_stock()
    {
        await Post();await ActivateUsd();Role(AppRoles.FinanceManager,_owner);
        var selection=BulkPercent();var p=await BulkPreview(selection);var request=BulkRequest(p,selection);
        var first=await ApplyBulk(request);var repeated=await ApplyBulk(request);Assert.Equal(first.ClientOperationId,repeated.ClientOperationId);Assert.Equal(first.AppliedAtUtc,repeated.AppliedAtUtc);
        await using var db=NewDb();var price=await db.BranchProductPrices.SingleAsync();Assert.Equal(165,price.MinimumSellingPrice);Assert.Equal(.0825m,price.MinimumSellingUsd);Assert.Equal(100,price.BaselineUnitPrice);Assert.Equal(2,price.BaselineRevision);Assert.Equal(3,price.Revision);Assert.Single(await db.BulkPriceChanges.ToListAsync());Assert.Equal(170,(await db.SalesInvoiceLines.SingleAsync()).SellingUnitPrice);Assert.Equal(8,await Stock());
        request.Reason="Different payload";Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(BulkUrl+"/apply",request)).StatusCode);
        var receipt=await _client.GetFromJsonAsync<BulkPriceReceipt>(BulkUrl+"/operations/"+first.ClientOperationId);Assert.Equal(150,receipt!.Rows.Single().OldMinimumSdg);Assert.Equal(165,receipt.Rows.Single().NewMinimumSdg);
        Assert.Equal(HttpStatusCode.OK,(await _client.GetAsync(BulkUrl+"/operations")).StatusCode);
    }
    [Fact]public async Task Bulk_scope_is_category_and_branch_intersection_with_inactive_excluded()
    {
        Guid category;await using(var db=NewDb())category=(await db.Products.SingleAsync()).CategoryId;
        await ExtraBulkPrice(_branch);await ExtraBulkPrice(_otherBranch,category);await ExtraBulkPrice(_branch,category,false);
        await ActivateUsd();var s=new BulkPriceSelection{CategoryId=category,BranchId=_branch,Mode="FixedUsd",Value=.1m};
        var p=await BulkPreview(s);Assert.Single(p.Rows);Assert.Equal(_product,p.Rows.Single().ProductId);await ApplyBulk(BulkRequest(p,s));
        await using var final=NewDb();Assert.Equal(200,(await final.BranchProductPrices.SingleAsync(x=>x.ProductId==_product)).MinimumSellingPrice);
        Assert.All(await final.BranchProductPrices.Where(x=>x.ProductId!=_product).ToListAsync(),x=>Assert.Equal(2,x.Revision));
    }
    [Theory][InlineData("fx")][InlineData("revision")][InlineData("category")][InlineData("inactive")][InlineData("membership")]
    public async Task Bulk_rejects_stale_preview_without_any_partial_write(string change)
    {
        await ActivateUsd();var s=BulkPercent();var p=await BulkPreview(s);
        if(change=="fx")await ApproveRate(RateRequest(2500,1));
        else if(change=="membership")await ExtraBulkPrice(_branch);
        else {await using var db=NewDb();if(change=="revision"){(await db.BranchProductPrices.SingleAsync()).Revision++;}
            else if(change=="inactive"){(await db.Branches.SingleAsync(x=>x.Id==_branch)).IsActive=false;}
            else{var category=new Category{Name="Changed"};db.Categories.Add(category);(await db.Products.SingleAsync()).CategoryId=category.Id;}await db.SaveChangesAsync();}
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(BulkUrl+"/apply",BulkRequest(p,s))).StatusCode);
        await using var final=NewDb();Assert.Empty(await final.BulkPriceChanges.ToListAsync());Assert.DoesNotContain(await final.BranchProductPriceHistories.ToListAsync(),h=>h.Reason.StartsWith("Bulk "));
    }
    [Fact]public async Task Bulk_one_unsafe_row_blocks_whole_batch_and_records_alert()
    {
        await ExtraBulkPrice(_branch,minimum:300);await ActivateUsd();var s=BulkPercent(-40);var p=await BulkPreview(s);Assert.Equal(2,p.Rows.Count);Assert.False(p.CanApply);Assert.Single(p.Rows,x=>x.Issue is not null);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(BulkUrl+"/apply",BulkRequest(p,s))).StatusCode);
        await using var db=NewDb();Assert.All(await db.BranchProductPrices.ToListAsync(),x=>Assert.Equal(2,x.Revision));Assert.Empty(await db.BulkPriceChanges.ToListAsync());Assert.Single(await db.AuditEvents.Where(x=>x.EntityType=="PriceProtection").ToListAsync());
    }
    [Fact]public async Task Bulk_missing_baseline_and_overflow_block_approval()
    {
        await ActivateUsd();await using(var db=NewDb()){var price=await db.BranchProductPrices.SingleAsync();price.BaselineUsd=null;price.BaselineUnitPrice=null;price.BaselineRevision=0;await db.SaveChangesAsync();}
        var s=BulkPercent();var p=await BulkPreview(s);Assert.False(p.CanApply);Assert.Contains("الأساس",p.Rows.Single().Issue);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(BulkUrl+"/apply",BulkRequest(p,s))).StatusCode);
        p=await BulkPreview(new(){Mode="FixedUsd",Value=1000000000000000m});Assert.False(p.CanApply);Assert.Contains("مليار",p.Rows.Single().Issue);
    }
    [Fact]public async Task Bulk_noop_has_no_revision_or_receipt_and_fixed_can_fill_missing_minimum()
    {
        await ActivateUsd();var s=new BulkPriceSelection{Mode="FixedUsd",Value=.075m};var p=await BulkPreview(s);Assert.False(p.CanApply);Assert.Equal(0,p.ChangedCount);
        Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsJsonAsync(BulkUrl+"/apply",BulkRequest(p,s))).StatusCode);
        await using(var db=NewDb()){var price=await db.BranchProductPrices.SingleAsync();price.MinimumSellingUsd=null;price.MinimumSellingPrice=null;await db.SaveChangesAsync();}
        Assert.False((await BulkPreview(BulkPercent())).CanApply);p=await BulkPreview(s);Assert.True(p.CanApply);await ApplyBulk(BulkRequest(p,s));
        await using var final=NewDb();Assert.Equal(150,(await final.BranchProductPrices.SingleAsync()).MinimumSellingPrice);
    }
    [Theory][InlineData("Percentage",0)][InlineData("Percentage",-100)][InlineData("Percentage",10001)][InlineData("FixedUsd",-1)][InlineData("Other",10)]
    public async Task Bulk_invalid_adjustments_are_rejected(string mode,decimal value)
    {
        Role(AppRoles.FinanceManager,_owner);Assert.Equal(HttpStatusCode.BadRequest,(await _client.PostAsJsonAsync(BulkUrl+"/preview",new BulkPriceSelection{Mode=mode,Value=value})).StatusCode);
    }
    [Fact]public async Task Bulk_receipts_are_append_only_and_audits_hide_financial_payload()
    {
        await ActivateUsd();var s=BulkPercent();await ApplyBulk(BulkRequest(await BulkPreview(s),s));
        await using var db=NewDb();var stored=await db.BulkPriceChanges.SingleAsync();var audit=await db.AuditEvents.SingleAsync(x=>x.EntityType=="BulkPriceChange");
        Assert.DoesNotContain("0.0825",audit.ChangesJson);Assert.DoesNotContain("Approved catalog review",audit.ChangesJson);Assert.Contains("valueOmitted",audit.ChangesJson);Assert.True(await db.NotificationOutbox.AnyAsync(x=>x.AuditEventId==audit.Id));
        stored.Reason="Changed";await Assert.ThrowsAsync<InvalidOperationException>(()=>db.SaveChangesAsync());
    }
    [Fact]public async Task Bulk_receipt_is_frozen_after_exchange_change_and_retry_cannot_reapply()
    {
        await ActivateUsd();var s=BulkPercent();var request=BulkRequest(await BulkPreview(s),s);await ApplyBulk(request);await ApproveRate(RateRequest(4000,1));var receipt=await ApplyBulk(request);
        Assert.Equal(165,receipt.Rows.Single().NewMinimumSdg);Assert.Equal(2000,receipt.SdgPerUsd);
        await using var db=NewDb();Assert.Equal(330,(await db.BranchProductPrices.SingleAsync()).MinimumSellingPrice);Assert.Single(await db.BulkPriceChanges.ToListAsync());
    }
    [PostgresFact]public async Task Bulk_concurrent_approvals_do_not_double_apply_percentage()
    {
        await ActivateUsd();var s=BulkPercent();var p=await BulkPreview(s);
        var responses=await Task.WhenAll(_client.PostAsJsonAsync(BulkUrl+"/apply",BulkRequest(p,s)),_client.PostAsJsonAsync(BulkUrl+"/apply",BulkRequest(p,s)));
        Assert.Single(responses,x=>x.StatusCode==HttpStatusCode.OK);Assert.Single(responses,x=>x.StatusCode==HttpStatusCode.Conflict);
        await using var db=NewDb();Assert.Single(await db.BulkPriceChanges.ToListAsync());Assert.Equal(165,(await db.BranchProductPrices.SingleAsync()).MinimumSellingPrice);
    }
}
