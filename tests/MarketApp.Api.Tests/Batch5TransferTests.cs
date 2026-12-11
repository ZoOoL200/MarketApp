using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.StockTransfers;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;
public sealed partial class SalesApiTests
{
    private async Task<HttpResponseMessage> ReceiveTransfer(Guid id, ReceiveStockTransferDto? body)
        => body is null ? await _client.PostAsync($"/api/stock-transfers/{id}/receive", null)
            : await _client.PostAsJsonAsync($"/api/stock-transfers/{id}/receive", body);

    [Fact]
    public async Task Branch_sends_directly_to_another_branch_and_receiver_declares_shortage_and_damage()
    {
        var l = await ScopeLocations();
        await using (var db = NewDb()) { db.UserBranchAssignments.Add(new() { UserId = _seller, BranchId = _otherBranch }); await db.SaveChangesAsync(); }
        Role(AppRoles.BranchManager, _manager);
        var transfer = await CreateTransfer(_location, l.Other, 3);
        Role(AppRoles.FinanceManager, _owner);
        var pending = (await _client.GetFromJsonAsync<MarketApp.Application.Common.PagedResult<TransferReviewRow>>("/api/transfer-reviews/finance"))!;
        Assert.Contains(pending.Items, r => r.Id == transfer.Id && r.NeedsPrices);
        await PriceTransfer(transfer.Id, 100, 150, 160);
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/stock-transfers/{transfer.Id}/ship", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ReceiveTransfer(transfer.Id, null)).StatusCode); // Only the receiving branch.

        Role(AppRoles.BranchManager, _seller); // Manager of the other branch
        var line = transfer.Lines[0].Id;
        var tooMuch = new ReceiveStockTransferDto { Note = "Box was open", Lines = [new() { StockTransferLineId = line, ShortQuantity = 2, DamagedQuantity = 2 }] };
        Assert.Equal(HttpStatusCode.BadRequest, (await ReceiveTransfer(transfer.Id, tooMuch)).StatusCode);
        var noNote = new ReceiveStockTransferDto { Lines = [new() { StockTransferLineId = line, ShortQuantity = 1 }] };
        Assert.Equal(HttpStatusCode.BadRequest, (await ReceiveTransfer(transfer.Id, noNote)).StatusCode);
        var receipt = new ReceiveStockTransferDto { Note = "One missing, one broken", Lines = [new() { StockTransferLineId = line, ShortQuantity = 1, DamagedQuantity = 1 }] };
        var response = await ReceiveTransfer(transfer.Id, receipt);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var received = (await response.Content.ReadFromJsonAsync<StockTransferDto>())!;
        Assert.Equal((1m, 1m, 1m), (received.Lines[0].ShortQuantity, received.Lines[0].DamagedQuantity, received.Lines[0].ReceivedQuantity));
        Assert.Equal("Received", received.Status);
        Assert.Equal(HttpStatusCode.OK, (await ReceiveTransfer(transfer.Id, receipt)).StatusCode); // Replay changes nothing.

        await using (var db = NewDb())
        {
            Assert.Equal(7, (await db.StockBalances.SingleAsync(b => b.InventoryLocationId == _location)).Quantity);
            var other = await db.StockBalances.SingleAsync(b => b.InventoryLocationId == l.Other);
            Assert.Equal(1, other.Quantity); Assert.Equal(80m, other.AverageUnitCostUsd);
            var saved = await db.StockTransfers.SingleAsync(t => t.Id == transfer.Id);
            Assert.Equal(("One missing, one broken", _seller), (saved.ReceiptNote, saved.ReceivedByUserId));
            Assert.Equal(1, await db.StockMovements.CountAsync(m => m.InventoryLocationId == l.Other));
            Assert.Equal(100m, (await db.BranchProductPrices.SingleAsync(p => p.BranchId == _otherBranch)).BaselineUsd);
        }
        // BR-TRF: the owner bears what was short or damaged at receipt, at the shipped cost (2 × 80$); branches don't.
        Role(AppRoles.FinanceManager, _owner);
        var profit = await OwnerProfit();
        Assert.Equal((160m, 0), (profit.TransferLossUsd, profit.TransferLossMissingCost));
        Assert.Equal(0m, (await OwnerProfit(_otherBranch)).TransferLossUsd);
    }

