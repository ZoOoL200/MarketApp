using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MarketApp.Application.Common.Security;

namespace MarketApp.Api.Tests;

public sealed partial class SalesApiTests
{
    [Theory]
    [InlineData("Stakeholder")]
    [InlineData("Stakeholder,FinanceManager,SystemAdmin,BranchManager,PurchasingManager,WarehouseOperator")]
    public async Task Owner_observes_sales_and_summary_but_cannot_mutate_or_read_financial_details(string roles)
    {
        await SeedSaleRateEvidence();
        var sale = await Post();
        Role(roles, _manager); // Assigned branch and legacy mixed-role principal.
        var range = $"?fromUtc={DateTime.UtcNow.AddDays(-1):yyyy-MM-dd}T00:00:00Z&toUtc={DateTime.UtcNow.AddDays(1):yyyy-MM-dd}T00:00:00Z";
        var summary = await _client.GetFromJsonAsync<JsonElement>("/api/owner/profit-summary" + range);
        Assert.Equal(40m, summary.GetProperty("grossProfit").GetDecimal());
        Assert.True(summary.GetProperty("isComplete").GetBoolean());
        Assert.Equal(2, summary.EnumerateObject().Count());
        var observed = await _client.GetFromJsonAsync<JsonElement>($"{Base}/sales/{sale.Id}");
        Assert.Equal(sale.Number, observed.GetProperty("number").GetString());
        Assert.False(observed.TryGetProperty("total", out _));
        Assert.False(observed.GetProperty("lines")[0].TryGetProperty("sellingUnitPrice", out _));
        foreach (var path in new[]{"/api/finance/exchange-rates/current","/api/stock-costs","/api/finance/branches",
            "/api/reports/stakeholder-profit" + range,"/api/product-reports/options","/api/audit","/api/users"})
        {
            Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync(path)).StatusCode);
        }
        foreach (var path in new[]{Base+"/sales",$"{Base}/sales/{sale.Id}/returns",
            "/api/products","/api/categories","/api/branches","/api/inventory-locations","/api/stock-transfers","/api/stakeholder-expenses"})
        {
            Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync(path,new{})).StatusCode);
        }
        Assert.Equal(8, await Stock());
    }
}
