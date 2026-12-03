using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Api.Tests;

public sealed partial class SalesApiTests
{
    private CreateSaleDto SplitRequest(Guid second, decimal units = 2)
    {
        var request = Request(2);
        request.Lines.Add(new()
        {
            ProductId = _product, Quantity = units, SourceLocationId = second,
            SellingUnitPrice = 170, PriceRevision = 1
        });
        return request;
    }

    [Fact]
    public async Task Split_sale_posts_once_and_returns_to_the_original_source_at_its_cost()
    {
        var sites = await ScopeLocations();
        await using (var db = NewDb())
        {
            db.StockBalances.Add(new() { ProductId = _product, InventoryLocationId = sites.Same,
                Quantity = 3, AveragePurchaseUnitCost = 90 });
            await db.SaveChangesAsync();
        }
        var request = SplitRequest(sites.Same);
        var sale = await Post(request);
        Assert.Equal(680m, sale.Total);
        Assert.Equal(2, sale.Lines.Count);
        var second = Assert.Single(sale.Lines, l => l.SourceLocationId == sites.Same);
        Assert.Equal("Branch warehouse", second.SourceLocationName);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync(Base + "/sales", request)).StatusCode);
        await using (var db = NewDb())
        {
            Assert.Equal(1, await db.SalesInvoices.CountAsync());
            Assert.Equal(2, await db.StockMovements.CountAsync());
            var costs = await db.SalesInvoiceLines.ToDictionaryAsync(l => l.SourceLocationId, l => l.PurchaseUnitCostSnapshot);
            Assert.Equal(90m, costs[sites.Same]);
            Assert.Equal(80m, costs[_location]);
        }
        Role(AppRoles.BranchManager, _manager);
        var returned = ReturnRequest(sale);
        returned.Lines[0].SalesInvoiceLineId = second.Id;
        var response = await ReturnSale(sale, returned);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        Assert.True((await ReturnSale(sale, returned)).IsSuccessStatusCode);
        await using var verify = NewDb();
        var balances = await verify.StockBalances.ToDictionaryAsync(b => b.InventoryLocationId);
        Assert.Equal(8m, balances[_location].Quantity);
        Assert.Equal(2m, balances[sites.Same].Quantity);
        Assert.Equal(90m, balances[sites.Same].AveragePurchaseUnitCost);
        var movement = await verify.StockMovements.SingleAsync(m => m.SalesReturnLineId != null);
        Assert.Equal(sites.Same, movement.InventoryLocationId);
        Assert.Equal(1m, movement.QuantityChange);
    }

    [Fact]
    public async Task Invalid_split_never_posts_a_partial_invoice()
    {
        var sites = await ScopeLocations();
        await using (var seed = NewDb())
        {
            foreach (var id in new[] { sites.Central, sites.Other })
                seed.StockBalances.Add(new() { ProductId = _product, InventoryLocationId = id,
                    Quantity = 5, AveragePurchaseUnitCost = 90 });
            await seed.SaveChangesAsync();
        }
        foreach (var id in new[] { sites.Same, sites.Central, sites.Other })
        {
            Assert.Equal(HttpStatusCode.Conflict,
                (await _client.PostAsJsonAsync(Base + "/sales", SplitRequest(id))).StatusCode);
        }
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _client.PostAsJsonAsync(Base + "/sales", SplitRequest(_location))).StatusCode);
        await using var db = NewDb();
        var balances = await db.StockBalances.ToDictionaryAsync(b => b.InventoryLocationId, b => b.Quantity);
        Assert.Equal(10m, balances[_location]);
        Assert.Equal(5m, balances[sites.Other]);
        Assert.Equal(5m, balances[sites.Central]);
        Assert.Empty(await db.SalesInvoices.ToListAsync());
        Assert.Empty(await db.StockMovements.ToListAsync());
    }

    [Fact]
    public async Task Register_history_only_shows_this_sellers_sales_today()
    {
        var old = await Post();
        await using (var db = NewDb())
        {
            await db.SalesInvoices.Where(i => i.Id == old.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(i => i.SoldAtUtc, DateTime.UtcNow.AddDays(-2)));
        }
        var today = await Post();
        var url = Base + "/sales/register-today";
        var page = await _client.GetFromJsonAsync<PagedResult<RegisterSaleDto>>(url);
        var row = Assert.Single(page!.Items);
        Assert.Equal(today.Number, row.Number);
        Assert.Equal(today.Total, row.Total);
        Role(AppRoles.Seller, _otherSeller);
        Assert.Empty((await _client.GetFromJsonAsync<PagedResult<RegisterSaleDto>>(url))!.Items);
    }

    [Fact]
    public async Task Register_selected_day_uses_sudan_midnight_and_checks_branch_and_seller()
    {
        var previous = await Post();
        var boundary = await Post();
        var utcMidnight = new DateTime(2025, 5, 16, 22, 0, 0, DateTimeKind.Utc);
        await using (var db = NewDb())
        {
            await db.SalesInvoices.Where(x => x.Id == previous.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.SoldAtUtc, utcMidnight.AddSeconds(-1)));
            await db.SalesInvoices.Where(x => x.Id == boundary.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.SoldAtUtc, utcMidnight));
        }
        var url = Base + "/sales/register-today?day=";
        var first = await _client.GetFromJsonAsync<PagedResult<RegisterSaleDto>>(url + "2025-05-16");
        var second = await _client.GetFromJsonAsync<PagedResult<RegisterSaleDto>>(url + "2025-05-17");
        Assert.Equal(previous.Number, Assert.Single(first!.Items).Number);
        Assert.Equal(boundary.Number, Assert.Single(second!.Items).Number);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync(url + "9999-12-31")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/branches/{_otherBranch}/sales/register-today?day=2025-05-16")).StatusCode);
        Role(AppRoles.Seller, _otherSeller);
        var other = await _client.GetFromJsonAsync<PagedResult<RegisterSaleDto>>(url + "2025-05-16");
        Assert.Empty(other!.Items);
    }

    [Fact]
    public async Task Cashier_receipt_uses_the_posted_prices_and_is_scoped_to_its_seller()
    {
        var sale = await Post();
        string path = Base + "/sales/register-receipt?number=" + Uri.EscapeDataString(sale.Number);
        var receipt = await _client.GetFromJsonAsync<SaleDto>(path);
        Assert.Equal(sale.Id, receipt!.Id);
        Assert.Equal(sale.Total, receipt.Total);
        Assert.Equal(sale.Lines.ToArray(), receipt.Lines.ToArray());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(path + "X")).StatusCode);
        Role(AppRoles.Seller, _otherSeller);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(path)).StatusCode);
    }

    [Fact]
    public void Single_location_clients_keep_their_original_line_hash_input()
    {
        var line = Request().Lines[0];
        string oldFormat = JsonSerializer.Serialize(new { line.ProductId, line.Quantity, line.SellingUnitPrice, line.PriceRevision });
        Assert.Equal(oldFormat, JsonSerializer.Serialize(line));
    }
}
