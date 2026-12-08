using System.Security.Claims;
using MarketApp.Web.Services;

namespace MarketApp.Web.Tests;

public sealed partial class PortalWebTests
{
    [Theory]
    [InlineData("Stakeholder,FinanceManager,SystemAdmin", true)]
    [InlineData("Stakeholder,FinanceManager", false)]
    [InlineData("SystemAdmin", true)]
    public void Owner_with_system_admin_sees_users_in_the_owner_sidebar(string roles, bool sees)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(roles.Split(',').Select(r => new Claim(ClaimTypes.Role, r)), "Test"));
        var persona = AdminNavigation.For(user);
        Assert.Equal(roles.StartsWith("Stakeholder") ? "owner" : "admin", persona.Key);
        Assert.Equal(sees, persona.Sections.SelectMany(s => s.Items).Any(i => i.Url == "users"));
    }
}
