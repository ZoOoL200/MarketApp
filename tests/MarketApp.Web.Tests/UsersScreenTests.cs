using MarketApp.Web.Components.Layout;
using MarketApp.Web.Components.Pages;
using MarketApp.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace MarketApp.Web.Tests;

public sealed partial class PortalWebTests
{
    private static readonly string[] OwnerAdmin = ["Stakeholder", "SystemAdmin", "PurchasingManager", "WarehouseOperator", "FinanceManager", "SystemAuditor"];

    private static object UsersApi(HttpRequestMessage r)
    {
        var now = DateTime.UtcNow;
        object U(string name, string user, string[] roles, Guid[] branches, bool active, DateTime? last) => new
        {
            id = Guid.NewGuid(), userName = user, fullName = name, email = user + "@example.test", isActive = active, emailConfirmed = true,
            createdAtUtc = now.AddMonths(-2), roles, branchIds = branches, lastLoginAtUtc = last
        };
        return r.RequestUri!.AbsolutePath switch
        {
            "/api/users/assignment-branches" => Paged(new { id = Bahri, name = "فرع بحري", isActive = true }, new { id = Souq, name = "فرع السوق العربي", isActive = true }),
            "/api/users" => Paged(
                U("محمد الاستاذ", "owner", ["FinanceManager", "Stakeholder", "SystemAdmin"], [], true, now),
                U("أحمد عثمان", "ahmed.b", ["BranchManager", "Seller"], [Bahri], true, now.AddHours(-3)),
                U("الطاهر بشير", "taher", ["WarehouseOperator"], [], true, now.AddDays(-1)),
                U("عمر بابكر", "omar", ["Seller"], [Souq], false, null)),
            _ => OwnerApi(r)
        };
    }

    [Fact]
    public async Task Users_screen_lists_roles_places_last_login_and_quick_suspend()
    {
        using var stub = new ApiStub { Respond = UsersApi };
        var html = await RenderScope<UserWorkspace>(stub, OwnerAdmin);
        Assert.Contains("المالك · يدير المستخدمين", html);
        Assert.Contains("مدير الفرع، بائع", html);
        Assert.Contains("فرع بحري", html);
        Assert.Contains("المخزن المركزي", html);         // central keeper without a branch
        Assert.Contains("لم يدخل بعد", html);
        Assert.Contains("موقوف", html);
        Assert.Contains(">إيقاف<", html);
        Assert.Contains(">تفعيل<", html);                 // the suspended seller can be reactivated
        Assert.Contains("4 حساب", html);
        Assert.Contains("رمز استعادة", html);               // issued by the system admin, no e-mail
        Assert.DoesNotContain("تعذر", html);
        Write(await RenderScope<MainLayout>(stub, OwnerAdmin, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<UserWorkspace>(0); b.CloseComponent(); }) } }, uri: "/users"), "users");
    }
}
