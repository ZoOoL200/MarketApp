using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Purchases;
using MarketApp.Domain.Enums;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;

// Ahmed 2026-12-08: a purchase receipt records what actually arrived. The shortage stays outstanding until the supplier
// sends it (received on the same invoice at the same price) or confirms it, after which finance closes it.
// While it is pending the supplier is owed only for what was received.
public sealed partial class SalesApiTests
{
    private async Task<PurchaseInvoiceDto> PostedPurchase(decimal[] prices, int[] quantities)
    {
        await EnsureParityRateForCostFixture();
        var purchase = await ForeignPurchase("EGP", 50m, prices, quantities);
        await ApprovePurchase(purchase.Id);
        Role(AppRoles.PurchasingManager, _owner);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/purchase-invoices/{purchase.Id}/post", null)).StatusCode);
        return purchase;
    }

    private async Task<HttpResponseMessage> ReceivePurchase(Guid id, Guid? key, params (Guid Line, decimal Quantity)[] lines)
    {
        Role(AppRoles.WarehouseOperator, _owner);
        return await _client.PostAsJsonAsync($"/api/purchase-invoices/{id}/receive", new ReceivePurchaseInvoiceDto
            { ClientReceiptId = key, Lines = lines.Select(l => new ReceivePurchaseLineDto(l.Line, l.Quantity)).ToList() });
    }

    private async Task<SupplierCurrencyBalanceDto> EgpBalance()
    {
        Guid supplier; await using (var db = NewDb()) supplier = (await db.PurchaseInvoices.SingleAsync()).SupplierId;
        Role(AppRoles.FinanceManager, _owner);
        return (await _client.GetFromJsonAsync<SupplierBalanceDto>($"/api/suppliers/{supplier}/balance"))!.Currencies.Single(c => c.Currency == "EGP");
    }

    [Fact]
    public async Task Short_delivery_enters_only_what_arrived_and_the_rest_is_received_later()
    {
        var purchase = await PostedPurchase([3500m, 4000m], [3, 2]); // 70$ and 80$ a unit
        var lines = purchase.Lines.OrderBy(l => l.LineNumber).Select(l => l.Id).ToArray();
        var key = Guid.NewGuid();
        var response = await ReceivePurchase(purchase.Id, key, (lines[0], 3), (lines[1], 1));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var partial = (await response.Content.ReadFromJsonAsync<PurchaseInvoiceDto>())!;
        Assert.Equal("PartiallyReceived", partial.Status);
        Assert.Equal([0m, 1m], partial.Lines.OrderBy(l => l.LineNumber).Select(l => l.OutstandingQuantity));
        // The warehouse sees quantities, never prices.
        Assert.All(partial.Lines, l => Assert.Null(l.UnitCost));
        // A retry of the same receipt changes nothing; the same key with other counts is refused.
        Assert.Equal(HttpStatusCode.OK, (await ReceivePurchase(purchase.Id, key, (lines[0], 3), (lines[1], 1))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ReceivePurchase(purchase.Id, key, (lines[0], 3), (lines[1], 2))).StatusCode);
        await using (var db = NewDb())
        {
            var balance = await db.StockBalances.SingleAsync(b => b.InventoryLocationId == purchase.InventoryLocationId);
            Assert.Equal(4, balance.Quantity); Assert.Equal(72.5m, balance.AverageUnitCostUsd); // (3 × 70 + 80) / 4
            Assert.Equal(2, await db.StockMovements.CountAsync());
        }
        // Received only: 3 × 3500 + 1 × 4000.
        Assert.Equal(14500m, (await EgpBalance()).ReceivedInvoices);
        // More than outstanding is refused, and a correction waits until the invoice is settled.
        Assert.Equal(HttpStatusCode.BadRequest, (await ReceivePurchase(purchase.Id, null, (lines[1], 2))).StatusCode);
        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(HttpStatusCode.Conflict, (await Correct(purchase.Id, Correction((lines[0], 4000m)))).StatusCode);

        // The supplier sends the missing unit: it is received on the same invoice at the same price.
        response = await ReceivePurchase(purchase.Id, Guid.NewGuid(), (lines[1], 1));
        Assert.Equal("Received", (await response.Content.ReadFromJsonAsync<PurchaseInvoiceDto>())!.Status);
        await using (var db = NewDb())
        {
            var balance = await db.StockBalances.SingleAsync(b => b.InventoryLocationId == purchase.InventoryLocationId);
            Assert.Equal(5, balance.Quantity); Assert.Equal(74m, balance.AverageUnitCostUsd);
            Assert.Equal(2, await db.PurchaseReceipts.CountAsync());
            Assert.Equal([3m, 2m], await db.PurchaseInvoiceLines.OrderBy(l => l.LineNumber).Select(l => l.ReceivedQuantity).ToListAsync());
        }
        Assert.Equal(18500m, (await EgpBalance()).ReceivedInvoices);
        Assert.Equal(HttpStatusCode.Conflict, (await ReceivePurchase(purchase.Id, Guid.NewGuid(), (lines[1], 1))).StatusCode);
    }

