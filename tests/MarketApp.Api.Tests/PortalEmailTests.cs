using MarketApp.Application.DTOs.Authentication;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MarketApp.Api.Tests;

public sealed partial class SalesApiTests
{
    [Fact]
    public async Task Verification_email_link_round_trips_its_token()
    {
        using var scope = _host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(_seller.ToString()))!;
        user.EmailConfirmed = false;
        Assert.True((await users.UpdateAsync(user)).Succeeded);
        var sender = new PortalEmailCapture();
        var service = new EmailVerificationService(users, sender, PortalEmailConfiguration());
        await service.RequestAsync(user.Id);
        var query = PortalLinkQuery(sender.Body, "/account/confirm-email");
        Assert.True(await service.ConfirmAsync(new ConfirmEmailRequestDto
        {
            UserId = Guid.Parse(query["userId"].ToString()), Token = query["token"].ToString()
        }));
        Assert.True((await users.FindByIdAsync(user.Id.ToString()))!.EmailConfirmed);
    }

    [Fact]
    public async Task Password_email_link_resets_password_and_cannot_be_reused()
    {
        using var scope = _host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(_seller.ToString()))!;
        user.EmailConfirmed = true;
        Assert.True((await users.UpdateAsync(user)).Succeeded);
        var sender = new PortalEmailCapture();
        var service = new PasswordRecoveryService(users, sender, NullLogger<PasswordRecoveryService>.Instance, PortalEmailConfiguration());
        await service.RequestAsync(user.UserName!);
        var query = PortalLinkQuery(sender.Body, "/account/reset-password");
        var request = new ResetPasswordRequestDto { UserId = user.Id, Token = query["token"].ToString(), NewPassword = "5678", ConfirmPassword = "5678" };
        Assert.True(await service.ResetAsync(request));
        Assert.False(await service.ResetAsync(request));
        Assert.True(await users.CheckPasswordAsync(user, "5678"));
    }

    private static IConfiguration PortalEmailConfiguration() => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?> { ["WebApp:PublicUrl"] = "https://web.example.test/" }).Build();

    private static Dictionary<string, Microsoft.Extensions.Primitives.StringValues> PortalLinkQuery(string body, string path)
    {
        var link = body.Split('\n').Single(line => line.StartsWith("https://", StringComparison.Ordinal));
        var uri = new Uri(link);
        Assert.Equal("web.example.test", uri.Host);
        Assert.Equal(path, uri.AbsolutePath);
        return QueryHelpers.ParseQuery(uri.Query);
    }

    private sealed class PortalEmailCapture : IApplicationEmailSender
    {
        public string Body { get; private set; } = "";
        public Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken = default)
        { Body = body; return Task.CompletedTask; }
    }
}
