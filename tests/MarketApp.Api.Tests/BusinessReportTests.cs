using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Application.Services;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;

// Reports catalog (approved 2026-12-11). Fixture: one sale S 340, B 200, C 160 (1:1 rate) → branch margin 140, owner margin 40.
public sealed partial class SalesApiTests
{
    static string Range(DateTime from, DateTime to) => $"fromUtc={Uri.EscapeDataString(from.ToString("O"))}&toUtc={Uri.EscapeDataString(to.ToString("O"))}";
    static string Around() => Range(DateTime.UtcNow.Date.AddDays(-2), DateTime.UtcNow.Date.AddDays(1));

    [Fact]
    public async Task Owner_net_is_margin_plus_two_thirds_of_branch_net_minus_owner_expenses()
    {
        await SeedSaleRateEvidence(); await Post();
        Role(AppRoles.FinanceManager, _owner);
        await PostExpense(Expense(60));
        var owner = StakeholderExpense(70); owner.BranchId = null; owner.Category = "Other"; await PostStakeholderExpense(owner);
        var r = (await _client.GetFromJsonAsync<OwnerNetDto>("/api/reports/owner-net?" + Around()))!;
        Assert.Equal(40m, r.OwnerMarginSdg);
        Assert.Equal(80m, r.BranchNetSdg);
        Assert.Equal(26.6666m, r.ManagerShareSdg);
        Assert.Equal(53.3334m, r.OwnerShareSdg);
        Assert.Equal(70m, r.OwnerExpensesSdg);
        Assert.Equal(40m + 53.3334m - 70m, r.OwnerNetSdg);
        Assert.False(r.IsFinal);
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync("/api/reports/owner-net?" + Around())).StatusCode);
    }

    [Fact]
    public async Task Period_manager_share_carries_earlier_losses()
    {
        await SeedSaleRateEvidence();
        await Post(); // margin 140 today: cumulative goes from −100 to +40
        Role(AppRoles.FinanceManager, _owner);
        var loss = Expense(100); loss.OccurredAtUtc = DateTime.UtcNow.AddDays(-10); await PostExpense(loss);
        var r = (await _client.GetFromJsonAsync<BranchPerformanceDto>("/api/reports/branches?compare=true&" + Around()))!;
        var row = r.Rows.Single(x => x.BranchId == _branch);
        Assert.Equal(140m, row.BranchNetSdg);
        Assert.Equal(13.3333m, row.ManagerShareSdg); // 1/3 of 40, not of 140
        Assert.Equal(140m - 13.3333m, row.OwnerShareSdg);
        Assert.Equal(40m, row.OwnerMarginSdg);
        Assert.Equal(0m, row.PreviousNetSalesSdg);
    }

    [Fact]
    public async Task Branch_performance_manager_sees_own_branch_without_rent_line_or_owner_margin()
    {
        await SeedSaleRateEvidence(); await Post();
        Role(AppRoles.FinanceManager, _owner);
        var rent = Expense(30); rent.Category = "Rent"; rent.EmployeeUserId = null; rent.Description = "Branch rent"; await PostExpense(rent);
        Role(AppRoles.BranchManager, _manager);
        var json = await _client.GetStringAsync("/api/reports/branches?" + Around());
        Assert.DoesNotContain("ownerMargin", json, StringComparison.OrdinalIgnoreCase);
        var r = (await _client.GetFromJsonAsync<BranchPerformanceDto>("/api/reports/branches?" + Around()))!;
        var row = Assert.Single(r.Rows);
        Assert.Equal(_branch, row.BranchId);
        Assert.Equal(0m, row.VisibleExpensesSdg);   // rent has no line for the manager
        Assert.Equal(110m, row.BranchNetSdg);       // but it is inside the net
        Role(AppRoles.FinanceManager, _owner);
        var f = (await _client.GetFromJsonAsync<BranchPerformanceDto>("/api/reports/branches?" + Around()))!;
        Assert.Equal(30m, f.Rows.Single(x => x.BranchId == _branch).VisibleExpensesSdg);
        Role(AppRoles.Seller, _seller);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync("/api/reports/branches?" + Around())).StatusCode);
    }

    [Fact]
    public async Task Month_close_fixes_the_split_and_settles_the_manager_once()
    {
        var (y, m) = MonthsAgo(4);
        await Post();
        var inside = MonthLock.MonthStartUtc(y, m).AddDays(3);
        await using (var db = NewDb()) { (await db.SalesInvoices.SingleAsync()).SoldAtUtc = inside; await db.SaveChangesAsync(); }
        Role(AppRoles.FinanceManager, _owner);
        var expense = Expense(60); expense.OccurredAtUtc = inside; await PostExpense(expense);
        var closed = (await (await _client.PostAsJsonAsync("/api/month-closes", new CloseMonthDto { Year = y, Month = m })).Content.ReadFromJsonAsync<MonthCloseDto>())!;
        var share = closed.Shares!.Single(s => s.BranchId == _branch);
        Assert.Equal((80m, 26.6666m, 53.3334m, (Guid?)_manager), (share.BranchNetSdg, share.ManagerShareSdg, share.OwnerShareSdg, share.ManagerUserId));
        Assert.Contains("مدير", closed.Shares!.Single(s => s.BranchId == _otherBranch).Note);
        var retry = (await (await _client.PostAsJsonAsync("/api/month-closes", new CloseMonthDto { Year = y, Month = m })).Content.ReadFromJsonAsync<MonthCloseDto>())!;
        Assert.Equal(closed.Shares!.Count, retry.Shares!.Count);
        await using var check = NewDb();
        var entry = Assert.Single(await check.ManagerLedgerEntries.Where(e => e.BranchId == _branch).ToListAsync());
        Assert.Equal(("Settlement", 26.6666m), (entry.Kind, entry.ChangeSdg));
        var account = await check.BranchFinanceAccounts.SingleAsync(a => a.BranchId == _branch);
        Assert.Equal(closed.PeriodEndUtc, DateTime.SpecifyKind(account.ThroughUtc, DateTimeKind.Utc));
        var report = (await _client.GetFromJsonAsync<OwnerNetDto>("/api/reports/owner-net?" + Range(MonthLock.MonthStartUtc(y, m), closed.PeriodEndUtc)))!;
        Assert.True(report.IsFinal);
        Assert.Equal(53.3334m, report.OwnerShareSdg);
    }

    [Fact]
    public async Task Stock_cover_flags_items_that_run_out_soon_and_stays_in_scope()
    {
        await Post();
        Role(AppRoles.BranchManager, _manager);
        var r = (await _client.GetFromJsonAsync<StockCoverDto>("/api/reports/stock-cover?all=true"))!;
        Assert.All(r.Rows, x => Assert.Equal(_branch, x.BranchId));
        var row = r.Rows.Single(x => x.ProductId == _product);
        Assert.True(row.SoldInWindow > 0);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/reports/stock-cover?branchId={_otherBranch}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync("/api/reports/stock-value")).StatusCode);
        Role(AppRoles.FinanceManager, _owner);
        var value = (await _client.GetFromJsonAsync<StockValueDto>("/api/reports/stock-value"))!;
        Assert.True(value.ValueUsd > 0);
    }

    [Fact]
    public async Task Seller_day_summary_counts_only_own_sales_and_no_profit()
    {
        await Post();
        Role(AppRoles.Seller, _seller);
        var json = await _client.GetStringAsync($"/api/reports/my-day/{_branch}");
        Assert.DoesNotContain("baseline", json, StringComparison.OrdinalIgnoreCase);
        var day = (await _client.GetFromJsonAsync<SellerDaySummaryDto>($"/api/reports/my-day/{_branch}"))!;
        Assert.Equal((1, 340m), (day.SalesCount, day.SalesSdg));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/reports/my-day/{_otherBranch}")).StatusCode);
        Role(AppRoles.Seller, _otherSeller);
        Assert.Equal((0, 0m), ((await _client.GetFromJsonAsync<SellerDaySummaryDto>($"/api/reports/my-day/{_branch}"))!.SalesCount, 0m));
    }

    [Fact]
    public async Task Closings_and_today_reports_are_scoped()
    {
        await Post();
        Role(AppRoles.BranchManager, _manager);
        var c = (await _client.GetFromJsonAsync<ClosingReportDto>("/api/reports/closings?" + Around()))!;
        Assert.Single(c.Branches);
        var t = (await _client.GetFromJsonAsync<TodayCompareDto>("/api/reports/today"))!;
        Assert.Single(t.Rows);
        Role(AppRoles.FinanceManager, _owner);
        Assert.True((await _client.GetFromJsonAsync<ClosingReportDto>("/api/reports/closings?" + Around()))!.Branches.Count >= 2);
    }

    [Fact]
    public async Task Product_report_filters_and_groups_by_seller_and_payment()
    {
        await Post();
        Role(AppRoles.FinanceManager, _owner);
        var bySeller = await ProductReport("&GroupBy=Seller");
        Assert.Equal(_seller, Assert.Single(bySeller.Rows).Id);
        var byPayment = await ProductReport("&GroupBy=Payment");
        Assert.Single(byPayment.Rows);
        Assert.Equal(0m, (await ProductReport($"&SellerId={_otherSeller}")).Totals.NetRevenueSdg);
        Assert.Null((await ProductReport($"&SellerId={_seller}")).BranchExpensesSdg); // a seller filter never allocates branch expenses
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync(ProductReportsUrl + ReportQuery(extra: "&Payment=Card"))).StatusCode);
    }
}
