using MarketApp.Application.Services;
using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Branches;
using MarketApp.Application.DTOs.Finance;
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
        Assert.Equal(DocumentNumber.Format(DocumentNumber.Prefix("DC", "B1", DateTime.UtcNow), 1), closing.Number);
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
    public async Task Surplus_stays_in_the_drawer_as_held_cash_until_finance_releases_it()
    {
        await Post(Paid(PaymentMethod.Cash, 1, 150));
        Role(AppRoles.BranchManager, _manager);
        var closing = await Close(new SubmitDailyClosingDto { ClientClosingId = Guid.NewGuid(), CountedCash = 160 });
        Assert.Equal((10m, 0m), (closing.Surplus, closing.Shortage));
        // The manager cannot confirm his own closing.
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync($"/api/daily-closings/{closing.Id}/confirm", new ConfirmDailyClosingDto())).StatusCode);
        Role(AppRoles.FinanceManager, _owner);
        var ok = await _client.PostAsJsonAsync($"/api/daily-closings/{closing.Id}/confirm", new ConfirmDailyClosingDto());
        Assert.True(ok.IsSuccessStatusCode, await ok.Content.ReadAsStringAsync());
        Assert.Equal(10m, (await NewDbScalar(db => db.Branches.SingleAsync(b => b.Id == _branch))).HeldCashSdg);

        // The next count includes the held 10, so a clean day shows no new surplus.
        Role(AppRoles.Seller, _seller);
        await Post(Paid(PaymentMethod.Cash, 1, 150));
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(10m, (await Preview()).HeldCash);
        var next = await Close(new SubmitDailyClosingDto { ClientClosingId = Guid.NewGuid(), CountedCash = 160 });
        Assert.Equal((0m, 10m), (next.CashDifference, next.Amounts.HeldCash));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync($"/api/branches/{_branch}/held-cash/release",
            new ReleaseHeldCashDto { ClientOperationId = Guid.NewGuid(), Amount = 10, Reason = "Handed to owner" })).StatusCode);

        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync($"/api/branches/{_branch}/held-cash/release",
            new ReleaseHeldCashDto { ClientOperationId = Guid.NewGuid(), Amount = 11, Reason = "Too much" })).StatusCode);
        var release = new ReleaseHeldCashDto { ClientOperationId = Guid.NewGuid(), Amount = 10, Reason = "Handed to owner" };
        var released = await _client.PostAsJsonAsync($"/api/branches/{_branch}/held-cash/release", release);
        Assert.True(released.IsSuccessStatusCode, await released.Content.ReadAsStringAsync());
        Assert.True((await _client.PostAsJsonAsync($"/api/branches/{_branch}/held-cash/release", release)).IsSuccessStatusCode);
        var history = (await _client.GetFromJsonAsync<PagedResult<HeldCashMovementDto>>($"/api/branches/{_branch}/held-cash"))!;
        Assert.Equal(new[] { -10m, 10m }, history.Items.Select(m => m.Change));
        Assert.Equal(0m, (await NewDbScalar(db => db.Branches.SingleAsync(b => b.Id == _branch))).HeldCashSdg);
        // Another branch's manager sees nothing of this branch.
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/branches/{_otherBranch}/daily-closings")).StatusCode);
    }

    [Fact]
    public async Task Returned_closing_opens_its_records_for_a_new_count()
    {
        await Post(Paid(PaymentMethod.Cash, 1, 150));
        Role(AppRoles.BranchManager, _manager);
        var closing = await Close(new SubmitDailyClosingDto { ClientClosingId = Guid.NewGuid(), CountedCash = 100 });
        Assert.Equal(0, (await Preview()).SalesCount);
        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync($"/api/daily-closings/{closing.Id}/return", new ReturnDailyClosingDto())).StatusCode);
        var returned = await _client.PostAsJsonAsync($"/api/daily-closings/{closing.Id}/return", new ReturnDailyClosingDto { Reason = "أعد العد، المبلغ لم يصل" });
        Assert.True(returned.IsSuccessStatusCode, await returned.Content.ReadAsStringAsync());
        Assert.Equal(DailyClosingStatus.Returned, (await returned.Content.ReadFromJsonAsync<DailyClosingDto>())!.Status);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync($"/api/daily-closings/{closing.Id}/confirm", new ConfirmDailyClosingDto())).StatusCode);
        // No ledger deduction for a returned shortage.
        Assert.Equal(0, await NewDbScalar(db => db.ManagerLedgerEntries.CountAsync()));
        Role(AppRoles.BranchManager, _manager);
        var preview = await Preview();
        Assert.Equal((1, 150m), (preview.SalesCount, preview.ExpectedCash));
        var again = await Close(new SubmitDailyClosingDto { ClientClosingId = Guid.NewGuid(), CountedCash = 150 });
        Assert.Equal((0m, DocumentNumber.Format(DocumentNumber.Prefix("DC", "B1", DateTime.UtcNow), 2)), (again.CashDifference, again.Number));
    }

    [Fact]
    public async Task Confirmed_shortage_comes_off_the_manager_balance_before_any_settlement()
    {
        await Post(Paid(PaymentMethod.Cash, 1, 150));
        Role(AppRoles.BranchManager, _manager);
        var closing = await Close(new SubmitDailyClosingDto { ClientClosingId = Guid.NewGuid(), CountedCash = 130 });
        Role(AppRoles.FinanceManager, _owner);
        var confirmed = (await (await _client.PostAsJsonAsync($"/api/daily-closings/{closing.Id}/confirm", new ConfirmDailyClosingDto()))
            .Content.ReadFromJsonAsync<DailyClosingDto>())!;
        Assert.NotNull(confirmed.ShortageLedgerEntryId);
        // BR-PRF-08: the manager sees his balance even before the first settlement.
        Role(AppRoles.BranchManager, _manager);
        var account = (await _client.GetFromJsonAsync<ManagerAccountDto>(Ledger))!;
        Assert.Equal((-20m, (DateTime?)null), (account.AvailableSdg, account.StartUtc));
        var entry = Assert.Single((await _client.GetFromJsonAsync<PagedResult<ManagerEntryDto>>(Ledger + "/entries"))!.Items);
        Assert.Equal(("CashShortage", -20m, closing.Number), (entry.Kind, entry.ChangeSdg, entry.Reference));

        // The first settlement then fixes the start and credits the third on top of the deduction.
        Role(AppRoles.FinanceManager, _owner);
        var credit = await CloseLedger(CloseRequest(1));
        Assert.Equal(50m / 3m, credit.ChangeSdg, 3); // (150 − 100) / 3
        var after = (await _client.GetFromJsonAsync<ManagerAccountDto>(Ledger))!;
        Assert.Equal(credit.ChangeSdg - 20m, after.AvailableSdg);
        Assert.NotNull(after.StartUtc);
    }

    [Fact]
    public async Task Withdrawal_needs_owner_approval_and_an_explicit_advance()
    {
        Role(AppRoles.Seller, _seller);
        var request = new CreateWithdrawalDto { ClientRequestId = Guid.NewGuid(), Amount = 100, PaidFromDrawer = true, Note = "مصاريف شخصية" };
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync(Base + "/withdrawals", request)).StatusCode);
        await Post(Paid(PaymentMethod.Cash, 2, 170));
        Role(AppRoles.BranchManager, _manager);
        var created = await _client.PostAsJsonAsync(Base + "/withdrawals", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var withdrawal = (await created.Content.ReadFromJsonAsync<WithdrawalDto>())!;
        Assert.Equal((DocumentNumber.Format(DocumentNumber.Prefix("WD", "B1", DateTime.UtcNow), 1), WithdrawalStatus.Pending), (withdrawal.Number, withdrawal.Status));
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync(Base + "/withdrawals", request)).StatusCode);
        // A pending withdrawal does not touch the closing yet; the manager cannot approve his own.
        Assert.Equal(0m, (await Preview()).DrawerWithdrawals);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync($"/api/withdrawals/{withdrawal.Id}/approve", new DecideWithdrawalDto())).StatusCode);

        Role(AppRoles.FinanceManager, _owner);
        // UAT BUG-04: the approval list shows the manager's balance, so the inbox can offer the advance.
        var awaiting = (await _client.GetFromJsonAsync<PagedResult<WithdrawalDto>>($"/api/withdrawals?Status={(int)WithdrawalStatus.Pending}"))!;
        Assert.Equal(0m, Assert.Single(awaiting.Items).AvailableBeforeSdg);
        // UAT BUG-02: a finance-only account reads every branch (approvals, closings, branch monitor).
        var branches = await _client.GetAsync("/api/branches");
        Assert.Equal(HttpStatusCode.OK, branches.StatusCode);
        Assert.NotEmpty((await branches.Content.ReadFromJsonAsync<PagedResult<BranchDto>>())!.Items);
        // Balance is 0, so this is an advance (BR-EXP-06): refused until the owner says so.
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync($"/api/withdrawals/{withdrawal.Id}/approve", new DecideWithdrawalDto())).StatusCode);
        var approved = await _client.PostAsJsonAsync($"/api/withdrawals/{withdrawal.Id}/approve", new DecideWithdrawalDto { AllowAdvance = true });
        Assert.True(approved.IsSuccessStatusCode, await approved.Content.ReadAsStringAsync());
        var value = (await approved.Content.ReadFromJsonAsync<WithdrawalDto>())!;
        Assert.Equal((WithdrawalStatus.Approved, true, 0m), (value.Status, value.IsAdvance, value.AvailableBeforeSdg));
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync($"/api/withdrawals/{withdrawal.Id}/reject", new DecideWithdrawalDto { Note = "late" })).StatusCode);
        var account = (await _client.GetFromJsonAsync<ManagerAccountDto>(Ledger))!;
        Assert.Equal(-100m, account.AvailableSdg);

        // BR-CLS-02: the approved drawer withdrawal lowers the cash the manager must remit.
        Role(AppRoles.BranchManager, _manager);
        var preview = await Preview();
        Assert.Equal((100m, 240m, 1), (preview.DrawerWithdrawals, preview.ExpectedCash, preview.WithdrawalsCount));
        var closing = await Close(new SubmitDailyClosingDto { ClientClosingId = Guid.NewGuid(), CountedCash = 240 });
        Assert.Equal(0m, closing.CashDifference);
        Assert.Equal(closing.Id, (await NewDbScalar(db => db.WithdrawalRequests.SingleAsync())).DailyClosingId);

        // Reject needs a reason; the manager can cancel only his own pending request.
        var second = (await (await _client.PostAsJsonAsync(Base + "/withdrawals", new CreateWithdrawalDto
            { ClientRequestId = Guid.NewGuid(), Amount = 50, Note = "سلفة ثانية" })).Content.ReadFromJsonAsync<WithdrawalDto>())!;
        var third = (await (await _client.PostAsJsonAsync(Base + "/withdrawals", new CreateWithdrawalDto
            { ClientRequestId = Guid.NewGuid(), Amount = 30, Note = "طلب ثالث" })).Content.ReadFromJsonAsync<WithdrawalDto>())!;
        var cancelled = await _client.PostAsJsonAsync(Base + $"/withdrawals/{third.Id}/cancel", new { });
        Assert.Equal(WithdrawalStatus.Cancelled, (await cancelled.Content.ReadFromJsonAsync<WithdrawalDto>())!.Status);
        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync($"/api/withdrawals/{second.Id}/reject", new DecideWithdrawalDto())).StatusCode);
        var rejected = await _client.PostAsJsonAsync($"/api/withdrawals/{second.Id}/reject", new DecideWithdrawalDto { Note = "الرصيد سالب" });
        Assert.Equal(WithdrawalStatus.Rejected, (await rejected.Content.ReadFromJsonAsync<WithdrawalDto>())!.Status);
        var pending = (await _client.GetFromJsonAsync<PagedResult<WithdrawalDto>>("/api/withdrawals?Status=1"))!;
        Assert.Empty(pending.Items);
        Assert.Equal(1, await NewDbScalar(db => db.ManagerLedgerEntries.CountAsync()));
    }

    private async Task<T> NewDbScalar<T>(Func<MarketApp.Infrastructure.Persistence.AppDbContext, Task<T>> read)
    {
        await using var db = NewDb();
        return await read(db);
    }
}
