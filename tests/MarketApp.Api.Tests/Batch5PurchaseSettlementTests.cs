using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Purchases;
using MarketApp.Application.DTOs.Sales;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;
public sealed partial class SalesApiTests
{
    private async Task<HttpResponseMessage> Correct(Guid invoiceId, CreatePurchaseCorrectionDto request)
        => await _client.PostAsJsonAsync($"/api/purchase-invoices/{invoiceId}/corrections", request);
    private static CreatePurchaseCorrectionDto Correction(params (Guid Line, decimal Price)[] lines) => new()
    {
        ClientCorrectionId = Guid.NewGuid(), Reason = "Supplier billed the wrong price",
        Lines = lines.Select(l => new PurchaseCorrectionLineRequest { PurchaseInvoiceLineId = l.Line, NewUnitPrice = l.Price }).ToList()
    };

    [Fact]
    public async Task Purchase_created_by_finance_is_approved_automatically()
    {
        var locations = await ScopeLocations(); var request = await PurchaseRequest(locations.Central);
        Role(AppRoles.PurchasingManager, _seller);
        var plain = (await (await _client.PostAsJsonAsync("/api/purchase-invoices", request)).Content.ReadFromJsonAsync<PurchaseInvoiceDto>())!;
        Role(AppRoles.PurchasingManager + "," + AppRoles.FinanceManager, _owner);
        var response = await _client.PostAsJsonAsync("/api/purchase-invoices", await PurchaseRequest(locations.Central));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var auto = (await response.Content.ReadFromJsonAsync<PurchaseInvoiceDto>())!;
        await using var db = NewDb();
        var saved = await db.PurchaseInvoices.SingleAsync(i => i.Id == auto.Id);
        Assert.True(saved.FinanceApproved); Assert.Equal(_owner, saved.FinanceReviewerId); Assert.NotNull(saved.FinanceReviewedAtUtc);
        Assert.Null((await db.PurchaseInvoices.SingleAsync(i => i.Id == plain.Id)).FinanceApproved);
        // It can be posted without a separate finance review.
        Role(AppRoles.PurchasingManager, _owner);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/purchase-invoices/{auto.Id}/post", null)).StatusCode);
    }

