using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Api.Tests;

public sealed partial class SalesApiTests
{
    [Fact]
    public async Task Manager_expense_requires_finance_and_retries_post_once()
    {
        const string url = "/api/branch-requests";
        var entry = new SubmitBranchRequest(Guid.NewGuid(), "Expense", _branch, null, null, 75m, "Transport");
        Role(AppRoles.Seller, _seller);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync(url, entry)).StatusCode);
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync(url, entry with { BranchId = _otherBranch })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync(url, entry)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync(url, entry)).StatusCode);
        var review = $"{url}/{entry.Id}/review";
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync(review, new ReviewRequest(true))).StatusCode);
        await using var db = NewDb();
        Assert.False(await db.BranchExpenses.AnyAsync(x => x.ClientExpenseId == entry.Id));
        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync(review, new ReviewRequest(true))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync(review, new ReviewRequest(true))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(review, new ReviewRequest(false))).StatusCode);
        Assert.Equal(75m, (await db.BranchExpenses.SingleAsync(x => x.ClientExpenseId == entry.Id)).Amount);
    }

    [Fact]
    public async Task Approved_damage_has_one_movement_and_one_branch_expense()
    {
        var id = Guid.NewGuid();
        var entry = new SubmitBranchRequest(id, "Damage", _branch, _location, _product, 2m, "Broken goods");
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync("/api/branch-requests", entry)).StatusCode);
        Assert.Equal(10m, await Stock());
        Role(AppRoles.FinanceManager, _owner);
        for (int attempt = 0; attempt < 2; attempt++)
            Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync($"/api/branch-requests/{id}/review", new ReviewRequest(true))).StatusCode);
        Assert.Equal(8m, await Stock());
        await using var db = NewDb();
        Assert.Equal(200m, (await db.BranchExpenses.SingleAsync(x => x.ClientExpenseId == id)).Amount);
        var adjustment = await db.StockAdjustments.SingleAsync(x => x.ClientAdjustmentId == id);
        Assert.Single(await db.StockMovements.Where(x => x.StockAdjustmentId == adjustment.Id).ToListAsync());
    }

    [Fact]
    public async Task Register_policy_defaults_to_24_and_only_finance_can_shorten_it()
    {
        const string path = "/api/branch-requests/policy";
        Role(AppRoles.Seller, _seller);
        Assert.Equal(24, (await _client.GetFromJsonAsync<RegisterPolicyDto>(path))!.Hours);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync(path, new RegisterPolicyDto(6))).StatusCode);
        Role(AppRoles.FinanceManager, _owner);
        foreach (int invalid in new[] { 0, 25 })
            Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(path, new RegisterPolicyDto(invalid))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync(path, new RegisterPolicyDto(6))).StatusCode);
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(6, (await _client.GetFromJsonAsync<RegisterPolicyDto>(path))!.Hours);
    }
}
