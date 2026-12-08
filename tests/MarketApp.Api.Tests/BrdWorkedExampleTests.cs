using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Domain.Enums;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;

// Phase 8: the BRD section 4 worked example, end to end through the API, at this fixture's prices.
// Rate 2,000 SDG/USD; baseline B = 0.05 USD (100 SDG); cost C = 0.04 USD (80 SDG); sale S = 200 SDG.
// 10 sold, 1 damaged in the branch, branch expense 200, approved withdrawal 100, drawer shortage 20.
//   Branch gross (S − B) × 10 = 1,000; damage at B = −100; expense −200  → branch net 700   (BR-PRF-01/02, BR-DMG-03)
//   Manager third 233.33; balance 233.33 − 100 − 20 = 113.33                          (BR-PRF-03/04, BR-CLS-04)
//   Owner share of branch 466.67; owner margin (B − C) × 11 = 220 SDG = 0.11 USD     (BR-PRF-05, BR-PRF-10)
//   Check: sales 2,000 − cost 11 × 80 − 200 = 920 = 233.33 + 466.67 + 220.
public sealed partial class SalesApiTests
{
    [Fact]
    public async Task Brd_worked_example_splits_branch_net_manager_balance_and_owner_margin()
    {
        await using (var db = NewDb())
        {
            var stock = await db.StockBalances.SingleAsync();
            stock.AverageUnitCostUsd = .04m; stock.Quantity = 11;
            await db.SaveChangesAsync();
        }
        var activation = await ActivateUsd();
        var revision = activation.Rows.Single().Revision;

        // 10 sold at 200, in cash.
        Role(AppRoles.Seller, _seller);
        var sale = Paid(PaymentMethod.Cash, 10, 200); sale.Lines[0].PriceRevision = revision;
        await Post(sale);

        // 1 damaged in the branch, approved by finance: valued at the baseline.
        Role(AppRoles.BranchManager, _manager);
        var damage = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync("/api/branch-requests",
            new SubmitBranchRequest(damage, "Damage", _branch, _location, _product, 1m, "Broken"))).StatusCode);
        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync($"/api/branch-requests/{damage}/review", new ReviewRequest(true))).StatusCode);
        Assert.Equal(0m, await Stock());

        // Branch expense 200 (not from the drawer).
        await PostExpense(Expense(200));

        // Drawer: 2,000 expected, 1,980 counted → shortage 20 on the manager.
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(2000m, (await Preview()).ExpectedCash);
        var closing = await Close(new SubmitDailyClosingDto { ClientClosingId = Guid.NewGuid(), CountedCash = 1980 });
        Role(AppRoles.FinanceManager, _owner);
        Assert.True((await _client.PostAsJsonAsync($"/api/daily-closings/{closing.Id}/confirm", new ConfirmDailyClosingDto())).IsSuccessStatusCode);

        // Settlement: branch net and its split.
        var settle = CloseRequest(1);
        var preview = await PreviewLedger(settle);
        Assert.Equal(700m, preview.CumulativeNetSdg);
        Assert.Equal(700m / 3m, preview.ManagerEntitlementSdg, 2);
        Assert.Equal(1400m / 3m, preview.OwnerBranchEntitlementSdg, 2);
        await CloseLedger(settle);

        // Approved withdrawal 100 (paid by the owner, not from the drawer).
        Role(AppRoles.BranchManager, _manager);
        var created = await _client.PostAsJsonAsync(Base + "/withdrawals",
            new CreateWithdrawalDto { ClientRequestId = Guid.NewGuid(), Amount = 100, PaidFromDrawer = false, Note = "سحب شخصي" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var withdrawal = (await created.Content.ReadFromJsonAsync<WithdrawalDto>())!;
        Role(AppRoles.FinanceManager, _owner);
        var approved = await _client.PostAsJsonAsync($"/api/withdrawals/{withdrawal.Id}/approve", new DecideWithdrawalDto());
        Assert.True(approved.IsSuccessStatusCode, await approved.Content.ReadAsStringAsync());

        Role(AppRoles.BranchManager, _manager);
        var account = (await _client.GetFromJsonAsync<ManagerAccountDto>(Ledger))!;
        Assert.Equal(700m / 3m - 100m - 20m, account.AvailableSdg, 2);

        // Owner margin counts the sold AND the damaged piece (BR-PRF-05).
        Role(AppRoles.FinanceManager, _owner);
        var url = $"/api/reports/stakeholder-profit?fromUtc={Uri.EscapeDataString(DateTime.UtcNow.AddDays(-1).ToString("O"))}&toUtc={Uri.EscapeDataString(DateTime.UtcNow.AddDays(1).ToString("O"))}";
        var owner = (await _client.GetFromJsonAsync<StakeholderProfitDto>(url))!;
        Assert.Equal(.11m, owner.GrossProfitUsd);
        Assert.Equal(220m, owner.GrossProfit);
    }

    [Fact]
    public async Task Count_shortage_is_charged_at_baseline_and_owner_keeps_the_margin_while_a_surplus_costs_nothing()
    {
        await using (var db = NewDb()) { (await db.StockBalances.SingleAsync()).AverageUnitCostUsd = .04m; await db.SaveChangesAsync(); }
        await ActivateUsd();
        // Counted 8 of 10: shortage 2 at B = 100 SDG.
        Role(AppRoles.BranchManager, _manager);
        var count = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync("/api/branch-requests",
            new SubmitBranchRequest(count, "Count", _branch, _location, _product, 8m, "Monthly count", 10m))).StatusCode);
        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync($"/api/branch-requests/{count}/review", new ReviewRequest(true))).StatusCode);
        Assert.Equal(8m, await Stock());
        await using (var db = NewDb())
        {
            var expense = await db.BranchExpenses.SingleAsync(x => x.ClientExpenseId == count);
            Assert.Equal((200m, _branch), (expense.Amount, expense.BranchId));
            Assert.StartsWith("عجز جرد", expense.Description);
        }
        var url = $"/api/reports/stakeholder-profit?fromUtc={Uri.EscapeDataString(DateTime.UtcNow.AddDays(-1).ToString("O"))}&toUtc={Uri.EscapeDataString(DateTime.UtcNow.AddDays(1).ToString("O"))}";
        var owner = (await _client.GetFromJsonAsync<StakeholderProfitDto>(url))!;
        Assert.Equal((.02m, 40m), (owner.GrossProfitUsd, owner.GrossProfit)); // (0.05 − 0.04) × 2

        // Counted 9 of 8: the surplus is added to stock, with no money either way.
        Role(AppRoles.BranchManager, _manager);
        var surplus = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync("/api/branch-requests",
            new SubmitBranchRequest(surplus, "Count", _branch, _location, _product, 9m, "Found one", 8m))).StatusCode);
        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync($"/api/branch-requests/{surplus}/review", new ReviewRequest(true))).StatusCode);
        Assert.Equal(9m, await Stock());
        await using (var db = NewDb()) Assert.False(await db.BranchExpenses.AnyAsync(x => x.ClientExpenseId == surplus));
        owner = (await _client.GetFromJsonAsync<StakeholderProfitDto>(url))!;
        Assert.Equal(.02m, owner.GrossProfitUsd);
    }
}