    [Fact]
    public async Task Transfer_created_by_finance_with_prices_is_approved_at_once()
    {
        var l = await ScopeLocations();
        var request = TransferRequest(_location, l.Other); request.Prices = [new(_product, 100, 150, 160)];
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync("/api/stock-transfers", request)).StatusCode);
        Role(AppRoles.BranchManager + "," + AppRoles.FinanceManager, _owner);
        await using (var db = NewDb()) { db.UserBranchAssignments.Add(new() { UserId = _owner, BranchId = _branch }); await db.SaveChangesAsync(); }
        request.Prices = [new(_product, 100, 90, 160)];
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/stock-transfers", request)).StatusCode);
        request.Prices = [new(_product, 100, 150, 160)];
        var response = await _client.PostAsJsonAsync("/api/stock-transfers", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var transfer = (await response.Content.ReadFromJsonAsync<StockTransferDto>())!;
        Assert.Null(transfer.WaitingFor);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/stock-transfers/{transfer.Id}/ship", null)).StatusCode);
        await using var check = NewDb(); Assert.Equal(_owner, (await check.StockTransfers.SingleAsync()).FinanceReviewerId);
    }

    [Fact]
    public async Task Review_prefills_board_prices_and_finance_transfer_without_prices_uses_them()
    {
        var l = await ScopeLocations();
        Role(AppRoles.BranchManager, _manager);
        var first = await CreateTransfer(_location, l.Other, 1);
        Role(AppRoles.FinanceManager, _owner);
        var row = (await _client.GetFromJsonAsync<MarketApp.Application.Common.PagedResult<TransferReviewRow>>("/api/transfer-reviews/finance"))!.Items.Single(r => r.Id == first.Id);
        Assert.Equal(((decimal?)null, (decimal?)null), (row.Lines[0].CurrentBaseUsd, row.Lines[0].CurrentMinimumUsd)); // No board price yet.

        // Finance without prices and no board price: waits for review like before.
        Role(AppRoles.BranchManager + "," + AppRoles.FinanceManager, _owner);
        await using (var db = NewDb()) { db.UserBranchAssignments.Add(new() { UserId = _owner, BranchId = _branch }); await db.SaveChangesAsync(); }
        var waiting = await _client.PostAsJsonAsync("/api/stock-transfers", TransferRequest(_location, l.Other));
        Assert.Equal(HttpStatusCode.Created, waiting.StatusCode);
        Assert.NotNull((await waiting.Content.ReadFromJsonAsync<StockTransferDto>())!.WaitingFor);

        await using (var db = NewDb()) // The destination's board price (set when an earlier transfer was received).
        {
            db.BranchProductPrices.Add(new() { ProductId = _product, BranchId = _otherBranch, BaselineUnitPrice = 100, MinimumSellingPrice = 150, Revision = 1, BaselineRevision = 1, BaselineUsd = 100, MinimumSellingUsd = 150 });
            await db.SaveChangesAsync();
        }
        row = (await _client.GetFromJsonAsync<MarketApp.Application.Common.PagedResult<TransferReviewRow>>("/api/transfer-reviews/finance"))!.Items.First(r => r.Id != first.Id);
        Assert.Equal(((decimal?)100m, (decimal?)150m), (row.Lines[0].CurrentBaseUsd, row.Lines[0].CurrentMinimumUsd));

        // GAP-09: finance creates without prices and the destination already has board prices: approved at once.
        var response = await _client.PostAsJsonAsync("/api/stock-transfers", TransferRequest(_location, l.Other));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Null((await response.Content.ReadFromJsonAsync<StockTransferDto>())!.WaitingFor);
    }

    [Fact]
    public async Task Branch_goods_requests_are_answered_with_a_transfer_or_a_reason()
    {
        var l = await ScopeLocations();
        var url = $"/api/branches/{_branch}/goods-requests";
        var request = new CreateGoodsRequestDto { ClientRequestId = Guid.NewGuid(), Note = "Running low before Eid", Lines = [new() { ProductId = _product, Quantity = 5 }] };
        Role(AppRoles.Seller, _seller); Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync(url, request)).StatusCode);
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync($"/api/branches/{_otherBranch}/goods-requests", request)).StatusCode);
        var created = await _client.PostAsJsonAsync(url, request); Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var first = (await created.Content.ReadFromJsonAsync<GoodsRequestDto>())!;
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync(url, request)).StatusCode);
        request.Note = "changed"; Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(url, request)).StatusCode);
        var second = (await (await _client.PostAsJsonAsync(url, new CreateGoodsRequestDto { ClientRequestId = Guid.NewGuid(), Lines = [new() { ProductId = _product, Quantity = 2 }] }))
            .Content.ReadFromJsonAsync<GoodsRequestDto>())!;
        var third = (await (await _client.PostAsJsonAsync(url, new CreateGoodsRequestDto { ClientRequestId = Guid.NewGuid(), Lines = [new() { ProductId = _product, Quantity = 1 }] }))
            .Content.ReadFromJsonAsync<GoodsRequestDto>())!;
        Assert.Equal(3, (await _client.GetFromJsonAsync<List<GoodsRequestDto>>(url))!.Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync("/api/goods-requests")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsJsonAsync($"/api/goods-requests/{third.Id}/cancel", new CloseGoodsRequestDto { Reason = "Found stock in the back" })).StatusCode);

        Role(AppRoles.FinanceManager, _owner);
        var open = (await _client.GetFromJsonAsync<List<GoodsRequestDto>>("/api/goods-requests?status=Open"))!;
        Assert.Equal([first.Id, second.Id], open.Select(r => r.Id).OrderBy(x => x == first.Id ? 0 : 1));
        Assert.Equal((5m, "Running low before Eid"), (open.Single(r => r.Id == first.Id).Lines[0].Quantity, open.Single(r => r.Id == first.Id).Note));
        var rejected = await _client.PostAsJsonAsync($"/api/goods-requests/{second.Id}/reject", new CloseGoodsRequestDto { Reason = "Out of stock at supplier" });
        Assert.Equal("Rejected", (await rejected.Content.ReadFromJsonAsync<GoodsRequestDto>())!.Status);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync($"/api/goods-requests/{second.Id}/reject", new CloseGoodsRequestDto { Reason = "Other reason" })).StatusCode);

        Role(AppRoles.WarehouseOperator, _owner);
        var elsewhere = await CreateTransfer(l.Central, l.Other, 1);
        var toBranch = await CreateTransfer(l.Central, _location, 5);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync($"/api/goods-requests/{first.Id}/fulfil", new FulfilGoodsRequestDto { StockTransferId = elsewhere.Id })).StatusCode);
        var fulfilled = (await (await _client.PostAsJsonAsync($"/api/goods-requests/{first.Id}/fulfil", new FulfilGoodsRequestDto { StockTransferId = toBranch.Id })).Content.ReadFromJsonAsync<GoodsRequestDto>())!;
        Assert.Equal(("Fulfilled", (Guid?)toBranch.Id), (fulfilled.Status, fulfilled.StockTransferId));

        Role(AppRoles.BranchManager, _manager);
        var mine = (await _client.GetFromJsonAsync<List<GoodsRequestDto>>(url))!;
        Assert.Equal(["Cancelled", "Fulfilled", "Rejected"], mine.Select(r => r.Status).Order());
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/branches/{_otherBranch}/goods-requests")).StatusCode);
    }
}
