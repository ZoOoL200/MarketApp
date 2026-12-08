using MarketApp.Web.Components.Layout;
using MarketApp.Web.Components.Pages;
using MarketApp.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace MarketApp.Web.Tests;

public sealed partial class PortalWebTests
{
    private static readonly string[] AccountantRoles = ["FinanceManager"];

    private static object AccountantApi(HttpRequestMessage r)
    {
        var path = r.RequestUri!.AbsolutePath;
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(MarketApp.Web.Services.WaFormat.Local(now));
        object Closing(string number, Guid branch, int status, decimal difference) => new
        {
            id = Guid.NewGuid(), number, clientClosingId = Guid.NewGuid(), branchId = branch, submittedByUserId = Manager, submittedAtUtc = now.AddHours(-12),
            amounts = new { branchId = branch, lastRecordAtUtc = now.AddHours(-12), expectedCash = 700_000m, expectedBankak = 445_000m },
            countedCash = 700_000m + difference, cashDifference = difference, status
        };
        return path switch
        {
            "/api/finance/exchange-rates/current" => new { version = 1, rate = new { id = Guid.NewGuid(), clientOperationId = Guid.NewGuid(), version = 1, sdgPerUsd = 2450m, approvedAtUtc = now, approvedByUserId = Guid.NewGuid(), approvedByName = "أحمد", reason = "سوق" } },
            "/api/month-closes" => new { closed = new[] { new { id = Guid.NewGuid(), year = 2026, month = 10, periodEndUtc = new DateTime(2026, 10, 31, 22, 0, 0, DateTimeKind.Utc), closedByUserId = Guid.NewGuid(), closedAtUtc = now, note = "" } },
                lockedBeforeUtc = new DateTime(2026, 10, 31, 22, 0, 0, DateTimeKind.Utc), nextYear = 2026, nextMonth = 11, canCloseNext = true, nextClosableAtUtc = new DateTime(2026, 12, 1, 22, 0, 0, DateTimeKind.Utc) },
            "/api/daily-closings" => Paged(Closing("CL-BH-0512", Bahri, 1, -4_000m), Closing("CL-SQ-0412", Souq, 2, 0m)),
            _ when path.StartsWith("/api/sales-reports/") => new { branchName = "", from = today, through = today, days = new[] { new { day = today, salesCount = 38, grossSdg = 1_240_000m, returnsCount = 0, refundsSdg = 0m } } },
            _ when path.EndsWith("/daily-closings/preview") => new { cashSales = 830_000m, bankakSales = 410_000m, cashRefunds = 0m, bankakRefunds = 0m },
            _ => OwnerApi(r)
        };
    }

    [Fact]
    public async Task Accountant_home_sums_branches_and_lists_closings_to_confirm()
    {
        using var stub = new ApiStub { Respond = AccountantApi };
        var html = await RenderScope<AccountantDashboard>(stub, AccountantRoles);
        Assert.Contains("2,480,000", html);           // two branches × 1,240,000
        Assert.Contains("1,660,000", html);           // open cash
        Assert.Contains("CL-BH-0512", html);
        Assert.Contains("عجز 4,000", html);
        Assert.DoesNotContain("تعذر", html);
        Write(await RenderScope<MainLayout>(stub, AccountantRoles, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<AccountantDashboard>(0); b.CloseComponent(); }) } }, uri: "/"), "accountant-home");
    }

    [Fact]
    public async Task Closings_show_due_amount_difference_and_status()
    {
        using var stub = new ApiStub { Respond = AccountantApi };
        var html = await RenderScope<Closings>(stub, AccountantRoles);
        Assert.Contains("1,145,000 ج.س", html);
        Assert.Contains("عجز 4,000", html);
        Assert.Contains("مطابق", html);
        Assert.Contains("بانتظار التأكيد", html);
        Assert.Contains("مؤكد", html);
        Assert.Contains("آخر شهر مقفل: 10/2026", html);
        Assert.Contains("إقفال شهر 11/2026", html);
        Write(await RenderScope<MainLayout>(stub, AccountantRoles, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<Closings>(0); b.CloseComponent(); }) } }, uri: "/closings"), "closings");
    }
}
