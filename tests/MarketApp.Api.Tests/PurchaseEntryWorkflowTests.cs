using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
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
        if (historical)
        {
            Assert.Equal("PendingApproval", invoice.CurrencyStatus);
            Assert.Null(invoice.TotalAmount);
            Assert.All(invoice.Lines, l => { Assert.Null(l.UnitCost); Assert.Equal(1.2345m,l.EnteredUsd); });
            Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsync($"/api/purchase-invoices/{invoice.Id}/post", null)).StatusCode);
            Role(AppRoles.FinanceManager, _owner);
            var approved = await _client.PostAsJsonAsync($"{PurchaseCostsUrl}/{invoice.Id}/approve-currency", HistoricalApproval(1300));
            Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        }
        Role(AppRoles.WarehouseOperator, _owner);
        Assert.Equal(0m, Assert.Single((await _client.GetFromJsonAsync<List<PurchaseStockRow>>(balances))!).Quantity);
        await FinishPurchase(invoice.Id);
        Assert.Equal(5m, Assert.Single((await _client.GetFromJsonAsync<List<PurchaseStockRow>>(balances))!).Quantity);
        await using var db = NewDb();
        var costs = await db.PurchaseCurrencyLines.ToListAsync();
        Assert.Equal(2, costs.Count);
        Assert.All(costs, cost => {
            Assert.Equal(1.2345m, cost.UnitCostUsd);
            Assert.Equal(1.2345m * (historical ? 1300m : 2000m), cost.UnitCostSdg);
        });
    }

    [Fact]
    public async Task Purchasing_can_add_a_category_without_edit_or_delete_rights()
    {
        Role(AppRoles.PurchasingManager, _owner);
        var input = new { name = "أدوات مطبخ" };
        var response = await _client.PostAsJsonAsync("/api/categories", input);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var url = response.Headers.Location!;
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PutAsJsonAsync(url, input)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.DeleteAsync(url)).StatusCode);
    }
}
