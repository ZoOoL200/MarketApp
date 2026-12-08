using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;

// BR-FIN-09: an owner expense is recorded in its own currency and kept as original, USD and SDG.
public sealed partial class SalesApiTests
{
    [Fact]
    public async Task Owner_expense_keeps_its_currency_with_usd_and_sdg_at_the_rates_used()
    {
        Role(AppRoles.FinanceManager, _owner);
        // SDG before any approved rate: USD stays unknown.
        var early = StakeholderExpense(500); early.BranchId = null; early.Category = "Other";
        var sdg = await PostStakeholderExpense(early);
        Assert.Equal(("SDG", 500m, 500m, (decimal?)null), (sdg.Currency, sdg.Amount, sdg.OriginalAmount, sdg.AmountUsd));
        // A foreign currency needs an approved SDG rate.
        var refused = StakeholderExpense(100); refused.Currency = "USD";
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(StakeholderExpensesUrl, refused)).StatusCode);

        await ApproveRate(RateRequest(2000));
        var usd = StakeholderExpense(100); usd.Currency = "USD"; usd.Category = "Other"; usd.BranchId = null;
        var paidUsd = await PostStakeholderExpense(usd);
        Assert.Equal(("USD", 100m, 1m, 100m, 2000m, 200000m), (paidUsd.Currency, paidUsd.OriginalAmount, paidUsd.CurrencyPerUsd!.Value, paidUsd.AmountUsd!.Value, paidUsd.SdgPerUsd!.Value, paidUsd.Amount));

        // EGP: its rate per USD is required; SDG through USD at today's rate.
        var egp = StakeholderExpense(5000); egp.Currency = "EGP"; egp.Category = "Other"; egp.BranchId = null;
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(StakeholderExpensesUrl, egp)).StatusCode);
        egp.ClientExpenseId = Guid.NewGuid(); egp.CurrencyPerUsd = 50;
        var paidEgp = await PostStakeholderExpense(egp);
        Assert.Equal((100m, 200000m), (paidEgp.AmountUsd!.Value, paidEgp.Amount));

        // SDG after a rate: USD equivalent is stored too. Unknown currencies are refused.
        var later = StakeholderExpense(3000); later.BranchId = null; later.Category = "Other";
        Assert.Equal(1.5m, (await PostStakeholderExpense(later)).AmountUsd);
        var bad = StakeholderExpense(10); bad.Currency = "EUR";
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(StakeholderExpensesUrl, bad)).StatusCode);

        // Totals stay in SDG.
        Assert.Equal(500m + 200000m + 200000m + 3000m, (await StakeholderExpenseList()).ActiveAmount);
        await using var db = NewDb();
        Assert.Equal(4, await db.StakeholderExpenses.CountAsync());
    }
}
