using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Api.Tests;

// Batch 2: BR-FIN-07 payment split and BR-CLS-01..10 daily closing.
public sealed partial class SalesApiTests
{
    private CreateSaleDto Paid(PaymentMethod method, decimal quantity = 2, decimal price = 170, decimal? cash = null, string? reference = null)
    {
        var request = Request(quantity, price);
        request.Payment = new() { Method = method, CashAmount = cash, BankakReference = reference };
        return request;
    }
    private async Task<DailyClosingPreviewDto> Preview()
    {
        var response = await _client.GetAsync(Base + "/daily-closings/preview");
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<DailyClosingPreviewDto>())!;
    }
    private async Task<DailyClosingDto> Close(SubmitDailyClosingDto request, HttpStatusCode expected = HttpStatusCode.Created)
    {
        var response = await _client.PostAsJsonAsync(Base + "/daily-closings", request);
        Assert.True(response.StatusCode == expected, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<DailyClosingDto>())!;
    }

    [Fact]
    public async Task Sale_records_cash_bankak_and_mixed_payment()
    {
        var cash = await Post(Paid(PaymentMethod.Cash));
        Assert.Equal((PaymentMethod.Cash, 340m, 0m), (cash.PaymentMethod, cash.CashAmount, cash.BankakAmount));
        var bankak = await Post(Paid(PaymentMethod.Bankak, 1, 200, reference: " TX-991 "));
        Assert.Equal((PaymentMethod.Bankak, 0m, 200m, "TX-991"), (bankak.PaymentMethod, bankak.CashAmount, bankak.BankakAmount, bankak.BankakReference));
        var mixed = await Post(Paid(PaymentMethod.Mixed, cash: 100));
        Assert.Equal((PaymentMethod.Mixed, 100m, 240m), (mixed.PaymentMethod, mixed.CashAmount, mixed.BankakAmount));
        await using var db = NewDb();
        var stored = await db.SalesInvoices.SingleAsync(i => i.Id == mixed.Id);
        Assert.Equal((100m, 240m), (stored.CashAmountSdg, stored.BankakAmountSdg));
    }

    [Fact]
    public async Task Invalid_payment_is_rejected_before_any_stock_moves()
    {
        var bad = new List<CreateSaleDto>
        {
            Request(),                                                    // no payment at all
            Paid(PaymentMethod.Mixed),                                    // mixed without the cash part
            Paid(PaymentMethod.Mixed, cash: 340),                         // cash part covers the whole total
            Paid(PaymentMethod.Cash, cash: 100),                          // cash amount outside a mixed payment
            Paid(PaymentMethod.Cash, reference: "TX-1"),                  // Bankak reference on a cash sale
            Paid((PaymentMethod)9),                                       // unknown method
        };
        bad[0].Payment = null;
        foreach (var request in bad)
        {
            var response = await _client.PostAsJsonAsync(Base + "/sales", request);
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
        }
        Assert.Equal(10m, await Stock());
    }

    [Fact]
    public async Task Return_requires_cash_or_bankak_refund()
    {
        var sale = await Post();
        Role(AppRoles.BranchManager, _manager);
        foreach (var method in new PaymentMethod?[] { null, PaymentMethod.Mixed })
        {
            var request = ReturnRequest(sale); request.RefundMethod = method;
            Assert.Equal(HttpStatusCode.BadRequest, (await ReturnSale(sale, request)).StatusCode);
        }
        var ok = ReturnRequest(sale); ok.RefundMethod = PaymentMethod.Bankak;
        var response = await ReturnSale(sale, ok);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var value = (await response.Content.ReadFromJsonAsync<ReturnDto>())!;
        Assert.Equal((PaymentMethod.Bankak, 170m), (value.RefundMethod, value.Refund));
    }

    [Fact]
    public async Task Daily_closing_takes_everything_open_and_measures_the_drawer()
    {
        // BR-CLS-09: finance sets the branch float.
        Role(AppRoles.FinanceManager, _owner);
        var floatResponse = await _client.PutAsJsonAsync($"/api/branches/{_branch}/cash-float", new SetCashFloatDto { CashFloat = 500 });
        Assert.True(floatResponse.IsSuccessStatusCode, await floatResponse.Content.ReadAsStringAsync());
        // Drawer expense counts; a non-drawer expense and a voided drawer expense do not.
        var drawer = Expense(50); drawer.PaidFromDrawer = true; await PostExpense(drawer);
        await PostExpense(Expense(30));
        var voided = Expense(70); voided.PaidFromDrawer = true; var voidedExpense = await PostExpense(voided);
        Assert.True((await _client.PostAsJsonAsync(Base + $"/expenses/{voidedExpense.Id}/void", new VoidExpenseDto { Reason = "Entered twice" })).IsSuccessStatusCode);

        Role(AppRoles.Seller, _seller);
        var cashSale = await Post(Paid(PaymentMethod.Cash));                     // 340 cash
        await Post(Paid(PaymentMethod.Bankak, 1, 200));                          // 200 Bankak
        await Post(Paid(PaymentMethod.Mixed, cash: 100));                        // 100 cash + 240 Bankak
        // A seller can neither see nor submit the closing.
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(Base + "/daily-closings/preview")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync(Base + "/daily-closings",
            new SubmitDailyClosingDto { ClientClosingId = Guid.NewGuid(), CountedCash = 1 })).StatusCode);

        Role(AppRoles.BranchManager, _manager);
        Assert.True((await ReturnSale(cashSale, ReturnRequest(cashSale))).IsSuccessStatusCode); // 170 cash refund

        var preview = await Preview();
        Assert.Equal((3, 1, 1), (preview.SalesCount, preview.ReturnsCount, preview.ExpensesCount));
        Assert.Equal((440m, 440m, 170m, 0m, 50m, 0m, 500m), (preview.CashSales, preview.BankakSales, preview.CashRefunds,
            preview.BankakRefunds, preview.DrawerExpenses, preview.DrawerWithdrawals, preview.CashFloat));
        // BR-CLS-02: cash due = 440 − 170 − 50 = 220; Bankak due = 440; remittance 660.
        Assert.Equal((220m, 440m, 660m), (preview.ExpectedCash, preview.ExpectedBankak, preview.TotalDue));

        // Counted 700 with a float of 500 leaves 200 against 220 expected: a 20 shortage (BR-CLS-04).
        var request = new SubmitDailyClosingDto { ClientClosingId = Guid.NewGuid(), CountedCash = 700, Note = "ورقة 20 ناقصة" };
        var closing = await Close(request);
        Assert.Equal((-20m, 20m, 0m, DailyClosingStatus.Submitted), (closing.CashDifference, closing.Shortage, closing.Surplus, closing.Status));
        Assert.Equal("DC-B1-00001", closing.Number);
        Assert.Equal(660m, closing.Amounts.TotalDue);
        // Replays are idempotent; the same id with other numbers is refused.
        Assert.Equal(closing.Id, (await Close(request, HttpStatusCode.OK)).Id);
        var changed = await _client.PostAsJsonAsync(Base + "/daily-closings",
            new SubmitDailyClosingDto { ClientClosingId = request.ClientClosingId, CountedCash = 720 });
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);

        // BR-CLS-10: nothing is left open, and a later (or late offline) sale goes to the next closing.
        Assert.Equal((0, 0m), ((await Preview()).SalesCount, (await Preview()).TotalDue));
        Role(AppRoles.Seller, _seller);
        var late = await Post(Paid(PaymentMethod.Cash, 1, 150));
        Assert.Null(late.DailyClosingId);
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal((1, 150m), ((await Preview()).SalesCount, (await Preview()).ExpectedCash));

        // Finance cannot submit a branch closing and cannot void an expense a closing already took.
        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync(Base + "/daily-closings",
            new SubmitDailyClosingDto { ClientClosingId = Guid.NewGuid(), CountedCash = 1 })).StatusCode);
        var closedExpense = await NewDbScalar(db => db.BranchExpenses.SingleAsync(e => e.Amount == 50));
        Assert.Equal(closing.Id, closedExpense.DailyClosingId);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(Base + $"/expenses/{closedExpense.Id}/void",
            new VoidExpenseDto { Reason = "Late change" })).StatusCode);

        // BR-CLS-06: the owner confirms receipt; confirming twice is harmless.
        var confirmed = await _client.PostAsJsonAsync($"/api/daily-closings/{closing.Id}/confirm", new ConfirmDailyClosingDto());
        Assert.True(confirmed.IsSuccessStatusCode, await confirmed.Content.ReadAsStringAsync());
        var value = (await confirmed.Content.ReadFromJsonAsync<DailyClosingDto>())!;
        Assert.Equal((DailyClosingStatus.Confirmed, _owner), (value.Status, value.ConfirmedByUserId));
        Assert.True((await _client.PostAsJsonAsync($"/api/daily-closings/{closing.Id}/confirm", new ConfirmDailyClosingDto())).IsSuccessStatusCode);
        var list = (await _client.GetFromJsonAsync<PagedResult<DailyClosingDto>>("/api/daily-closings?Status=2"))!;
        Assert.Equal(closing.Id, Assert.Single(list.Items).Id);
        Assert.Equal(500m, (await NewDbScalar(db => db.Branches.SingleAsync(b => b.Id == _branch))).CashFloatSdg);
    }

    [Fact]
    public async Task Surplus_is_held_until_the_owner_writes_a_review_note()
    {
        await Post(Paid(PaymentMethod.Cash, 1, 150));
        Role(AppRoles.BranchManager, _manager);
        var closing = await Close(new SubmitDailyClosingDto { ClientClosingId = Guid.NewGuid(), CountedCash = 160 });
        Assert.Equal((10m, 0m), (closing.Surplus, closing.Shortage));
        // The manager cannot confirm his own closing.
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync($"/api/daily-closings/{closing.Id}/confirm", new ConfirmDailyClosingDto { Note = "x" })).StatusCode);
        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync($"/api/daily-closings/{closing.Id}/confirm", new ConfirmDailyClosingDto())).StatusCode);
        var ok = await _client.PostAsJsonAsync($"/api/daily-closings/{closing.Id}/confirm", new ConfirmDailyClosingDto { Note = "زيادة من فكة الأمس" });
        Assert.True(ok.IsSuccessStatusCode, await ok.Content.ReadAsStringAsync());
        Assert.Equal("زيادة من فكة الأمس", (await ok.Content.ReadFromJsonAsync<DailyClosingDto>())!.ConfirmationNote);
        // Another branch's manager sees nothing of this branch.
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/branches/{_otherBranch}/daily-closings")).StatusCode);
    }

    private async Task<T> NewDbScalar<T>(Func<MarketApp.Infrastructure.Persistence.AppDbContext, Task<T>> read)
    {
        await using var db = NewDb();
        return await read(db);
    }
}
