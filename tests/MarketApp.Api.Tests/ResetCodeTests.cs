using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Authentication;
using MarketApp.Application.DTOs.Users;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;

// Ahmed 2026-12-14: no e-mail. The system admin issues a one-time code; the user sets a new password with it.
public sealed partial class SalesApiTests
{
    private async Task<HttpResponseMessage> SellerLogin(string password)
        => await _client.PostAsJsonAsync("/api/auth/login", new { userName = _seller.ToString(), password });

    private Task<HttpResponseMessage> UseCode(string code, string password)
        => _client.PostAsJsonAsync("/api/auth/reset-with-code",
            new ResetWithCodeRequestDto { UserName = _seller.ToString(), Code = code, NewPassword = password, ConfirmPassword = password });

    [Fact]
    public async Task Admin_issues_a_reset_code_that_works_once_and_ends_old_sessions()
    {
        await CreateTestAdministratorAsync();
        await LoginAsTestAdministratorAsync();
        var response = await _client.PostAsync($"/api/users/{_seller}/reset-code", null);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var issued = (await response.Content.ReadFromJsonAsync<ResetCodeDto>())!;
        Assert.Equal(8, issued.Code.Length);
        Assert.DoesNotContain(issued.Code, c => "01OIL".Contains(c));
        Assert.True(issued.ExpiresAtUtc > DateTime.UtcNow.AddMinutes(55));
        Assert.Equal(HttpStatusCode.NotFound, (await _client.PostAsync($"/api/users/{Guid.NewGuid()}/reset-code", null)).StatusCode);
        await using (var db = NewDb())
        {
            var audit = await db.AuditEvents.SingleAsync(a => a.Action == "PasswordResetCodeIssued");
            Assert.Equal(_seller.ToString(), audit.EntityId);
            Assert.DoesNotContain(issued.Code, audit.ChangesJson); // Never logged in clear.
        }

        // The old password keeps working until the code is used; a wrong code changes nothing.
        _client.DefaultRequestHeaders.Authorization = null;
        Assert.True((await SellerLogin("pass1234")).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await UseCode("WRONGCDE", "mine-1234")).StatusCode);
        Assert.True((await SellerLogin("pass1234")).IsSuccessStatusCode);

        // The code (typed in lower case with a dash) sets a new password; the old one stops.
        var typed = issued.Code.ToLowerInvariant().Insert(4, "-");
        Assert.Equal(HttpStatusCode.NoContent, (await UseCode(typed, "mine-1234")).StatusCode);
        Assert.False((await SellerLogin("pass1234")).IsSuccessStatusCode);
        Assert.True((await SellerLogin("mine-1234")).IsSuccessStatusCode);
        // One use only.
        Assert.Equal(HttpStatusCode.BadRequest, (await UseCode(issued.Code, "again-1234")).StatusCode);
        Assert.False((await SellerLogin("again-1234")).IsSuccessStatusCode);
    }

    [Fact]
    public async Task Reset_code_burns_after_five_wrong_tries_and_cannot_be_issued_by_others_or_for_self()
    {
        await CreateTestAdministratorAsync();
        await LoginAsTestAdministratorAsync();
        var issued = (await (await _client.PostAsync($"/api/users/{_seller}/reset-code", null)).Content.ReadFromJsonAsync<ResetCodeDto>())!;
        _client.DefaultRequestHeaders.Authorization = null;
        for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.BadRequest, (await UseCode("WRONGCDE", "mine-1234")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await UseCode(issued.Code, "mine-1234")).StatusCode);
        Assert.True((await SellerLogin("pass1234")).IsSuccessStatusCode);

        // Only a system admin can issue one, and never for their own account.
        await LoginAsTestAdministratorAsync();
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/users/{_owner}/reset-code", null)).StatusCode);
        _client.DefaultRequestHeaders.Authorization = null;
        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsync($"/api/users/{_seller}/reset-code", null)).StatusCode);
    }

    [Fact]
    public async Task Owner_issues_codes_for_staff_only_and_lists_only_staff()
    {
        await CreateTestAdministratorAsync();
        await LoginAsTestAdministratorAsync();
        // An owner who is not a system admin (the real setup: Ahmed administers, the owner owns).
        var created = await _client.PostAsJsonAsync("/api/admin/stakeholders", StakeholderRequest());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var ownerId = (await created.Content.ReadFromJsonAsync<UserDetailsDto>())!.Id;
        var login = await _client.PostAsJsonAsync("/api/auth/login", new { userName = "createdowner", password = "OwnerTest123!" });
        Assert.True(login.IsSuccessStatusCode, await login.Content.ReadAsStringAsync());
        var auth = (await login.Content.ReadFromJsonAsync<AuthResponseDto>())!;
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        // Staff can get a code; the owner never for self, another owner or the admin.
        var ok = await _client.PostAsync($"/api/users/{_seller}/reset-code", null);
        Assert.True(ok.IsSuccessStatusCode, await ok.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsync($"/api/users/{ownerId}/reset-code", null)).StatusCode);
        Guid adminId;
        await using (var db = NewDb()) adminId = (await db.Users.SingleAsync(u => u.UserName == "testadmin")).Id;
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsync($"/api/users/{adminId}/reset-code", null)).StatusCode);

        // The list shows staff only: no owner, no admin, no self.
        var list = await _client.GetAsync("/api/reset-code-targets?PageNumber=1&PageSize=50");
        Assert.True(list.IsSuccessStatusCode, await list.Content.ReadAsStringAsync());
        var page = (await list.Content.ReadFromJsonAsync<MarketApp.Application.Common.PagedResult<ResetTargetDto>>())!;
        Assert.Contains(page.Items, t => t.Id == _seller);
        Assert.DoesNotContain(page.Items, t => t.Id == ownerId || t.Id == adminId);
        Assert.All(page.Items, t => Assert.DoesNotContain(AppRoles.Stakeholder, t.Roles));

        // The system admin sees everyone but themselves, and can reset the owner.
        await LoginAsTestAdministratorAsync();
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/users/{ownerId}/reset-code", null)).StatusCode);
        var all = (await (await _client.GetAsync("/api/reset-code-targets?PageNumber=1&PageSize=50")).Content
            .ReadFromJsonAsync<MarketApp.Application.Common.PagedResult<ResetTargetDto>>())!;
        Assert.Contains(all.Items, t => t.Id == ownerId);
        Assert.DoesNotContain(all.Items, t => t.Id == adminId);
    }
}
