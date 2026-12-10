using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MarketApp.Api.Tests;

public sealed partial class SalesApiTests
{
    [Fact]
    public async Task Administrator_can_assign_and_remove_operational_roles_on_the_same_owner()
    {
        await CreateTestAdministratorAsync();
        await LoginAsTestAdministratorAsync();
        using var scope = _host.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var request = StakeholderRequest();
        request.OperationalRoles = [AppRoles.FinanceManager, AppRoles.WarehouseOperator];
        foreach (string name in request.OperationalRoles)
            if (!await roles.RoleExistsAsync(name))
                Assert.True((await roles.CreateAsync(new IdentityRole<Guid> { Id = Guid.NewGuid(), Name = name })).Succeeded);
        var created = await _client.PostAsJsonAsync(AdminEndpoint, request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var owner = (await created.Content.ReadFromJsonAsync<UserDetailsDto>())!;
        Assert.Equal(3, owner.Roles.Count);
        Assert.Contains(AppRoles.Stakeholder, owner.Roles);
        Assert.All(request.OperationalRoles, role => Assert.Contains(role, owner.Roles));
        var url = $"{AdminEndpoint}/{owner.Id}/operational-roles";
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PutAsJsonAsync(url,
            new UpdateOperationalRolesDto { Roles = [AppRoles.SystemAdmin] })).StatusCode);
        var removed = await _client.PutAsJsonAsync(url, new UpdateOperationalRolesDto { Roles = [] });
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Equal(AppRoles.Stakeholder, Assert.Single((await removed.Content.ReadFromJsonAsync<UserDetailsDto>())!.Roles));
    }

    [Fact]
    public async Task Administrator_can_grant_and_remove_system_admin_on_an_owner_who_then_manages_users()
    {
        var adminId = await CreateTestAdministratorAsync();
        await LoginAsTestAdministratorAsync();
        using var scope = _host.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roles.RoleExistsAsync(AppRoles.FinanceManager))
            Assert.True((await roles.CreateAsync(new IdentityRole<Guid> { Id = Guid.NewGuid(), Name = AppRoles.FinanceManager })).Succeeded);
        var request = StakeholderRequest();
        request.OperationalRoles = [AppRoles.FinanceManager];
        var owner = (await (await _client.PostAsJsonAsync(AdminEndpoint, request)).Content.ReadFromJsonAsync<UserDetailsDto>())!;
        var url = $"{AdminEndpoint}/{owner.Id}/system-admin";

        var granted = await _client.PutAsJsonAsync(url, new SetSystemAdminDto { Enabled = true });
        Assert.Equal(HttpStatusCode.OK, granted.StatusCode);
        Assert.Contains(AppRoles.SystemAdmin, (await granted.Content.ReadFromJsonAsync<UserDetailsDto>())!.Roles);
        // Operational-role changes keep the SystemAdmin grant.
        var kept = await _client.PutAsJsonAsync($"{AdminEndpoint}/{owner.Id}/operational-roles", new UpdateOperationalRolesDto { Roles = [AppRoles.FinanceManager] });
        Assert.Equal(HttpStatusCode.OK, kept.StatusCode);
        Assert.Contains(AppRoles.SystemAdmin, (await kept.Content.ReadFromJsonAsync<UserDetailsDto>())!.Roles);
        // Nobody changes their own SystemAdmin, and only owner accounts are accepted.
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PutAsJsonAsync($"{AdminEndpoint}/{adminId}/system-admin", new SetSystemAdminDto { Enabled = false })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PutAsJsonAsync($"{AdminEndpoint}/{_seller}/system-admin", new SetSystemAdminDto { Enabled = true })).StatusCode);

        // The owner principal keeps SystemAdmin (not stripped as a legacy mix) and can read users.
        _client.DefaultRequestHeaders.Authorization = null;
        Role($"{AppRoles.Stakeholder},{AppRoles.FinanceManager},{AppRoles.SystemAdmin}", owner.Id);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/api/users")).StatusCode);
        // UAT BUG-03: the owner's SystemAdmin grant also covers user writes, not only reads.
        var temporary = await _client.PostAsync($"/api/users/{_seller}/temporary-password", null);
        Assert.Equal(HttpStatusCode.OK, temporary.StatusCode);

        await LoginAsTestAdministratorAsync();
        var removed = await _client.PutAsJsonAsync(url, new SetSystemAdminDto { Enabled = false });
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.DoesNotContain(AppRoles.SystemAdmin, (await removed.Content.ReadFromJsonAsync<UserDetailsDto>())!.Roles);
    }

    [Fact]
    public async Task Mixed_owner_can_perform_finance_but_cannot_use_owner_visibility_to_ship_other_branch_stock()
    {
        var locations = await ScopeLocations();
        Role("Stakeholder,FinanceManager,WarehouseOperator", _owner);
        await ApproveRate(RateRequest(1800));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync("/api/stock-transfers",
            TransferRequest(_location, locations.Central))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync("/api/audit")).StatusCode);
    }

    [Fact]
    public async Task Prior_day_rate_carries_forward_and_intraday_approval_does_not_reprice_completed_sale()
    {
        var initial = await ActivateUsd(1800m);
        // Date the fixture's first approval yesterday. Current-rate lookup must not depend on today's date.
        await using (var seed = NewDb())
            await seed.ExchangeRates.Where(r => r.Id == initial.ExchangeRateId)
                .ExecuteUpdateAsync(set => set.SetProperty(r => r.ApprovedAtUtc, DateTime.UtcNow.Date.AddDays(-1)));
        Role(AppRoles.Seller, _seller);
        var morningRequest = Request(1, 18000m);
        morningRequest.Lines[0].PriceRevision = initial.Rows.Single().Revision;
        var morning = await Post(morningRequest);

        Role(AppRoles.FinanceManager, _owner);
        var next = await ApproveRate(RateRequest(2100m, 1));
        var revised = await UsdPreview();
        Role(AppRoles.Seller, _seller);
        var afternoonRequest = Request(1, 21000m);
        afternoonRequest.Lines[0].PriceRevision = revised.Rows.Single().Revision;
        var afternoon = await Post(afternoonRequest);

        await using var db = NewDb();
        var first = await db.SalesInvoiceLines.SingleAsync(x => x.SalesInvoiceId == morning.Id);
        var second = await db.SalesInvoiceLines.SingleAsync(x => x.SalesInvoiceId == afternoon.Id);
        Assert.Equal(initial.ExchangeRateId, first.ExchangeRateIdSnapshot);
        Assert.Equal(1800m, first.SdgPerUsdSnapshot);
        Assert.Equal(18000m, first.SellingUnitPrice);
        Assert.Equal(next.Id, second.ExchangeRateIdSnapshot);
        Assert.Equal(2100m, second.SdgPerUsdSnapshot);
        Assert.Equal(21000m, second.SellingUnitPrice);
    }
}
