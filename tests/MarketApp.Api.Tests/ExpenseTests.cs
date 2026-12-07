using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Accounting;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Api.Tests;

// Batch 4: BR-EXP-01..09.
public sealed partial class SalesApiTests
{
    private CreateExpenseDto General(decimal amount, string note = "Cleaning supplies") => new()
    {
        ClientExpenseId = Guid.NewGuid(), Amount = amount, Category = "Other",
        OccurredAtUtc = DateTime.UtcNow.AddMinutes(-1), Description = note
    };

    [Fact]
    public async Task Branch_manager_records_general_drawer_expenses_without_approval()
    {
        // Sellers cannot record expenses.
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync(Base + "/expenses", General(10))).StatusCode);
        Role(AppRoles.BranchManager, _manager);
        // BR-EXP-01: one kind only for the manager.
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(Base + "/expenses", Expense(10))).StatusCode);
        var rent = General(10); rent.Category = "Rent";
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(Base + "/expenses", rent)).StatusCode);
        var expense = await PostExpense(General(40));
        Assert.True(expense.PaidFromDrawer);  // the manager pays from the drawer unless he says otherwise
        var own = General(25); own.PaidFromDrawer = false;
        Assert.False((await PostExpense(own)).PaidFromDrawer);
        var preview = await Preview();
        Assert.Equal((1, 40m), (preview.ExpensesCount, preview.DrawerExpenses));
    }

    [Fact]
    public async Task Branch_rent_is_hidden_from_the_manager()
    {
        Role(AppRoles.FinanceManager, _owner);
        var rent = General(500, "إيجار ديسمبر"); rent.Category = "Rent";
        await PostExpense(rent);
        Role(AppRoles.BranchManager, _manager);
        await PostExpense(General(30));
        var managerView = (await _client.GetFromJsonAsync<PagedResult<ExpenseDto>>(Base + "/expenses"))!;
        Assert.Equal("Other", Assert.Single(managerView.Items).Category);
        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(2, (await _client.GetFromJsonAsync<PagedResult<ExpenseDto>>(Base + "/expenses"))!.TotalCount);
    }

    [Fact]
    public async Task Rejected_drawer_expense_becomes_the_manager_withdrawal_and_keeps_the_remittance()
    {
        await Post(Paid(PaymentMethod.Cash, 2, 170)); // 340 cash
        Role(AppRoles.BranchManager, _manager);
        var expense = await PostExpense(General(60, "Lunch"));
        Assert.Equal(280m, (await Preview()).ExpectedCash);

        Role(AppRoles.FinanceManager, _owner);
        // BR-EXP-09: money left the drawer, so a plain void is refused.
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(Base + $"/expenses/{expense.Id}/void",
            new VoidExpenseDto { Reason = "Personal" })).StatusCode);
        var convert = new ConvertExpenseDto { Reason = "غداء شخصي وليس مصروف فرع" };
        var response = await _client.PostAsJsonAsync(Base + $"/expenses/{expense.Id}/convert-to-withdrawal", convert);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var converted = (await response.Content.ReadFromJsonAsync<ExpenseDto>())!;
        Assert.NotNull(converted.VoidedAtUtc); Assert.NotNull(converted.ConvertedToWithdrawalId);
        Assert.Equal(converted.ConvertedToWithdrawalId, (await (await _client.PostAsJsonAsync(Base + $"/expenses/{expense.Id}/convert-to-withdrawal", convert))
            .Content.ReadFromJsonAsync<ExpenseDto>())!.ConvertedToWithdrawalId);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(Base + $"/expenses/{expense.Id}/convert-to-withdrawal",
            new ConvertExpenseDto { Reason = "Another reason" })).StatusCode);

        var withdrawal = (await _client.GetFromJsonAsync<WithdrawalDto>($"/api/withdrawals/{converted.ConvertedToWithdrawalId}"))!;
        Assert.Equal((WithdrawalStatus.Approved, 60m, true, true), (withdrawal.Status, withdrawal.Amount, withdrawal.PaidFromDrawer, withdrawal.IsAdvance));
        Assert.Equal(-60m, (await _client.GetFromJsonAsync<ManagerAccountDto>(Ledger))!.AvailableSdg);
        // BR-EXP-03: it no longer lowers the branch net, and the cash due does not move.
        Role(AppRoles.BranchManager, _manager);
        var preview = await Preview();
        Assert.Equal((0m, 60m, 280m), (preview.DrawerExpenses, preview.DrawerWithdrawals, preview.ExpectedCash));
    }

    [Fact]
    public async Task Converting_a_closed_expense_does_not_count_it_twice()
    {
        await Post(Paid(PaymentMethod.Cash, 2, 170));
        Role(AppRoles.BranchManager, _manager);
        var expense = await PostExpense(General(60));
        var closing = await Close(new SubmitDailyClosingDto { ClientClosingId = Guid.NewGuid(), CountedCash = 280 });
        Role(AppRoles.FinanceManager, _owner);
        var converted = (await (await _client.PostAsJsonAsync(Base + $"/expenses/{expense.Id}/convert-to-withdrawal",
            new ConvertExpenseDto { Reason = "Personal purchase" })).Content.ReadFromJsonAsync<ExpenseDto>())!;
        var withdrawal = await NewDbScalar(db => db.WithdrawalRequests.SingleAsync(w => w.Id == converted.ConvertedToWithdrawalId));
        Assert.Equal(closing.Id, withdrawal.DailyClosingId);
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal((0m, 0m), ((await Preview()).DrawerWithdrawals, (await Preview()).DrawerExpenses));
    }

    [Fact]
    public async Task One_register_lists_branch_and_owner_expenses()
    {
        Role(AppRoles.BranchManager, _manager);
        await PostExpense(General(40));
        Role(AppRoles.FinanceManager, _owner);
        var owner = await _client.PostAsJsonAsync("/api/stakeholder-expenses", new CreateStakeholderExpenseDto
        {
            ClientExpenseId = Guid.NewGuid(), Category = "Other", Amount = 900, OccurredAtUtc = DateTime.UtcNow.AddMinutes(-2),
            Description = "Customs clearance"
        });
        Assert.True(owner.IsSuccessStatusCode, await owner.Content.ReadAsStringAsync());
        var all = (await _client.GetFromJsonAsync<PagedResult<ExpenseRegisterRowDto>>("/api/expenses"))!;
        Assert.Equal(new[] { "Branch", "Owner" }, all.Items.Select(x => x.ChargedTo).OrderBy(x => x));
        var ownerOnly = (await _client.GetFromJsonAsync<PagedResult<ExpenseRegisterRowDto>>("/api/expenses?ChargedTo=Owner"))!;
        Assert.Equal(900m, Assert.Single(ownerOnly.Items).Amount);
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync("/api/expenses")).StatusCode);
    }
}
