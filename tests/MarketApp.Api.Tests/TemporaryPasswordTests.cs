using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Authentication;
using MarketApp.Application.DTOs.Users;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;

// Ahmed 2026-12-08: a forgotten staff password is replaced by a temporary one that the system admin hands over.
public sealed partial class SalesApiTests
{
    private async Task<HttpResponseMessage> SellerLogin(string password)
        => await _client.PostAsJsonAsync("/api/auth/login", new { userName = _seller.ToString(), password });

    [Fact]
    public async Task Admin_gives_staff_a_temporary_password_that_the_staff_member_then_replaces()
    {
        await CreateTestAdministratorAsync();
        await LoginAsTestAdministratorAsync();
        var response = await _client.PostAsync($"/api/users/{_seller}/temporary-password", null);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var temporary = (await response.Content.ReadFromJsonAsync<TemporaryPasswordDto>())!.TemporaryPassword;
        Assert.Equal(10, temporary.Length);
        Assert.DoesNotContain(temporary, c => "01lIoO".Contains(c));
        // Owners and admins are out of reach; they use the e-mail link.
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsync($"/api/users/{_owner}/temporary-password", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.PostAsync($"/api/users/{Guid.NewGuid()}/temporary-password", null)).StatusCode);
        await using (var db = NewDb())
        {
            var audit = await db.AuditEvents.SingleAsync(a => a.Action == "PasswordReset");
            Assert.Equal(_seller.ToString(), audit.EntityId);
            Assert.DoesNotContain(temporary, audit.ChangesJson); // Never logged in clear.
        }

        // The old password stops working; the temporary one works.
        _client.DefaultRequestHeaders.Authorization = null;
        Assert.False((await SellerLogin("pass1234")).IsSuccessStatusCode);
        var login = await SellerLogin(temporary);
        Assert.True(login.IsSuccessStatusCode, await login.Content.ReadAsStringAsync());
        var auth = (await login.Content.ReadFromJsonAsync<AuthResponseDto>())!;

        // The seller replaces it with their own; the admin no longer knows it.
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/auth/change-password",
            new ChangePasswordDto { CurrentPassword = "wrong-one", NewPassword = "mine-1234" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsJsonAsync("/api/auth/change-password",
            new ChangePasswordDto { CurrentPassword = temporary, NewPassword = "mine-1234" })).StatusCode);
        _client.DefaultRequestHeaders.Authorization = null;
        Assert.False((await SellerLogin(temporary)).IsSuccessStatusCode);
        Assert.True((await SellerLogin("mine-1234")).IsSuccessStatusCode);

        // Only a system admin can issue one.
        _client.DefaultRequestHeaders.Authorization = null;
        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsync($"/api/users/{_seller}/temporary-password", null)).StatusCode);
    }
}