    [Fact]
    public async Task Finance_closes_a_confirmed_shortage_and_the_invoice_counts_only_what_arrived()
    {
        var purchase = await PostedPurchase([3500m, 4000m], [3, 2]);
        var lines = purchase.Lines.OrderBy(l => l.LineNumber).Select(l => l.Id).ToArray();
        // Nothing open yet: there is no shortage to close.
        Role(AppRoles.FinanceManager, _owner);
        var close = new ClosePurchaseShortageDto("The supplier confirmed one unit will not be sent");
        var early = await _client.PostAsJsonAsync($"/api/purchase-invoices/{purchase.Id}/close-shortage", close);
        Assert.True(early.StatusCode == HttpStatusCode.Conflict, await early.Content.ReadAsStringAsync());
        Assert.True((await ReceivePurchase(purchase.Id, null, (lines[0], 3), (lines[1], 1))).IsSuccessStatusCode);

        // Only finance closes it, and it needs what the supplier said.
        Role(AppRoles.WarehouseOperator + "," + AppRoles.PurchasingManager, _owner);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync($"/api/purchase-invoices/{purchase.Id}/close-shortage", close)).StatusCode);
        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync($"/api/purchase-invoices/{purchase.Id}/close-shortage", new ClosePurchaseShortageDto(" "))).StatusCode);
        var response = await _client.PostAsJsonAsync($"/api/purchase-invoices/{purchase.Id}/close-shortage", close);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var closed = (await response.Content.ReadFromJsonAsync<PurchaseInvoiceDto>())!;
        Assert.Equal("Received", closed.Status);
        Assert.Equal(14500m, closed.TotalAmount); // The invoice is reduced by the unit that never came.
        Assert.Equal(close.Reason, closed.ShortageCloseReason);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync($"/api/purchase-invoices/{purchase.Id}/close-shortage", close)).StatusCode); // Replay
        Assert.Equal(14500m, (await EgpBalance()).ReceivedInvoices);
        await using (var db = NewDb())
        {
            Assert.Equal(4, (await db.StockBalances.SingleAsync(b => b.InventoryLocationId == purchase.InventoryLocationId)).Quantity); // No stock moves when a shortage is closed.
            var line = await db.PurchaseInvoiceLines.SingleAsync(l => l.Id == lines[1]);
            Assert.Equal((2m, 1m, 1m), (line.Quantity, line.ReceivedQuantity, line.ShortageClosedQuantity));
            Assert.Equal(PurchaseInvoiceStatus.Received, (await db.PurchaseInvoices.SingleAsync()).Status);
        }
        // Nothing more can be received, and a later price correction counts the received units only.
        Assert.Equal(HttpStatusCode.Conflict, (await ReceivePurchase(purchase.Id, null, (lines[1], 1))).StatusCode);
        Role(AppRoles.FinanceManager, _owner);
        var correction = (await (await Correct(purchase.Id, Correction((lines[1], 4500m)))).Content.ReadFromJsonAsync<PurchaseCorrectionDto>())!;
        Assert.Equal(500m, correction.TotalChange); // 1 received unit × 500 EGP
    }

    [Fact]
    public async Task Receipt_without_lines_still_receives_everything_and_bad_counts_are_refused()
    {
        var purchase = await PostedPurchase([3500m], [3]);
        var line = purchase.Lines[0].Id;
        Assert.Equal(HttpStatusCode.BadRequest, (await ReceivePurchase(purchase.Id, null, (line, 0))).StatusCode); // Nothing arrived
        Assert.Equal(HttpStatusCode.BadRequest, (await ReceivePurchase(purchase.Id, null, (line, -1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ReceivePurchase(purchase.Id, null, (Guid.NewGuid(), 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ReceivePurchase(purchase.Id, null, (line, 1), (line, 1))).StatusCode);
        Role(AppRoles.WarehouseOperator, _owner);
        var response = await _client.PostAsync($"/api/purchase-invoices/{purchase.Id}/receive", null);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var received = (await response.Content.ReadFromJsonAsync<PurchaseInvoiceDto>())!;
        Assert.Equal(("Received", 3m), (received.Status, received.Lines[0].ReceivedQuantity));
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/purchase-invoices/{purchase.Id}/receive", null)).StatusCode); // Old retry
        await using var db = NewDb(); Assert.Equal(3, (await db.StockBalances.SingleAsync(b => b.InventoryLocationId == purchase.InventoryLocationId)).Quantity);
    }

    [Fact]
    public async Task Warehouse_lists_partial_invoices_as_receivable()
    {
        var purchase = await PostedPurchase([3500m, 4000m], [3, 2]);
        var lines = purchase.Lines.OrderBy(l => l.LineNumber).Select(l => l.Id).ToArray();
        Assert.True((await ReceivePurchase(purchase.Id, null, (lines[0], 2))).IsSuccessStatusCode);
        Role(AppRoles.WarehouseOperator, _owner);
        var page = (await _client.GetFromJsonAsync<MarketApp.Application.Common.PagedResult<PurchaseInvoiceDto>>("/api/purchase-invoices?Status=Receivable&CentralOnly=true"))!;
        var item = Assert.Single(page.Items);
        Assert.Equal("PartiallyReceived", item.Status);
        Assert.Equal([1m, 2m], item.Lines.OrderBy(l => l.LineNumber).Select(l => l.OutstandingQuantity));
    }
}
