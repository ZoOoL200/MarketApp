using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Domain.Entity.Inventory;
using MarketApp.Domain.Entity.Main;
using MarketApp.Domain.Entity.Purchasing;
using MarketApp.Domain.Entity.Sales;
using MarketApp.Domain.Enums;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;

// Reports catalog batch 2. Fixture sale: 2 × 170, baseline 100, cost 80 at 1:1 → branch margin 140, owner margin 40.
public sealed partial class SalesApiTests
{
    [Fact]
    public async Task Product_profit_ranks_by_branch_margin_and_keeps_owner_margin_from_managers()
    {
        await SeedSaleRateEvidence(); await Post();
        Role(AppRoles.FinanceManager, _owner);
        var f = (await _client.GetFromJsonAsync<ProductProfitDto>("/api/reports/product-profit?" + Around()))!;
        var row = Assert.Single(f.Top);
        Assert.Equal(140m, row.BranchMarginSdg); Assert.Equal(170m, row.AveragePriceSdg); Assert.Equal(100m, row.AverageBaselineSdg);
        Assert.Equal(40m, row.OwnerMarginSdg);
        Assert.Empty(f.Bottom); // a product listed on top is not repeated at the bottom
        Role(AppRoles.BranchManager, _manager);
        var json = await _client.GetStringAsync("/api/reports/product-profit?" + Around());
        Assert.DoesNotContain("ownerMargin", json, StringComparison.OrdinalIgnoreCase);
        Role(AppRoles.Seller, _seller);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync("/api/reports/product-profit?" + Around())).StatusCode);
    }

    [Fact]
    public async Task Dead_stock_lists_unsold_stock_and_drops_it_after_a_sale()
    {
        Role(AppRoles.FinanceManager, _owner);
        var before = (await _client.GetFromJsonAsync<DeadStockDto>("/api/reports/dead-stock?days=30"))!;
        var row = Assert.Single(before.Rows);
        Assert.Equal(10m, row.Quantity); Assert.Null(row.LastSoldAtUtc); Assert.Equal(800m, row.ValueUsd);
        Role(AppRoles.BranchManager, _manager);
        Assert.DoesNotContain("valueUsd", await _client.GetStringAsync("/api/reports/dead-stock?days=30"), StringComparison.OrdinalIgnoreCase);
        await Post();
        Assert.Empty((await _client.GetFromJsonAsync<DeadStockDto>("/api/reports/dead-stock?days=30"))!.Rows);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync("/api/reports/dead-stock?days=45")).StatusCode);
    }

    [Fact]
    public async Task Item_card_counts_from_the_opening_balance_with_documents()
    {
        var sale = await Post();
        Role(AppRoles.BranchManager, _manager);
        var url = $"/api/reports/item-card?productId={_product}&locationId={_location}&" + Around();
        var card = (await _client.GetFromJsonAsync<ItemCardDto>(url))!;
        Assert.Equal(10m, card.Opening); Assert.Equal(2m, card.TotalOut); Assert.Equal(8m, card.Closing);
        var move = Assert.Single(card.Rows);
        Assert.Equal("بيع", move.Kind); Assert.Equal(sale.Number, move.Document); Assert.Equal(8m, move.Balance);
        Role(AppRoles.Seller, _seller);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Losses_say_who_bears_them_and_hide_cost_from_managers()
    {
        await SeedSaleRateEvidence();
        var sale = await Post();
        Role(AppRoles.BranchManager, _manager);
        var back = await ReturnSale(sale, ReturnRequest(sale, 1, restock: false));
        Assert.True(back.IsSuccessStatusCode, await back.Content.ReadAsStringAsync());
        await using (var db = NewDb())
        {
            db.BranchRequests.Add(new BranchRequest { BranchId = _branch, InventoryLocationId = _location, ProductId = _product, Kind = "Damage", Quantity = 1, Amount = 100,
                UnitCostUsd = 80, Reason = "كسر", Status = "Approved", CreatedByUserId = _manager, ReviewerId = _owner, ReviewedAtUtc = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        Role(AppRoles.FinanceManager, _owner);
        var f = (await _client.GetFromJsonAsync<LossReportDto>("/api/reports/losses?" + Around()))!;
        var damage = f.Rows.Single(r => r.Kind == "تالف فرع");
        Assert.Equal(100m, damage.BaselineSdg); Assert.Equal(80m, damage.CostUsd); Assert.StartsWith("صافي الفرع", damage.BorneBy);
        var defective = f.Rows.Single(r => r.Kind == "مرتجع معيب");
        Assert.Equal(100m, defective.BaselineSdg); Assert.Equal("المدير", defective.BorneBy);
        Role(AppRoles.BranchManager, _manager);
        Assert.DoesNotContain("costUsd", await _client.GetStringAsync("/api/reports/losses?" + Around()), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Expense_report_hides_rent_from_the_manager_and_adds_owner_expenses_for_finance()
    {
        Role(AppRoles.FinanceManager, _owner);
        await PostExpense(Expense(60));
        var rent = Expense(30); rent.Category = "Rent"; rent.EmployeeUserId = null; rent.Description = "Branch rent"; await PostExpense(rent);
        var own = StakeholderExpense(70); own.BranchId = null; own.Category = "Other"; await PostStakeholderExpense(own);
        var f = (await _client.GetFromJsonAsync<ExpenseReportDto>("/api/reports/expenses?" + Around()))!;
        Assert.Equal(90m, f.BranchExpensesSdg); Assert.Equal(70m, f.OwnerExpensesSdg);
        Assert.Contains(f.Rows, r => r.Category == "إيجار");
        Role(AppRoles.BranchManager, _manager);
        var m = (await _client.GetFromJsonAsync<ExpenseReportDto>("/api/reports/expenses?" + Around()))!;
        Assert.Equal(60m, m.BranchExpensesSdg); Assert.Null(m.OwnerExpensesSdg);
        Assert.DoesNotContain(m.Rows, r => r.Category == "إيجار" || r.Source == "مصروف المالك");
    }

    [Fact]
    public async Task Purchases_and_supplier_statement_match_the_supplier_balance()
    {
        var supplier = new Supplier { Name = "مورد الاختبار", Code = "S-1" };
        var central = Guid.NewGuid();
        await using (var db = NewDb())
        {
            db.Suppliers.Add(supplier);
            db.InventoryLocations.Add(new() { Id = central, Name = "Central", Code = "C1" });
            var invoice = new PurchaseInvoice { Number = "PI-1", SupplierId = supplier.Id, InventoryLocationId = central, InvoiceDate = DateOnly.FromDateTime(DateTime.UtcNow),
                Status = PurchaseInvoiceStatus.Received, Currency = "USD", CurrencyPerUsd = 1, PostedAtUtc = DateTime.UtcNow, ReceivedAtUtc = DateTime.UtcNow, ReceivedByUserId = _owner };
            invoice.Lines.Add(new() { LineNumber = 1, ProductId = _product, Quantity = 10, ReceivedQuantity = 10, UnitPrice = 5, UnitCostUsd = 5 });
            db.PurchaseInvoices.Add(invoice);
            db.SupplierPayments.Add(new() { SupplierId = supplier.Id, ClientPaymentId = Guid.NewGuid(), RequestHash = "x", Currency = "USD", Amount = 20,
                PaidOn = DateOnly.FromDateTime(DateTime.UtcNow), Note = "دفعة", CreatedByUserId = _owner });
            await db.SaveChangesAsync();
        }
        Role(AppRoles.FinanceManager, _owner);
        var p = (await _client.GetFromJsonAsync<PurchaseReportDto>("/api/reports/purchases?" + Around()))!;
        var row = Assert.Single(p.Rows);
        Assert.Equal(50m, row.ReceivedAmount); Assert.Equal(30m, row.BalanceDue);
        var s = (await _client.GetFromJsonAsync<SupplierStatementDto>($"/api/reports/supplier-statement/{supplier.Id}?currency=USD&" + Around()))!;
        Assert.Equal(0m, s.Opening); Assert.Equal(50m, s.Debits); Assert.Equal(20m, s.Credits); Assert.Equal(30m, s.Closing);
        Role(AppRoles.BranchManager, _manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync("/api/reports/purchases?" + Around())).StatusCode);
    }

    [Fact]
    public async Task Transfer_report_values_receipt_losses_and_scopes_managers()
    {
        var central = Guid.NewGuid(); var now = DateTime.UtcNow;
        await using (var db = NewDb())
        {
            db.InventoryLocations.Add(new() { Id = central, Name = "Central", Code = "C1" });
            var t = new StockTransfer { Number = "TR-1", SourceLocationId = central, DestinationLocationId = _location, Status = StockTransferStatus.Received,
                ShippedAtUtc = now.AddHours(-5), ReceivedAtUtc = now.AddHours(-1), ReceivedByUserId = _manager, CreatedAtUtc = now.AddHours(-6) };
            t.Lines.Add(new() { LineNumber = 1, ProductId = _product, Quantity = 5, ShortQuantity = 1, DamagedQuantity = 1, BaselineUnitPrice = 100, UnitCostUsdSnapshot = 80 });
            db.StockTransfers.Add(t);
            await db.SaveChangesAsync();
        }
        Role(AppRoles.FinanceManager, _owner);
        var f = (await _client.GetFromJsonAsync<TransferReportDto>("/api/reports/transfers?" + Around()))!;
        var row = Assert.Single(f.Rows);
        Assert.Equal(200m, row.LossBaselineSdg); Assert.Equal(160m, row.LossCostUsd); Assert.Equal("مستلم", row.Status);
        Role(AppRoles.BranchManager, _manager);
        var json = await _client.GetStringAsync("/api/reports/transfers?" + Around());
        Assert.Contains("TR-1", json); Assert.DoesNotContain("lossCostUsd", json, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/reports/transfers?branchId={_otherBranch}&" + Around())).StatusCode);
    }
}
