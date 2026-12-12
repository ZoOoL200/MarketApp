using MarketApp.Web.Components.Pages;

namespace MarketApp.Web.Tests;

// Readable document numbers (2026-12-12): lists show the number and search by it.
public sealed partial class PortalWebTests
{
    [Fact]
    public async Task Branch_expenses_show_the_readable_number_and_search_by_it()
    {
        var branch = Guid.NewGuid();
        using var stub = new ApiStub
        {
            Respond = r => r.RequestUri!.AbsolutePath switch
            {
                "/api/finance/branches" => new[] { new { id = branch, name = "الخرطوم" } },
                var p when p == $"/api/branches/{branch}/expenses" => new
                {
                    items = new[] { new { id = Guid.NewGuid(), number = "EX-KRT-20261212-0003", branchId = branch, clientExpenseId = Guid.NewGuid(), category = "Other",
                        amount = 1500m, occurredAtUtc = DateTime.UtcNow, description = "كهرباء", createdByUserId = Guid.NewGuid(), createdAtUtc = DateTime.UtcNow } },
                    totalCount = 1, pageNumber = 1, pageSize = 25
                },
                _ => Array.Empty<object>()
            }
        };
        var html = await RenderScope<BranchExpenses>(stub, ["FinanceManager"]);
        Assert.Contains("EX-KRT-20261212-0003", html);
        Assert.Contains("رقم المصروف (EX-…) أو الوصف", html);
        Assert.Contains(stub.Requests, x => x.Path.StartsWith($"/api/branches/{branch}/expenses?") && x.Path.Contains("Search="));
    }

    [Fact]
    public async Task Distribution_and_closings_search_by_number()
    {
        using (var stub = new ApiStub { Respond = StockApi })
        {
            var html = await RenderScope<StockTransfers>(stub, Owner);
            Assert.Contains("رقم الشحنة، مثل TR-KRT-20261212", html);
            Assert.Contains(stub.Requests, x => x.Path.StartsWith("/api/stock-transfers?") && x.Path.Contains("&Search="));
        }
        using (var stub = new ApiStub { Respond = AccountantApi })
        {
            var html = await RenderScope<Closings>(stub, AccountantRoles);
            Assert.Contains("رقم الإقفال، مثل DC-KRT-20261212", html);
            Assert.Contains(stub.Requests, x => x.Path.StartsWith("/api/daily-closings?") && x.Path.Contains("&Search="));
        }
    }
}
