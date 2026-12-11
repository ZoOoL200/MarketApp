using MarketApp.Application.DTOs.Sales;
using MarketApp.Web.Components.Pages;
namespace MarketApp.Web.Tests;

// Decided 2026-12-11: sales and returns happen in the cashier only; the web shows them.
public sealed partial class PortalWebTests
{
    [Fact]
    public void Web_has_no_new_sale_page()
    {
        Assert.Null(typeof(Sales).Assembly.GetType("MarketApp.Web.Components.Pages.CreateSale"));
    }

    [Fact]
    public async Task Sale_details_are_view_only_for_the_branch_manager()
    {
        var branch = Guid.NewGuid(); var id = Guid.NewGuid();
        var sale = new SaleDto(id, "BH-20261211-001", Guid.NewGuid(), branch, Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow, DateTime.UtcNow, null, 300m, []);
        using var stub = new ApiStub { Respond = r => { Assert.Equal(HttpMethod.Get, r.Method); return sale; } };
        var html = await RenderScope<SaleDetails>(stub, ["BranchManager"], new() { ["BranchId"] = branch, ["SaleId"] = id });
        Assert.Contains("BH-20261211-001", html);
        Assert.Contains("الإرجاع يتم من الكاشير فقط", html);
        Assert.DoesNotContain("تأكيد الإرجاع", html);
        Assert.DoesNotContain("كمية الإرجاع", html);
    }
}
