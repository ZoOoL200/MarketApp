using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Domain.Entity.Main;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;
public sealed partial class SalesApiTests
{
    const string ProductReportsUrl="/api/product-reports";
    // D3 (2026-12-11): report periods follow Sudan days.
    static DateTime SudanMidnight(int y,int m,int d)=>TimeZoneInfo.ConvertTimeToUtc(new DateTime(y,m,d),MarketApp.Application.Services.SaleReceiptNumber.BranchZone);
    string ReportQuery(DateTime? from=null,DateTime? to=null,string extra="")=>$"?fromUtc={Uri.EscapeDataString((from??DateTime.UtcNow.Date.AddDays(-2)).ToString("O"))}&toUtc={Uri.EscapeDataString((to??DateTime.UtcNow.Date.AddDays(1)).ToString("O"))}"+extra;
    async Task<ProductReportDto> ProductReport(string extra="",DateTime? from=null,DateTime? to=null)
    {
        var result=await _client.GetAsync(ProductReportsUrl+ReportQuery(from,to,extra));Assert.True(result.IsSuccessStatusCode,await result.Content.ReadAsStringAsync());
        return (await result.Content.ReadFromJsonAsync<ProductReportDto>())!;
    }
    async Task ExtraReportSale(Guid branch,string name="Another product",decimal selling=200)
    {
        var product=Guid.NewGuid();var location=branch==_branch?_location:Guid.NewGuid();bool seeded;
        await using(var db=NewDb())
        {
            var c=new Category{Name="Extra category"};db.Categories.Add(c);db.Products.Add(new(){Id=product,Name=name,Sku=product.ToString("N"),CategoryId=c.Id});
            if(branch!=_branch)db.InventoryLocations.Add(new(){Id=location,BranchId=branch,Name="Other shop",Code=location.ToString("N")});
            db.StockBalances.Add(new(){ProductId=product,InventoryLocationId=location,Quantity=10,AverageUnitCostUsd=80});
            db.BranchProductPrices.Add(new(){ProductId=product,BranchId=branch,BaselineUnitPrice=100,MinimumSellingPrice=150,Revision=1,BaselineRevision=1});await db.SaveChangesAsync();
            seeded=await db.ExchangeRates.AnyAsync(r=>r.RequestHash=="seed-evidence");
        }
        if(seeded)await SeedSaleRateEvidence();
        if (branch != _branch) {await using var scopeDb=NewDb();scopeDb.UserBranchAssignments.Add(new(){UserId=_seller,BranchId=branch});await scopeDb.SaveChangesAsync();}
        Role(AppRoles.Seller,_seller);var request=Request(1,selling);request.InventoryLocationId=location;request.Lines[0].ProductId=product;
        var response=await _client.PostAsJsonAsync($"/api/branches/{branch}/sales",request);Assert.True(response.IsSuccessStatusCode,await response.Content.ReadAsStringAsync());
    }
    [Theory][InlineData("Seller")][InlineData("PurchasingManager")][InlineData("WarehouseOperator")][InlineData("SystemAdmin")][InlineData("SystemAuditor")]
    public async Task Product_report_role_gates_all_endpoints(string role)
    {
        Role(role,_owner);foreach(var path in new[]{"/options","/products",ReportQuery()})Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync(ProductReportsUrl+path)).StatusCode);
    }
    [Fact]public async Task Product_report_manager_scope_is_dynamic_and_never_leaks_financial_costs()
    {
        await Post();await ExtraReportSale(_otherBranch,"Private other branch product");Role(AppRoles.BranchManager,_manager);
        var options=await _client.GetFromJsonAsync<ProductReportOptions>(ProductReportsUrl+"/options");Assert.False(options!.CanViewFinancials);Assert.Single(options.Branches);Assert.Equal(_branch,options.Branches[0].Id);Assert.Single(options.Categories);
        var choices=await _client.GetFromJsonAsync<PagedResult<ReportProductChoice>>(ProductReportsUrl+"/products");Assert.Single(choices!.Items);Assert.Equal(_product,choices.Items[0].Id);
        var result=await ProductReport();Assert.Single(result.Rows);Assert.Equal(340,result.Totals.NetRevenueSdg);Assert.Null(result.Financials);Assert.Null(result.Rows[0].Financials);
        var json=await _client.GetStringAsync(ProductReportsUrl+ReportQuery());Assert.DoesNotContain("purchase",json,StringComparison.OrdinalIgnoreCase);Assert.DoesNotContain("financials",json,StringComparison.OrdinalIgnoreCase);Assert.DoesNotContain("Private other",json);
        Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync(ProductReportsUrl+ReportQuery(extra:$"&branchId={_otherBranch}"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync(ProductReportsUrl+$"/products?branchId={_otherBranch}")).StatusCode);
        await using(var db=NewDb()){db.UserBranchAssignments.RemoveRange(await db.UserBranchAssignments.Where(x=>x.UserId==_manager).ToListAsync());await db.SaveChangesAsync();}
        Assert.Empty((await ProductReport()).Rows);Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync(ProductReportsUrl+ReportQuery(extra:$"&branchId={_branch}"))).StatusCode);
    }
    [Fact]public async Task Product_report_finance_has_global_scope_and_totals_cover_all_pages()
    {
        await SeedSaleRateEvidence();
        await Post();await ExtraReportSale(_otherBranch);Role(AppRoles.FinanceManager,_owner);
        var first=await ProductReport("&PageSize=1");var second=await ProductReport("&PageSize=1&PageNumber=2");
        Assert.Equal(2,first.TotalCount);Assert.Single(first.Rows);Assert.NotEqual(first.Rows[0].Id,second.Rows[0].Id);Assert.Equal(first.Totals,second.Totals);
        Assert.Equal(540,first.Totals.NetRevenueSdg);Assert.Equal(300,first.Totals.NetBaselineSdg);Assert.Equal(240,first.Totals.BranchGrossProfitSdg);
        Assert.Equal(240,first.Financials!.NetPurchaseCostSdg);Assert.Equal(60,first.Financials.OwnerBaseMarginSdg);
        Assert.Equal(first.Totals.BranchGrossProfitSdg,first.Periods.Sum(x=>x.Totals.BranchGrossProfitSdg));
        var branch=await ProductReport($"&branchId={_otherBranch}&GroupBy=Branch");Assert.Single(branch.Rows);Assert.Equal(200,branch.Totals.NetRevenueSdg);Assert.Equal(20,branch.Financials!.OwnerBaseMarginSdg);
    }
    [Fact]public async Task Product_report_expenses_are_branch_only_and_product_filter_does_not_allocate_them()
    {
        await Post();Role(AppRoles.FinanceManager,_owner);await PostExpense(Expense(60));Role(AppRoles.BranchManager,_manager);
        var all=await ProductReport("&GroupBy=Branch");Assert.Equal(60,all.BranchExpensesSdg);Assert.Equal(80,all.BranchNetProfitSdg);Assert.Equal(80,all.Rows[0].BranchNetProfitSdg);Assert.Equal(60,all.Periods.Sum(x=>x.BranchExpensesSdg));
        var byProduct=await ProductReport($"&productId={_product}");Assert.True(byProduct.HasProductFilter);Assert.Null(byProduct.BranchExpensesSdg);Assert.Null(byProduct.BranchNetProfitSdg);Assert.All(byProduct.Periods,x=>Assert.Null(x.BranchNetProfitSdg));Assert.Equal(140,byProduct.Totals.BranchGrossProfitSdg);
        Guid cat;await using(var db=NewDb())cat=(await db.Products.SingleAsync()).CategoryId;
        Assert.Null((await ProductReport($"&categoryId={cat}")).BranchExpensesSdg);Assert.Null((await ProductReport("&Search=Product")).BranchExpensesSdg);
    }
    [Fact]public async Task Product_report_expense_only_period_is_visible_and_voided_expenses_are_excluded()
    {
        Role(AppRoles.FinanceManager,_owner);var expense=await PostExpense(Expense(60));Role(AppRoles.BranchManager,_manager);
        var r=await ProductReport("&GroupBy=Branch");Assert.Single(r.Rows);Assert.Equal(0,r.Totals.NetRevenueSdg);Assert.Equal(-60,r.BranchNetProfitSdg);Assert.Equal(-60,r.Rows[0].BranchNetProfitSdg);
        Role(AppRoles.FinanceManager,_owner);
        await _client.PostAsJsonAsync(Base+$"/expenses/{expense.Id}/void",new MarketApp.Application.DTOs.Sales.VoidExpenseDto{Reason="Duplicate expense"});
        Role(AppRoles.BranchManager,_manager);
        Assert.Equal(0,(await ProductReport()).BranchExpensesSdg);
    }
    [Fact]public async Task Product_report_return_reverses_original_sale_values_in_return_period_only()
    {
        await SeedSaleRateEvidence();
        var sale=await Post();var boundary=DateTime.UtcNow.Date;
        await using(var db=NewDb()){(await db.SalesInvoices.SingleAsync()).SoldAtUtc=boundary.AddDays(-1);await db.SaveChangesAsync();}
        await ActivateUsd();await ApproveRate(RateRequest(4000,1));Role(AppRoles.BranchManager,_manager);
        Assert.Equal(HttpStatusCode.OK,(await ReturnSale(sale,ReturnRequest(sale))).StatusCode);Role(AppRoles.FinanceManager,_owner);
        var before=await ProductReport(from:boundary.AddDays(-2),to:boundary);Assert.Equal(340,before.Totals.NetRevenueSdg);Assert.Equal(40,before.Financials!.OwnerBaseMarginSdg);
        var after=await ProductReport(from:boundary,to:boundary.AddDays(1));Assert.Equal(0,after.Totals.SoldQuantity);Assert.Equal(1,after.Totals.ReturnedQuantity);Assert.Equal(-170,after.Totals.NetRevenueSdg);Assert.Equal(-100,after.Totals.NetBaselineSdg);Assert.Equal(-80,after.Financials!.NetPurchaseCostSdg);Assert.Equal(-20,after.Financials.OwnerBaseMarginSdg);Assert.Equal(-70,after.Totals.BranchGrossProfitSdg);
        var entire=await ProductReport(from:boundary.AddDays(-2),to:boundary.AddDays(1));Assert.Equal(170,entire.Totals.NetRevenueSdg);Assert.Equal(20,entire.Financials!.OwnerBaseMarginSdg);
    }
    [Fact]public async Task Product_report_unknown_costs_remain_unknown_and_reads_do_not_write()
    {
        await Post();await using(var db=NewDb()){(await db.SalesInvoiceLines.SingleAsync()).UnitCostUsdSnapshot=null;await db.SaveChangesAsync();}
        int audits;await using(var db=NewDb())audits=await db.AuditEvents.CountAsync();Role(AppRoles.FinanceManager,_owner);
        var r=await ProductReport();Assert.Null(r.Financials!.OwnerBaseMarginSdg);Assert.Null(r.Financials.NetPurchaseCostSdg);Assert.Equal(1,r.Financials.MissingCostEntries);Assert.Equal(140,r.Totals.BranchGrossProfitSdg);
        await using var final=NewDb();Assert.Equal(audits,await final.AuditEvents.CountAsync());Assert.Single(await final.SalesInvoiceLines.ToListAsync());Assert.Empty(await final.ManagerLedgerEntries.ToListAsync());
    }
    [Fact]public async Task Product_report_current_classification_keeps_historical_prices_and_inactive_products()
    {
        await SeedSaleRateEvidence();
        await Post();Guid category;await using(var db=NewDb()){var c=new Category{Name="New classification"};db.Categories.Add(c);category=c.Id;var p=await db.Products.SingleAsync();p.CategoryId=category;p.Name="Renamed product";p.IsActive=false;(await db.Branches.SingleAsync(x=>x.Id==_branch)).IsActive=false;await db.SaveChangesAsync();}
        Role(AppRoles.FinanceManager,_owner);var r=await ProductReport($"&GroupBy=Category&categoryId={category}");Assert.Single(r.Rows);Assert.Equal("New classification",r.Rows[0].Name);Assert.Equal(40,r.Financials!.OwnerBaseMarginSdg);
        var products=await _client.GetFromJsonAsync<PagedResult<ReportProductChoice>>(ProductReportsUrl+"/products?Search=renamed");Assert.Single(products!.Items);Assert.Equal(_product,products.Items[0].Id);
    }
    [Theory][InlineData("Day",4)][InlineData("Week",2)][InlineData("Month",1)]
    public async Task Product_report_buckets_clip_range_and_keep_empty_periods(string period,int count)
    {
        await Post();var from=SudanMidnight(2026,11,1);var to=SudanMidnight(2026,11,5);
        await using(var db=NewDb()){(await db.SalesInvoices.SingleAsync()).SoldAtUtc=from;await db.SaveChangesAsync();}
        Role(AppRoles.FinanceManager,_owner);var r=await ProductReport("&Period="+period,from,to);Assert.Equal(count,r.Periods.Count);Assert.Equal(from,r.Periods[0].FromUtc);Assert.Equal(to,r.Periods[^1].ToUtc);Assert.Equal(340,r.Periods.Sum(p=>p.Totals.SalesRevenueSdg));
        var excluded=await ProductReport(from:from.AddDays(-1),to:from);Assert.Equal(0,excluded.Totals.NetRevenueSdg);
    }
    [Fact]public async Task Product_report_supports_leap_year_and_rejects_invalid_ranges_and_grouping()
    {
        Role(AppRoles.FinanceManager,_owner);var from=SudanMidnight(2024,1,1);var r=await ProductReport("&Period=Month",from,SudanMidnight(2025,1,1));Assert.Equal(12,r.Periods.Count);Assert.Equal(29,(r.Periods[1].ToUtc-r.Periods[1].FromUtc).TotalDays);
        foreach(var extra in new[]{"&GroupBy=Invalid","&Period=Year","&PageSize=0","&PageNumber=0","&CategoryId="+Guid.Empty})Assert.Equal(HttpStatusCode.BadRequest,(await _client.GetAsync(ProductReportsUrl+ReportQuery(extra:extra))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await _client.GetAsync(ProductReportsUrl+ReportQuery(from,from.AddDays(367)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await _client.GetAsync(ProductReportsUrl+ReportQuery(from,from))).StatusCode);
    }
    [Fact]public async Task Product_report_manager_payment_changes_available_balance_not_sales_profit()
    {
        await Post();Role(AppRoles.FinanceManager,_owner);await CloseLedger(CloseRequest());
        var before=await ProductReport();
        var accountBefore = (await _client.GetFromJsonAsync<ManagerAccountDto>(Ledger))!;
        var payment = await _client.PostAsJsonAsync(Ledger + "/payments", Payment(10));
        Assert.Equal(HttpStatusCode.OK, payment.StatusCode);
        var accountAfter = (await _client.GetFromJsonAsync<ManagerAccountDto>(Ledger))!;
        Assert.Equal(accountBefore.AvailableSdg - 10, accountAfter.AvailableSdg);
        Assert.Equal(accountBefore.EntitlementSdg, accountAfter.EntitlementSdg);
        var after = await ProductReport();
        Assert.Equal(before.Totals, after.Totals);
        Assert.Equal(before.BranchExpensesSdg, after.BranchExpensesSdg);
        Assert.Equal(before.BranchNetProfitSdg, after.BranchNetProfitSdg);
    }
}
