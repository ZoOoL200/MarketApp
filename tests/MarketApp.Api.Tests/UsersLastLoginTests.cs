using System.Net.Http.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Users;
using MarketApp.Domain.Entity.Monitoring;
namespace MarketApp.Api.Tests;
public sealed partial class SalesApiTests
{
    [Fact]
    public async Task Users_list_shows_the_last_successful_sign_in()
    {
        var at = DateTime.UtcNow.AddHours(-2);
        await using (var db = NewDb())
        {
            db.AuditEvents.AddRange(
                new AuditEvent { ActorId = _seller, ActorName = "seller", EntityType = "Access", Action = "LoginSucceeded", OccurredAtUtc = at.AddDays(-1) },
                new AuditEvent { ActorId = _seller, ActorName = "seller", EntityType = "Access", Action = "LoginSucceeded", OccurredAtUtc = at },
                // A later failed attempt or other activity is not a sign-in.
                new AuditEvent { ActorId = _seller, ActorName = "seller", EntityType = "Access", Action = "LoginFailed", OccurredAtUtc = at.AddHours(1) },
                new AuditEvent { ActorId = _seller, ActorName = "seller", EntityType = "SalesInvoice", Action = "Added", OccurredAtUtc = at.AddHours(1) });
            await db.SaveChangesAsync();
        }
        Role(AppRoles.SystemAdmin, _owner);
        var page = (await _client.GetFromJsonAsync<PagedResult<UserDetailsDto>>("/api/users?PageNumber=1&PageSize=100"))!;
        var seller = page.Items.Single(u => u.Id == _seller).LastLoginAtUtc;
        Assert.NotNull(seller);
        Assert.True(Math.Abs((seller!.Value - at).TotalSeconds) < 1);
        Assert.Null(page.Items.Single(u => u.Id == _manager).LastLoginAtUtc);
    }
}