    [Fact]
    public async Task Purchase_correction_moves_stock_cost_owner_adjustment_and_supplier_balance()
    {
        await EnsureParityRateForCostFixture();
        var purchase = await ForeignPurchase("EGP", 50m, [3500m, 4000m], [3, 2]); // 3 at 70$ + 2 at 80$ = 5 at 74$
        var lines = purchase.Lines.OrderBy(l => l.LineNumber).Select(l => l.Id).ToArray();
        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(HttpStatusCode.Conflict, (await Correct(purchase.Id, Correction((lines[0], 4000m)))).StatusCode); // Not received yet.
        await FinishPurchase(purchase.Id);
        Guid central; await using (var db = NewDb()) central = (await db.PurchaseInvoices.SingleAsync()).InventoryLocationId;
        // Two units leave the receiving location before the correction.
        Role(AppRoles.WarehouseOperator, _owner);
        var transfer = await _client.PostAsJsonAsync("/api/stock-transfers", new MarketApp.Application.DTOs.StockTransfers.CreateStockTransferDto
            { SourceLocationId = central, DestinationLocationId = _location, Lines = [new() { ProductId = _product, Quantity = 2, BaselineUnitPrice = 100 }] });
        Assert.True(transfer.IsSuccessStatusCode, await transfer.Content.ReadAsStringAsync());
        var transferId = (await transfer.Content.ReadFromJsonAsync<MarketApp.Application.DTOs.StockTransfers.StockTransferDto>())!.Id;
        await PriceTransfer(transferId, 100, 150, 150); Role(AppRoles.WarehouseOperator, _owner);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/stock-transfers/{transferId}/ship", null)).StatusCode);

        // Only finance corrects; purchasing and managers cannot.
        var request = Correction((lines[0], 4000m), (lines[1], 4500m)); // +10$ on each unit
        Role(AppRoles.PurchasingManager, _owner); Assert.Equal(HttpStatusCode.Forbidden, (await Correct(purchase.Id, request)).StatusCode);
        Role(AppRoles.FinanceManager, _owner);
        var response = await Correct(purchase.Id, request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var correction = (await response.Content.ReadFromJsonAsync<PurchaseCorrectionDto>())!;
        Assert.Equal(HttpStatusCode.OK, (await Correct(purchase.Id, request)).StatusCode); // Replay
        request.Reason = "Different reason"; Assert.Equal(HttpStatusCode.Conflict, (await Correct(purchase.Id, request)).StatusCode);
        // 3 of the 5 units are still there, shared 3:2 between the lines (1.8 and 1.2); the other 2 already left.
        Assert.Equal(2500m, correction.TotalChange); // 500 EGP × 5
        Assert.Equal([1.8m, 1.2m], correction.Lines.Select(l => l.QuantityStillInStock));
        Assert.Equal([18m, 12m], correction.Lines.Select(l => l.StockValueChangeUsd));
        Assert.Equal(20m, correction.OwnerAdjustmentUsd); // 2 units gone × 10$
        await using (var db = NewDb())
        {
            var balance = await db.StockBalances.SingleAsync(b => b.InventoryLocationId == central);
            Assert.Equal(3, balance.Quantity); Assert.Equal(84m, balance.AverageUnitCostUsd); // (3 × 74 + 30) / 3
            Assert.Contains(await db.StockCostHistories.Where(h => h.InventoryLocationId == central).Select(h => h.AverageUnitCostUsd).ToListAsync(), x => x == 84m);
            // The original invoice lines are never changed.
            Assert.Equal([3500m, 4000m], await db.PurchaseInvoiceLines.OrderBy(l => l.LineNumber).Select(l => l.UnitPrice).ToListAsync());
        }
        // A second correction starts from the corrected price.
        var back = (await (await Correct(purchase.Id, Correction((lines[1], 4000m)))).Content.ReadFromJsonAsync<PurchaseCorrectionDto>())!;
        Assert.Equal((4500m, 90m, -1000m, -8m), (back.Lines[0].OldUnitPrice, back.Lines[0].OldUnitCostUsd, back.TotalChange, back.OwnerAdjustmentUsd));
        await using (var db = NewDb()) Assert.Equal(80m, (await db.StockBalances.SingleAsync(b => b.InventoryLocationId == central)).AverageUnitCostUsd); // (3 × 84 − 12) / 3
        Assert.Equal(HttpStatusCode.BadRequest, (await Correct(purchase.Id, Correction((lines[1], 4000m)))).StatusCode); // Same price
        Assert.Equal(2, (await _client.GetFromJsonAsync<List<PurchaseCorrectionDto>>($"/api/purchase-invoices/{purchase.Id}/corrections"))!.Count);
        // BR-PUR-11: the owner's report shows the adjustments in the period of the corrections (20 − 8).
        var profit = await OwnerProfit(); Assert.Equal(12m, profit.PurchaseCorrectionsUsd);
    }

    [Fact]
    public async Task Owner_report_shows_purchase_correction_of_goods_already_gone()
    {
        await EnsureParityRateForCostFixture();
        var purchase = await ForeignPurchase("USD", null, [70m], [3]); await FinishPurchase(purchase.Id);
        await using (var db = NewDb()) { var location = (await db.PurchaseInvoices.SingleAsync()).InventoryLocationId; var b = await db.StockBalances.SingleAsync(x => x.InventoryLocationId == location); b.Quantity = 1; await db.SaveChangesAsync(); } // 2 units sold or distributed
        Role(AppRoles.FinanceManager, _owner);
        var response = await Correct(purchase.Id, Correction((purchase.Lines[0].Id, 75m)));
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var profit = await OwnerProfit(); Assert.Equal(10m, profit.PurchaseCorrectionsUsd); // 2 × 5$
        Assert.Equal(0m, (await OwnerProfit(_branch)).PurchaseCorrectionsUsd); // Owner-level only, never in a branch view.
    }

    [Fact]
    public async Task Supplier_balance_per_currency_counts_received_invoices_corrections_and_payments()
    {
        await EnsureParityRateForCostFixture();
        // Bought on credit (nothing paid at purchase), so the whole invoice stays on the supplier balance.
        var egp = await ForeignPurchase("EGP", 50m, [3500m, 4000m], [3, 2], tweak: r => { r.PaidInFull = false; r.PaidAmount = 0; }); await FinishPurchase(egp.Id);
        Guid supplier; await using (var db = NewDb()) supplier = (await db.PurchaseInvoices.SingleAsync()).SupplierId;
        var url = $"/api/suppliers/{supplier}";
        Role(AppRoles.FinanceManager, _owner);
        await Correct(egp.Id, Correction((egp.Lines.OrderBy(l => l.LineNumber).First().Id, 4000m)));
        var pay = new CreateSupplierPaymentDto { ClientPaymentId = Guid.NewGuid(), Currency = "EGP", Amount = 5000, PaidOn = DateOnly.FromDateTime(DateTime.UtcNow), Note = "First payment" };
        Assert.Equal(HttpStatusCode.Created, (await _client.PostAsJsonAsync(url + "/payments", pay)).StatusCode);
        var replay = await _client.PostAsJsonAsync(url + "/payments", pay); Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var payment = (await replay.Content.ReadFromJsonAsync<SupplierPaymentDto>())!;
        pay.Amount = 1; Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(url + "/payments", pay)).StatusCode);
        var usd = new CreateSupplierPaymentDto { ClientPaymentId = Guid.NewGuid(), Currency = "USD", Amount = 10, PaidOn = DateOnly.FromDateTime(DateTime.UtcNow), Note = "Advance" };
        Assert.Equal(HttpStatusCode.Created, (await _client.PostAsJsonAsync(url + "/payments", usd)).StatusCode);
        usd.ClientPaymentId = Guid.NewGuid(); usd.Currency = "XYZ";
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(url + "/payments", usd)).StatusCode);

        // Purchasing reads balances but cannot pay; branch staff see nothing.
        Role(AppRoles.PurchasingManager, _owner);
        var balance = (await _client.GetFromJsonAsync<SupplierBalanceDto>(url + "/balance"))!;
        var e = balance.Currencies.Single(c => c.Currency == "EGP");
        Assert.Equal((18500m, 1500m, 5000m, 15000m), (e.ReceivedInvoices, e.Corrections, e.Payments, e.Balance));
        Assert.Equal(-10m, balance.Currencies.Single(c => c.Currency == "USD").Balance); // Paid in advance
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync(url + "/payments", pay)).StatusCode);
        Role(AppRoles.BranchManager, _manager); Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(url + "/balance")).StatusCode);

        // A voided payment stays on record and leaves the balance.
        Role(AppRoles.FinanceManager, _owner);
        var voided = (await (await _client.PostAsJsonAsync($"{url}/payments/{payment.Id}/void", new VoidSupplierPaymentDto { Reason = "Bank returned it" })).Content.ReadFromJsonAsync<SupplierPaymentDto>())!;
        Assert.NotNull(voided.VoidedAtUtc);
        Assert.Equal(20000m, (await _client.GetFromJsonAsync<SupplierBalanceDto>(url + "/balance"))!.Currencies.Single(c => c.Currency == "EGP").Balance);
        Assert.Equal(2, (await _client.GetFromJsonAsync<List<SupplierPaymentDto>>(url + "/payments"))!.Count);
    }

    // Approved 2026-12-11: «مدفوعة كاملة» is the default and leaves nothing owed; «لم تُدفع كاملة» records what was paid now.
    [Fact]
    public async Task Purchase_paid_in_full_or_partly_records_the_upfront_payment_when_posted()
    {
        await EnsureParityRateForCostFixture();
        var full = await ForeignPurchase("EGP", 50m, [3500m, 4000m], [3, 2]); await FinishPurchase(full.Id);
        Assert.True(full.PaidInFull);
        Guid supplier; await using (var db = NewDb()) supplier = (await db.PurchaseInvoices.SingleAsync()).SupplierId;
        Role(AppRoles.FinanceManager, _owner);
        var balance = (await _client.GetFromJsonAsync<SupplierBalanceDto>($"/api/suppliers/{supplier}/balance"))!.Currencies.Single(c => c.Currency == "EGP");
        Assert.Equal((18500m, 18500m, 0m), (balance.ReceivedInvoices, balance.Payments, balance.Balance));

        var part = await ForeignPurchase("EGP", 50m, [1000m], [4], tweak: r => { r.PaidInFull = false; r.PaidAmount = 1500m; }); await FinishPurchase(part.Id);
        Assert.Equal((false, 1500m), (part.PaidInFull, part.PaidUpfrontAmount));
        Role(AppRoles.FinanceManager, _owner);
        var partBalance = (await _client.GetFromJsonAsync<SupplierBalanceDto>($"/api/suppliers/{part.SupplierId}/balance"))!.Currencies.Single(c => c.Currency == "EGP");
        var paid = part.SupplierId == supplier ? 18500m : 0m;
        Assert.Equal((4000m + paid, 1500m + paid, 2500m), (partBalance.ReceivedInvoices, partBalance.Payments, partBalance.Balance));
        var payments = (await _client.GetFromJsonAsync<List<SupplierPaymentDto>>($"/api/suppliers/{part.SupplierId}/payments"))!;
        Assert.Contains(payments, p => p.Amount == 1500m && p.Note.Contains("عند الشراء"));

        // The paid amount must be below the invoice total.
        Role(AppRoles.PurchasingManager, _owner);
        Guid central; await using (var db = NewDb()) central = await db.InventoryLocations.Where(l => l.Code == "CW").Select(l => l.Id).SingleAsync();
        var bad = await PurchaseRequest(central); bad.PaidInFull = false; bad.PaidAmount = bad.Lines.Sum(l => l.Quantity * l.UnitCost);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/purchase-invoices", bad)).StatusCode);
    }
}
