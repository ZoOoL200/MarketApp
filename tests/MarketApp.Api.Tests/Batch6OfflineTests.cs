using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Domain.Entity.Monitoring;
using MarketApp.Domain.Entity.Sales;
using MarketApp.Infrastructure.Monitoring;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;
// Batch 6: BR-SAL-12/13 offline selling and notifications.
public sealed partial class SalesApiTests
{
    private async Task<PendingOfflineSaleDto> Held(SyncSaleDto submission)
    {
        var response = await _client.PostAsJsonAsync(Base + "/sales/sync", submission);
        Assert.True(response.StatusCode == HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<PendingOfflineSaleDto>())!;
    }

    [Fact]
    public async Task Offline_sale_without_stock_is_held_counted_in_closing_and_resolved()
    {
        // Two paid offline sales arrive for 12 units while the branch has 10.
        var big = Offline(quantity: 12); var mixed = Offline(quantity: 11);
        mixed.Sale.Payment = new() { Method = MarketApp.Domain.Enums.PaymentMethod.Mixed, CashAmount = 1000 };
        var held = await Held(big);
        Assert.Equal(("Pending", 2040m, 2040m, 0m), (held.Status, held.TotalSdg, held.CashSdg, held.BankakSdg));
        Assert.Equal(held.Id, (await Held(big)).Id); // Retries stay held.
        var second = await Held(mixed);
        Assert.Equal((1000m, 870m), (second.CashSdg, second.BankakSdg));
        Assert.Equal(10, await Stock());

        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(2, (await _client.GetFromJsonAsync<List<PendingOfflineSaleDto>>(Base + "/pending-sales?status=Pending"))!.Count);
        // BR-SAL-13 + BR-CLS: the paid cash sits in the drawer, set aside like the float, so the closing is not short or over.
        var preview = await Preview();
        Assert.Equal((3040m, 2), (preview.PendingOfflineCash, preview.PendingOfflineSales));
        var closing = await Close(new SubmitDailyClosingDto { ClientClosingId = Guid.NewGuid(), CountedCash = 3040m });
        Assert.Equal(0m, closing.CashDifference);

        // The manager retries once stock arrives; it posts under the original seller.
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsync(Base + $"/pending-sales/{held.Id}/post", null)).StatusCode);
        await using (var db = NewDb()) { (await db.StockBalances.SingleAsync(b => b.InventoryLocationId == _location)).Quantity = 20; await db.SaveChangesAsync(); }
        var posted = (await (await _client.PostAsync(Base + $"/pending-sales/{held.Id}/post", null)).Content.ReadFromJsonAsync<PendingOfflineSaleDto>())!;
        Assert.Equal("Posted", posted.Status); Assert.NotNull(posted.SalesInvoiceId);
        Assert.Equal(8, await Stock());
        Role(AppRoles.Seller, _seller);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync(Base + "/sales/sync", big)).StatusCode); // Now a replay of the posted sale.

        // Only finance voids, with a reason; the record stays.
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync(Base + $"/pending-sales/{second.Id}/void", new VoidPendingSaleDto { Reason = "Customer refunded" })).StatusCode);
        Role(AppRoles.FinanceManager, _owner);
        var voided = (await (await _client.PostAsJsonAsync(Base + $"/pending-sales/{second.Id}/void", new VoidPendingSaleDto { Reason = "Customer refunded" }))
            .Content.ReadFromJsonAsync<PendingOfflineSaleDto>())!;
        Assert.Equal(("Voided", "Customer refunded"), (voided.Status, voided.ResolutionNote));
        Assert.Equal(2, (await _client.GetFromJsonAsync<List<PendingOfflineSaleDto>>("/api/pending-sales"))!.Count);
        await using var check = NewDb();
        Assert.Single(await check.SalesInvoices.ToListAsync());
        var sale = await check.SalesInvoices.SingleAsync(); Assert.Equal((_seller, true), (sale.SoldByUserId, sale.IsOffline));
        // The next closing expects the posted sale's cash; nothing is held any more.
        Role(AppRoles.BranchManager, _manager); var next = await Preview();
        Assert.Equal((0m, 2040m), (next.PendingOfflineCash, next.CashSales));
    }

    [Fact]
    public async Task Cashier_heartbeat_reports_offline_window_and_is_not_audited()
    {
        var register = Guid.NewGuid();
        var request = new RegisterHeartbeatDto { RegisterId = register, Name = "Counter 1", AppVersion = "1.0", PendingSales = 2 };
        var response = await _client.PostAsJsonAsync(Base + "/registers/heartbeat", request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var result = (await response.Content.ReadFromJsonAsync<RegisterHeartbeatResultDto>())!;
        Assert.Equal(24, result.OfflineHours); Assert.Equal(result.ServerTimeUtc.AddHours(24), result.SellUntilUtc);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync(Base + "/registers/heartbeat", request)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync($"/api/branches/{_otherBranch}/registers/heartbeat", request)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(Base + "/registers")).StatusCode); // Sellers don't monitor.
        Role(AppRoles.FinanceManager, _owner);
        var row = Assert.Single((await _client.GetFromJsonAsync<List<CashierRegisterDto>>("/api/registers"))!);
        Assert.Equal(("Counter 1", 2, true, _seller), (row.Name, row.PendingSales, row.Online, row.LastUserId));
        await using var db = NewDb(); Assert.False(await db.AuditEvents.AnyAsync(a => a.EntityType == "CashierRegister"));
    }

    [Fact]
    public async Task Batch_events_notify_the_side_that_acts_next()
    {
        await using var db = NewDb();
        var finance = new IdentityRole<Guid> { Id = Guid.NewGuid(), Name = AppRoles.FinanceManager, NormalizedName = "FINANCEMANAGER" };
        db.Roles.Add(finance); db.UserRoles.Add(new() { RoleId = finance.Id, UserId = _owner }); await db.SaveChangesAsync();
        async Task<(bool Finance, bool Manager, string Title)> Route(string type, string json)
        {
            var a = new AuditEvent { EntityType = type, EntityId = Guid.NewGuid().ToString(), BranchId = _branch, ChangesJson = json };
            var targets = await NotificationRouting.Targets(db, a, default);
            return (targets.ContainsKey(_owner), targets.ContainsKey(_manager), NotificationRouting.Title(a));
        }
        Assert.Equal((true, false, "إقفال يومي بانتظار تأكيد المالية"), await Route("DailyClosing", """{"Status":{"before":null,"after":1}}"""));
        Assert.Equal((false, true, "أعادت المالية الإقفال لإعادة العد"), await Route("DailyClosing", """{"Status":{"before":1,"after":3}}"""));
        Assert.Equal((true, false, "طلب سحب بانتظار موافقة المالية"), await Route("WithdrawalRequest", """{"Status":{"before":null,"after":1}}"""));
        Assert.Equal((false, true, "رفضت المالية طلب السحب"), await Route("WithdrawalRequest", """{"Status":{"before":1,"after":3}}"""));
        Assert.Equal((true, false, "طلب بضاعة جديد من فرع"), await Route("GoodsRequest", """{"Status":{"before":null,"after":"Open"}}"""));
        Assert.Equal((false, true, "جُهِّز طلب البضاعة بتحويل"), await Route("GoodsRequest", """{"Status":{"before":"Open","after":"Fulfilled"}}"""));
        Assert.Equal((true, true, "بيع بدون اتصال معلّق بانتظار المراجعة"), await Route("PendingOfflineSale", """{"Status":{"before":null,"after":"Pending"}}"""));
        Assert.Equal((false, true, "أُلغي بيع معلّق · أعد المبلغ للعميل"), await Route("PendingOfflineSale", """{"Status":{"before":"Pending","after":"Voided"}}"""));
    }
}
