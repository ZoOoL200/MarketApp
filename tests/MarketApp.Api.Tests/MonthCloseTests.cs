using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Application.DTOs.Sales;
using VoidExpenseDto = MarketApp.Application.DTOs.Sales.VoidExpenseDto;
using MarketApp.Application.Services;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;

// BR-PRF-11: finance closes a month a day after it ends; nothing dated inside it is accepted afterwards.
public sealed partial class SalesApiTests
{
    private static (int Year, int Month) MonthsAgo(int n)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, SaleReceiptNumber.BranchZone).AddMonths(-n);
        return (local.Year, local.Month);
    }

    [Fact]
    public async Task Month_close_goes_in_order_after_the_month_ends_and_is_finance_only()
    {
        var (y4, m4) = MonthsAgo(4); var (y3, m3) = MonthsAgo(3);
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync("/api/month-closes", new CloseMonthDto { Year = y4, Month = m4 })).StatusCode);
        Role(AppRoles.FinanceManager, _owner);
        var (yNow, mNow) = MonthsAgo(0);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync("/api/month-closes", new CloseMonthDto { Year = yNow, Month = mNow })).StatusCode);
        var closed = await _client.PostAsJsonAsync("/api/month-closes", new CloseMonthDto { Year = y4, Month = m4, Note = "Reviewed" });
        Assert.True(closed.IsSuccessStatusCode, await closed.Content.ReadAsStringAsync());
        Assert.True((await _client.PostAsJsonAsync("/api/month-closes", new CloseMonthDto { Year = y4, Month = m4 })).IsSuccessStatusCode); // retry
        var (y2, m2) = MonthsAgo(2);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync("/api/month-closes", new CloseMonthDto { Year = y2, Month = m2 })).StatusCode); // skips a month
        var status = (await _client.GetFromJsonAsync<MonthCloseStatusDto>("/api/month-closes"))!;
        Assert.Equal((y3, m3, true), (status.NextYear, status.NextMonth, status.CanCloseNext));
        Assert.Equal(MonthLock.MonthStartUtc(y3, m3), status.LockedBeforeUtc);
        await using var db = NewDb();
        Assert.Single(await db.MonthCloses.ToListAsync());
    }

    [Fact]
    public async Task Closed_month_refuses_back_dated_expenses_and_voids_and_holds_its_offline_sales()
    {
        Role(AppRoles.FinanceManager, _owner);
        var (y, m) = MonthsAgo(4);
        var inside = MonthLock.MonthStartUtc(y, m).AddDays(3);
        var old = Expense(50); old.OccurredAtUtc = inside; var oldExpense = await PostExpense(old);
        var oldOwner = StakeholderExpense(70); oldOwner.OccurredAtUtc = inside; var oldOwnerExpense = await PostStakeholderExpense(oldOwner);
        Assert.True((await _client.PostAsJsonAsync("/api/month-closes", new CloseMonthDto { Year = y, Month = m })).IsSuccessStatusCode);

        var late = Expense(10); late.OccurredAtUtc = inside.AddDays(1);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(Base + "/expenses", late)).StatusCode);
        var lateOwner = StakeholderExpense(10); lateOwner.OccurredAtUtc = inside.AddDays(1);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(StakeholderExpensesUrl, lateOwner)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(Base + $"/expenses/{oldExpense.Id}/void", new VoidExpenseDto { Reason = "Entered twice" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(StakeholderExpensesUrl + $"/{oldOwnerExpense.Id}/void", new MarketApp.Application.DTOs.Accounting.VoidStakeholderExpenseDto { Reason = "Entered twice" })).StatusCode);
        await PostExpense(Expense(10)); // today is open

        // An offline sale timed before the lock is held; the manager cannot post it, finance posts it into today.
        await using (var db = NewDb())
        {
            db.MonthCloses.Add(new() { Year = 2099, Month = 1, PeriodEndUtc = DateTime.UtcNow.AddMinutes(-5), ClosedByUserId = _owner, ClosedAtUtc = DateTime.UtcNow, Note = "Test lock" });
            await db.SaveChangesAsync();
        }
        Role(AppRoles.Seller, _seller);
        var offline = Offline(); offline.SoldAtUtc = DateTime.UtcNow.AddMinutes(-10);
        var held = await Held(offline);
        Assert.Contains("مقفل", held.Reason);
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsync(Base + $"/pending-sales/{held.Id}/post", null)).StatusCode);
        Role(AppRoles.FinanceManager, _owner);
        var posted = (await (await _client.PostAsync(Base + $"/pending-sales/{held.Id}/post", null)).Content.ReadFromJsonAsync<PendingOfflineSaleDto>())!;
        Assert.Equal("Posted", posted.Status);
        await using var check = NewDb();
        var invoice = await check.SalesInvoices.SingleAsync(i => i.Id == posted.SalesInvoiceId);
        Assert.True(invoice.SoldAtUtc >= DateTime.UtcNow.AddMinutes(-5));
    }
}
