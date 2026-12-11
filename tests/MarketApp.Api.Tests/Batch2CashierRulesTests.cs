using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.DTOs.StockTransfers;
using MarketApp.Application.Services;
using MarketApp.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Api.Tests;

// Cashier rules approved by Ahmed on 2026-12-11: Bankak expenses, final offline numbers, transfer surplus.
public sealed partial class SalesApiTests
{
    [Fact]
    public async Task Bankak_expense_lowers_bankak_due_and_leaves_the_drawer_alone()
    {
        Role(AppRoles.FinanceManager, _owner);
        var cash = Expense(50); cash.PaidFromDrawer = true; await PostExpense(cash);
        var bankak = Expense(60); bankak.PaidFromDrawer = true; bankak.PaymentMethod = PaymentMethod.Bankak;
        Assert.Equal(PaymentMethod.Bankak, (await PostExpense(bankak)).PaymentMethod);
        var unknown = Expense(10); unknown.PaymentMethod = PaymentMethod.Mixed;
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(Base + "/expenses", unknown)).StatusCode);

        Role(AppRoles.Seller, _seller);
        await Post(Paid(PaymentMethod.Cash));             // 340 cash
        await Post(Paid(PaymentMethod.Bankak, 1, 200));   // 200 Bankak
        Role(AppRoles.BranchManager, _manager);
        var preview = await Preview();
        Assert.Equal((50m, 60m, 2), (preview.DrawerExpenses, preview.BankakExpenses, preview.ExpensesCount));
        // Cash due 340 − 50 = 290; Bankak due 200 − 60 = 140.
        Assert.Equal((290m, 140m, 430m), (preview.ExpectedCash, preview.ExpectedBankak, preview.TotalDue));
        var closing = await Close(new SubmitDailyClosingDto { ClientClosingId = Guid.NewGuid(), CountedCash = 290 });
        Assert.Equal((60m, 140m), (closing.Amounts.BankakExpenses, closing.Amounts.ExpectedBankak));
        await using var db = NewDb();
        Assert.Equal(60m, (await db.DailyClosings.SingleAsync()).BankakExpensesSdg);
    }

    [Fact]
    public async Task Register_gets_a_stable_code_per_branch()
    {
        async Task<string?> Beat(Guid id)
        {
            var response = await _client.PostAsJsonAsync(Base + "/registers/heartbeat", new RegisterHeartbeatDto { RegisterId = id, Name = "Counter", AppVersion = "1.0" });
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<RegisterHeartbeatResultDto>())!.RegisterCode;
        }
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        Assert.Equal("K1", await Beat(first));
        Assert.Equal("K2", await Beat(second));
        Assert.Equal("K1", await Beat(first));
    }

    [Fact]
    public async Task Offline_receipt_keeps_its_final_number_on_sync()
    {
        var draft = Offline(1);
        var day = SaleReceiptNumber.BusinessDay(draft.SoldAtUtc);
        var number = SaleReceiptNumber.OfflineNumber("B1", "K1", day, 5);
        Assert.Equal($"B1-K1-{day:yyyyMMdd}-0005", number);
        draft.Sale.Notes = SaleReceiptNumber.OfflineNotePrefix + number;
        var response = await _client.PostAsJsonAsync(Base + "/sales/sync", draft);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sale = (await response.Content.ReadFromJsonAsync<SaleDto>())!;
        Assert.Equal(number, sale.Number);
        Assert.Equal(sale.Id, (await _client.GetFromJsonAsync<SaleDto>(Base + "/sales/register-receipt?number=" + number))!.Id);
        // Online receipts keep their own daily sequence; the offline number takes none of it.
        var online = await Post(Request(1));
        Assert.Equal(SaleReceiptNumber.Format("B1", SaleReceiptNumber.BusinessDay(online.SoldAtUtc), 1), online.Number);
        // Another sale printed with the same number is never renumbered: it is held for the manager with its cash set aside.
        var clash = Offline(1); clash.Sale.Notes = draft.Sale.Notes;
        Assert.Equal(HttpStatusCode.Accepted, (await _client.PostAsJsonAsync(Base + "/sales/sync", clash)).StatusCode);
        await using (var db = NewDb())
            Assert.Contains(number, (await db.PendingOfflineSales.SingleAsync()).Reason);
        // A number for another day or branch is not trusted: the sale gets a server number.
        var wrongDay = Offline(1);
        wrongDay.Sale.Notes = SaleReceiptNumber.OfflineNotePrefix + SaleReceiptNumber.OfflineNumber("B1", "K1", day.AddDays(-3), 6);
        var other = await _client.PostAsJsonAsync(Base + "/sales/sync", wrongDay);
        Assert.Equal(HttpStatusCode.Created, other.StatusCode);
        Assert.DoesNotContain("-K1-", (await other.Content.ReadFromJsonAsync<SaleDto>())!.Number);
    }

    [Fact]
    public async Task Transfer_surplus_is_recorded_for_the_owner_but_never_enters_stock()
    {
        var l = await ScopeLocations();
        await using (var db = NewDb()) { db.UserBranchAssignments.Add(new() { UserId = _seller, BranchId = _otherBranch }); await db.SaveChangesAsync(); }
        Role(AppRoles.BranchManager, _manager);
        var transfer = await CreateTransfer(_location, l.Other, 3);
        Role(AppRoles.FinanceManager, _owner);
        await PriceTransfer(transfer.Id, 100, 150, 160);
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"/api/stock-transfers/{transfer.Id}/ship", null)).StatusCode);

        Role(AppRoles.BranchManager, _seller); // Manager of the receiving branch
        var line = transfer.Lines[0].Id;
        var noNote = new ReceiveStockTransferDto { Lines = [new() { StockTransferLineId = line, SurplusQuantity = 2 }] };
        Assert.Equal(HttpStatusCode.BadRequest, (await ReceiveTransfer(transfer.Id, noNote)).StatusCode);
        var both = new ReceiveStockTransferDto { Note = "Mixed up", Lines = [new() { StockTransferLineId = line, ShortQuantity = 1, SurplusQuantity = 2 }] };
        Assert.Equal(HttpStatusCode.BadRequest, (await ReceiveTransfer(transfer.Id, both)).StatusCode);
        var receipt = new ReceiveStockTransferDto { Note = "Two extra pieces in the box", Lines = [new() { StockTransferLineId = line, SurplusQuantity = 2 }] };
        var response = await ReceiveTransfer(transfer.Id, receipt);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var received = (await response.Content.ReadFromJsonAsync<StockTransferDto>())!;
        Assert.Equal((3m, 2m), (received.Lines[0].ReceivedQuantity, received.Lines[0].SurplusQuantity));

        await using (var db = NewDb())
        {
            // Only what was sent enters the branch; the surplus stays off-system until a corrective transfer.
            Assert.Equal(3, (await db.StockBalances.SingleAsync(b => b.InventoryLocationId == l.Other)).Quantity);
            Assert.Equal(7, (await db.StockBalances.SingleAsync(b => b.InventoryLocationId == _location)).Quantity);
            Assert.Equal(2m, (await db.StockTransferLines.SingleAsync(x => x.Id == line)).SurplusQuantity);
        }
        // A surplus is not a loss for the owner.
        Role(AppRoles.FinanceManager, _owner);
        Assert.Equal(0m, (await OwnerProfit()).TransferLossUsd);
    }
}
