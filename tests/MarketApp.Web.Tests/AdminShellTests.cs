using System.Security.Claims;
using MarketApp.Web.Components.Layout;
using MarketApp.Web.Services;
using Microsoft.AspNetCore.Components;

namespace MarketApp.Web.Tests;

public sealed partial class PortalWebTests
{
    private static Task<string> RenderShell(ApiStub stub, string[] roles) =>
        RenderScope<MainLayout>(stub, roles, new() { { "Body", (RenderFragment)(b => b.AddMarkupContent(0, "<h1>محتوى الصفحة</h1>")) } });

    // An owner account holds the observer role plus every operational role (see OwnerAccess).
    private static readonly string[] Owner = ["Stakeholder", "PurchasingManager", "WarehouseOperator", "FinanceManager", "SystemAuditor"];

    private static ClaimsPrincipal Principal(params string[] roles) =>
        new(new ClaimsIdentity(roles.Select(r => new Claim(ClaimTypes.Role, r)), "Test"));

    [Fact]
    public async Task Owner_shell_uses_the_designed_sections_and_shows_the_rate_chip()
    {
        using var stub = new ApiStub { Respond = r => r.RequestUri!.AbsolutePath == "/api/finance/exchange-rates/current"
            ? new { version = 3, rate = new { version = 3, sdgPerUsd = 2450m, reason = "test", approvedAtUtc = DateTime.UtcNow, approvedByUserId = Guid.NewGuid() } }
            : new { items = Array.Empty<object>(), totalCount = 0, pageNumber = 1, pageSize = 100 } };
        var html = await RenderShell(stub, Owner);
        Assert.Contains("ود الاستاذ", html);
        foreach (var section in new[] { "الإدارة", "المخزون", "المشتريات", "الإعدادات والرقابة" }) Assert.Contains(section, html);
        Assert.Contains("صندوق الموافقات", html);
        Assert.Contains("2,450 ج.س", html);
        Assert.Contains("محتوى الصفحة", html);
        Assert.Contains("data-theme-toggle", html);
        Write(html, "owner");
    }

    [Fact]
    public async Task Manager_shell_hides_finance_rate_and_owner_sections()
    {
        using var stub = new ApiStub();
        var html = await RenderShell(stub, ["BranchManager"]);
        Assert.Contains("مخزون الفرع", html);
        Assert.Contains("فواتير الفرع", html);
        Assert.DoesNotContain("صندوق الموافقات", html);
        Assert.DoesNotContain("سجل التدقيق", html);
        Assert.DoesNotContain(stub.Requests, r => r.Path.Contains("exchange-rates"));
        Write(html, "manager");
    }

    [Theory]
    [InlineData("Stakeholder")]
    [InlineData("Stakeholder", "PurchasingManager", "WarehouseOperator", "FinanceManager", "SystemAuditor")]
    [InlineData("BranchManager")]
    [InlineData("FinanceManager")]
    [InlineData("WarehouseOperator")]
    [InlineData("PurchasingManager")]
    [InlineData("SystemAuditor")]
    [InlineData("SystemAdmin")]
    public void Sidebar_only_links_to_pages_the_role_may_open_and_keeps_every_existing_page(params string[] roles)
    {
        var user = Principal(roles);
        var persona = AdminNavigation.For(user);
        var allowed = PortalNavigation.For(MarketApp.Application.Common.Security.OwnerAccess.Effective(user)).Select(i => i.Url).ToHashSet();
        var links = persona.Sections.SelectMany(s => s.Items).Select(i => i.Url).ToArray();
        Assert.All(links.Where(u => u.Length > 0), u => Assert.Contains(u, allowed));
        Assert.Equal(links.Length, links.Distinct().Count());
        Assert.All(allowed.Where(u => u is not ("account" or "notifications")), u => Assert.Contains(u, links));
    }

    [Theory]
    [InlineData("", "الإدارة", "الرئيسية")]
    [InlineData("stock-transfers/5b6c", "المخزون", "التوزيع")]
    [InlineData("exchange-rates?x=1", "الإعدادات والرقابة", "سعر الصرف")]
    public void Breadcrumb_follows_the_sidebar(string path, string section, string page)
    {
        var crumb = AdminNavigation.Crumb(AdminNavigation.For(Principal(Owner)), path);
        Assert.Equal((section, page), crumb);
    }

    // Set MARKETAPP_SHELL_PREVIEW to a folder to keep the rendered shell for a visual check.
    private static void Write(string html, string name)
    {
        var dir = Environment.GetEnvironmentVariable("MARKETAPP_SHELL_PREVIEW");
        if (!string.IsNullOrEmpty(dir)) File.WriteAllText(Path.Combine(dir, $"shell-{name}.html"), html);
    }
}
