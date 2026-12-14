using MarketApp.Web.Components.Shared;
using MarketApp.Web.Services;

namespace MarketApp.Web.Tests;

public sealed partial class PortalWebTests
{
    [Fact]
    public async Task Bell_is_a_dropdown_button_not_a_link_to_the_centre()
    {
        using var stub = new ApiStub { Respond = _ => new { unread = 3, unacknowledged = 1 } };
        var html = await RenderScope<NotificationBell>(stub, ["BranchManager"]);
        Assert.Matches(@"<button[^>]*class=""notification-bell wa-icon-button""[^>]*aria-expanded=""false""", html);
        Assert.DoesNotContain("href=\"/notifications\"", html);
        Assert.Contains(">3</span>", html);
        Assert.Equal("/api/notifications/counts", Assert.Single(stub.Requests).Path);
    }

    [Theory]
    [InlineData("BranchManager")]
    [InlineData("FinanceManager")]
    [InlineData("WarehouseOperator")]
    [InlineData("PurchasingManager")]
    [InlineData("SystemAuditor")]
    [InlineData("SystemAdmin")]
    [InlineData("Stakeholder", "PurchasingManager", "WarehouseOperator", "FinanceManager", "SystemAuditor")]
    public void Notifications_centre_is_in_the_sidebar_but_not_the_bottom_bar(params string[] roles)
    {
        var persona = AdminNavigation.For(Principal(roles));
        var first = persona.Sections[0].Items.Select(i => i.Url).ToArray();
        Assert.Equal("notifications", first[^1]);
        Assert.DoesNotContain(AdminNavigation.Bottom(persona), i => i.Url == "notifications");
    }

    [Theory]
    [InlineData(0.5, "الآن")]
    [InlineData(5, "منذ 5 دقائق")]
    [InlineData(2 * 60, "منذ ساعتين")]
    [InlineData(25 * 60, "منذ يوم")]
    [InlineData(15 * 24 * 60, "UTC")]
    public void Dropdown_time_is_short_and_readable(double minutesAgo, string expected)
    {
        var now = new DateTime(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
        Assert.Contains(expected, NotificationBell.Ago(now.AddMinutes(-minutesAgo), now));
    }
}
