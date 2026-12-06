using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Finance;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Api.Tests;

public sealed partial class SalesApiTests
{
    [Fact]
    public async Task Sales_activity_report_checks_role_and_branch_on_server()
    {
        const string path = "/api/sales-reports";
        string Report(Guid id) => $"{path}/{id}?date=2026-11-01&period=month";
        Role(AppRoles.BranchManager, _manager);
        var branches = await _client.GetFromJsonAsync<List<ReportChoice>>(path + "/branches");
        Assert.Equal(_branch, Assert.Single(branches!).Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(Report(_otherBranch))).StatusCode);
        var empty = await _client.GetFromJsonAsync<SalesActivityReport>(Report(_branch));
        Assert.Equal(0, empty!.SalesCount);
        Assert.Equal(30, empty.Days.Count);
        foreach (var role in new[] { AppRoles.Seller, AppRoles.Stakeholder })
        {
            Role(role, _seller);
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(path + "/branches")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(Report(_branch))).StatusCode);
        }
        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync(Report(_otherBranch))).StatusCode);
    }

    [Fact]
    public async Task Sales_activity_report_counts_past_first_page_and_deducts_refund_on_local_return_day()
    {
        await using (var db = NewDb())
            await db.StockBalances.ExecuteUpdateAsync(u => u.SetProperty(b => b.Quantity, 200m));
        var sale = await Post(Request(1, 170));
        for (var i = 0; i < 100; i++) await Post(Request(1, 170));
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(HttpStatusCode.OK, (await ReturnSale(sale, ReturnRequest(sale))).StatusCode);
        var utc = new DateTime(2026, 10, 31, 22, 0, 0, DateTimeKind.Utc);
        await using (var db = NewDb())
        {
            await db.SalesInvoices.ExecuteUpdateAsync(u => u.SetProperty(s => s.SoldAtUtc, utc));
            await db.SalesReturns.ExecuteUpdateAsync(u => u.SetProperty(r => r.CreatedAtUtc, utc.AddDays(1)));
        }
        var path = $"/api/sales-reports/{_branch}?date=2026-11-02&period=";
        var month = await _client.GetFromJsonAsync<SalesActivityReport>(path + "month");
        Assert.Equal(101, month!.SalesCount);
        Assert.Equal(17170m, month.GrossSdg);
        Assert.Equal(170m, month.RefundsSdg);
        Assert.Equal(17000m, month.NetSdg);
        Assert.Equal(101, month.Days[0].SalesCount);
        Assert.Equal(1, month.Days[1].ReturnsCount);
        var day = await _client.GetFromJsonAsync<SalesActivityReport>(path + "day");
        Assert.Equal(-170m, day!.NetSdg);
        Assert.Equal(0, day.SalesCount);
        Assert.Equal(month.Days[1], Assert.Single(day.Days));
    }
}
