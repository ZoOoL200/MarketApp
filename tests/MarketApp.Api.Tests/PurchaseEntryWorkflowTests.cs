using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Categories;
using MarketApp.Application.DTOs.Purchases;
using MarketApp.Application.DTOs.Stock;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Api.Tests;

public sealed partial class SalesApiTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Entered_usd_survives_approval_and_stock_changes_only_on_receipt(bool historical)
    {
        await ActivateUsd();
        var central = (await ScopeLocations()).Central;
        var req = await PurchaseRequest(central);
        req.InputCurrency = "USD";
        req.Lines.ForEach(l => l.UnitCost = 1.2345m);
        if (historical) req.InvoiceDate = req.InvoiceDate.AddDays(-2);
        Role(AppRoles.PurchasingManager, _owner);
        var created = await _client.PostAsJsonAsync("/api/purchase-invoices", req);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var invoice = (await created.Content.ReadFromJsonAsync<PurchaseInvoiceDto>())!;
        var balances = $"/api/stock/purchase-invoices/{invoice.Id}/balances";
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(balances)).StatusCode);
        Assert.All(invoice.Lines, l => { Assert.Equal(1.2345m, l.UnitCost); Assert.Equal(1.2345m, l.UnitCostUsd); });
        Role(AppRoles.WarehouseOperator, _owner);
        Assert.Equal(0m, Assert.Single((await _client.GetFromJsonAsync<List<PurchaseStockRow>>(balances))!).Quantity);
        await FinishPurchase(invoice.Id);
        Assert.Equal(5m, Assert.Single((await _client.GetFromJsonAsync<List<PurchaseStockRow>>(balances))!).Quantity);
        await using var db = NewDb();
        Assert.Equal(1.2345m, (await db.StockBalances.SingleAsync(b => b.InventoryLocationId == central)).AverageUnitCostUsd);
    }

    [Fact]
    public async Task Purchasing_manages_categories_and_owner_can_only_read_them()
    {
        Role(AppRoles.PurchasingManager, _owner);
        var input = new { name = "أدوات مطبخ" };
        var response = await _client.PostAsJsonAsync("/api/categories", input);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var url = response.Headers.Location!;
        var renamed = new { name = "أدوات المطبخ والمنزل" };
        Assert.Equal(HttpStatusCode.OK, (await _client.PutAsJsonAsync(url, renamed)).StatusCode);

        Role(AppRoles.Stakeholder, _owner);
        Assert.Equal(renamed.name, (await _client.GetFromJsonAsync<CategoryDto>(url))!.Name);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PutAsJsonAsync(url, input)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.DeleteAsync(url)).StatusCode);

        Role(AppRoles.PurchasingManager, _owner);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(url)).StatusCode);
    }
}
