using System.Net;
using System.Net.Http.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Application.DTOs.Purchases;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.DTOs.StockTransfers;
using MarketApp.Application.Services;
using MarketApp.Domain.Enums;
using MarketApp.Infrastructure.Monitoring;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace MarketApp.Api.Tests;

// Readable document numbers (2026-12-12): {TYPE}-{BRANCH}-{yyyyMMdd}-{0001} for branch documents and
// {TYPE}-{yyyyMMdd}-{0001} for central ones, like the sales receipts; the GUID stays the internal key.
public sealed partial class SalesApiTests
{
    private static string Doc(string type, string? branch, int sequence) =>
        DocumentNumber.Format(DocumentNumber.Prefix(type, branch, DateTime.UtcNow), sequence);

    [Fact]
    public void Document_numbers_use_the_sudan_business_day_and_four_digits()
    {
        // 22:30 UTC on 11 December is 00:30 on 12 December in Khartoum.
        var lateEvening = new DateTime(2026, 12, 11, 22, 30, 0, DateTimeKind.Utc);
        Assert.Equal("TR-KRT-20261212", DocumentNumber.Prefix(DocumentNumber.Transfer, "KRT", lateEvening));
        Assert.Equal("PO-20261212", DocumentNumber.Prefix(DocumentNumber.Purchase, null, lateEvening));
        Assert.Equal("PO-20261211", DocumentNumber.Prefix(DocumentNumber.Purchase, " ", lateEvening.AddHours(-1)));
        Assert.Equal("EX-KRT-20261212-0007", DocumentNumber.Format("EX-KRT-20261212", 7));
        Assert.Equal("EX-KRT-20261212-12345", DocumentNumber.Format("EX-KRT-20261212", 12345));
    }

    [Fact]
    public async Task Every_document_type_gets_a_readable_number_per_branch_and_day()
    {
        // Branch expenses and owner expenses share the EX counter of their prefix.
        Role(AppRoles.FinanceManager, _owner);
        var first = await PostExpense(Expense(100));
        var second = await PostExpense(Expense(50));
        Assert.Equal((Doc("EX", "B1", 1), Doc("EX", "B1", 2)), (first.Number, second.Number));
        var rent = await PostStakeholderExpense(StakeholderExpense());
        Assert.Equal(Doc("EX", "B1", 3), rent.Number);
        var general = StakeholderExpense(25); general.BranchId = null; general.Category = "Other";
        Assert.Equal(Doc("EX", null, 1), (await PostStakeholderExpense(general)).Number);

        // Lists find a document by (part of) its number, in any letter case.
        var found = (await _client.GetFromJsonAsync<PagedResult<ExpenseDto>>(Base + "/expenses?Search=" + second.Number.ToLowerInvariant()))!;
        Assert.Equal(second.Id, Assert.Single(found.Items).Id);
        var register = (await _client.GetFromJsonAsync<PagedResult<ExpenseRegisterRowDto>>("/api/expenses?Search=" + rent.Number))!;
        Assert.Equal(rent.Id, Assert.Single(register.Items).Id);
        Assert.Equal(rent.Number, register.Items[0].Number);
        Assert.Single((await StakeholderExpenseList("?Search=" + rent.Number)).Items);

        // Withdrawal, goods request and daily closing of the branch.
        Role(AppRoles.Seller, _seller); await Post(Paid(PaymentMethod.Cash));
        Role(AppRoles.BranchManager, _manager);
        var withdrawal = (await (await _client.PostAsJsonAsync(Base + "/withdrawals",
            new CreateWithdrawalDto { ClientRequestId = Guid.NewGuid(), Amount = 10, PaidFromDrawer = false, Note = "سحب شخصي" })).Content.ReadFromJsonAsync<WithdrawalDto>())!;
        Assert.Equal(Doc("WD", "B1", 1), withdrawal.Number);
        var goods = (await (await _client.PostAsJsonAsync(Base + "/goods-requests",
            new CreateGoodsRequestDto { ClientRequestId = Guid.NewGuid(), Lines = [new() { ProductId = _product, Quantity = 1 }] })).Content.ReadFromJsonAsync<GoodsRequestDto>())!;
        Assert.Equal(Doc("RQ", "B1", 1), goods.Number);
        var closing = await Close(new SubmitDailyClosingDto { ClientClosingId = Guid.NewGuid(), CountedCash = 5000, Note = "عدّ تجريبي" });
        Assert.Equal(Doc("DC", "B1", 1), closing.Number);
        Assert.Single((await _client.GetFromJsonAsync<PagedResult<DailyClosingDto>>(Base + "/daily-closings?Search=" + closing.Number))!.Items);
        Assert.Empty((await _client.GetFromJsonAsync<PagedResult<DailyClosingDto>>(Base + "/daily-closings?Search=DC-B2"))!.Items);
        Assert.Single((await _client.GetFromJsonAsync<PagedResult<WithdrawalDto>>(Base + "/withdrawals?Search=" + withdrawal.Number))!.Items);

        // Transfers carry the source branch; out of the central warehouse they carry no branch.
        var l = await ScopeLocations();
        var fromBranch = await CreateTransfer(_location, l.Other, 1);
        Role(AppRoles.WarehouseOperator, _owner);
        var fromCentral = await CreateTransfer(l.Central, _location, 1);
        Assert.Equal((Doc("TR", "B1", 1), Doc("TR", null, 1)), (fromBranch.Number, fromCentral.Number));
        var transfers = (await _client.GetFromJsonAsync<PagedResult<StockTransferDto>>("/api/stock-transfers?Search=" + fromCentral.Number.ToLowerInvariant()))!;
        Assert.Equal(fromCentral.Id, Assert.Single(transfers.Items).Id);

        // The Id stays the key; numbers are unique.
        await using var db = NewDb();
        Assert.Equal(withdrawal.Id, (await db.WithdrawalRequests.SingleAsync(w => w.Number == withdrawal.Number)).Id);
    }

    [Fact]
    public async Task Purchase_and_each_receipt_get_numbers_and_the_invoice_lists_its_receipts()
    {
        var purchase = await PostedPurchase([3500m, 4000m], [3, 2]);
        Assert.Equal(Doc("PO", null, 1), purchase.Number);
        var lines = purchase.Lines.OrderBy(l => l.LineNumber).Select(l => l.Id).ToArray();
        var partial = await ReceivePurchase(purchase.Id, Guid.NewGuid(), (lines[0], 3), (lines[1], 1));
        Assert.True(partial.IsSuccessStatusCode, await partial.Content.ReadAsStringAsync());
        Assert.Equal(Doc("GR", null, 1), Assert.Single((await partial.Content.ReadFromJsonAsync<PurchaseInvoiceDto>())!.Receipts).Number);
        Assert.True((await ReceivePurchase(purchase.Id, Guid.NewGuid(), (lines[1], 1))).IsSuccessStatusCode);
        var details = (await _client.GetFromJsonAsync<PurchaseInvoiceDto>($"/api/purchase-invoices/{purchase.Id}"))!;
        Assert.Equal([Doc("GR", null, 1), Doc("GR", null, 2)], details.Receipts.Select(r => r.Number));
        Assert.Equal([4m, 1m], details.Receipts.Select(r => r.Quantity));
    }

    [Fact]
    public async Task A_number_is_never_reused_after_its_document_is_voided_or_removed()
    {
        Role(AppRoles.FinanceManager, _owner);
        var first = await PostExpense(Expense(100));
        Assert.True((await _client.PostAsJsonAsync($"{Base}/expenses/{first.Id}/void", new VoidExpenseDto { Reason = "قيد خاطئ" })).IsSuccessStatusCode);
        await using (var db = NewDb())
        {
            // Even if the row disappeared, the counter does not go back.
            db.BranchExpenses.Remove(await db.BranchExpenses.SingleAsync(e => e.Id == first.Id));
            await db.SaveChangesAsync();
        }
        Assert.Equal(Doc("EX", "B1", 2), (await PostExpense(Expense(40))).Number);
    }

    [Fact]
    public async Task Notification_cards_name_the_document_by_its_number()
    {
        Role(AppRoles.FinanceManager, _owner);
        var expense = await PostExpense(Expense(100));
        await using var db = NewDb();
        var audit = await db.AuditEvents.SingleAsync(a => a.EntityType == "BranchExpense" && a.EntityId == expense.Id.ToString());
        Assert.EndsWith(" · " + expense.Number, await NotificationRouting.TitleWithNumberAsync(db, audit, CancellationToken.None));
    }

    [PostgresFact]
    public async Task Concurrent_users_never_receive_the_same_number()
    {
        // Read committed: everyone waits on the counter row and gets the next value.
        var at = DateTime.UtcNow;
        var numbers = await Task.WhenAll(Enumerable.Range(0, 24).Select(async _ =>
        {
            await using var db = NewDb();
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
            var number = await DocumentSequences.NextAsync(db, DocumentNumber.Withdrawal, "B1", at, CancellationToken.None);
            await tx.CommitAsync();
            return number;
        }));
        Assert.Equal(Enumerable.Range(1, 24).Select(i => DocumentNumber.Format(DocumentNumber.Prefix("WD", "B1", at), i)).Order(), numbers.Order());

        // The services save in serializable transactions: a loser gets the usual "retry" conflict, never a duplicate,
        // and its rolled-back number is handed out again to the next document.
        Role(AppRoles.FinanceManager, _owner);
        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => _client.PostAsJsonAsync(Base + "/expenses", Expense(10))));
        Assert.All(responses, r => Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict, r.StatusCode.ToString()));
        var saved = new List<string>();
        foreach (var r in responses.Where(r => r.IsSuccessStatusCode)) saved.Add((await r.Content.ReadFromJsonAsync<ExpenseDto>())!.Number);
        Assert.NotEmpty(saved);
        Assert.Equal(saved.Count, saved.Distinct().Count());
        Assert.Equal(Enumerable.Range(1, saved.Count).Select(i => Doc("EX", "B1", i)), saved.Order());
    }

    [PostgresFact]
    public async Task Migration_backfills_existing_documents_in_chronological_order()
    {
        const string before = "20261211173451_ReportsMonthSharesPurchasePayment";
        var schema = "market_backfill_" + Guid.NewGuid().ToString("N");
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("MARKETAPP_TEST_POSTGRES")) { SearchPath = schema, Pooling = false }.ConnectionString;
        await using (var setup = new NpgsqlConnection(connection)) { await setup.OpenAsync(); await new NpgsqlCommand($"CREATE SCHEMA {schema}", setup).ExecuteNonQueryAsync(); }
        try
        {
            AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options);
            await using (var db = Db()) await db.GetService<IMigrator>().MigrateAsync(before);

            // 12 Dec 2026 in Khartoum (UTC+2): 21:59 UTC on the 11th is still the 11th, 22:00 is the 12th.
            await using (var db = Db())
            {
                await db.Database.ExecuteSqlRawAsync("""
                    INSERT INTO "AspNetUsers" ("Id","FullName","IsActive","CreatedAtUtc","EmailConfirmed","PhoneNumberConfirmed","TwoFactorEnabled","LockoutEnabled","AccessFailedCount")
                    VALUES ('00000000-0000-0000-0000-0000000000aa','Owner',true,now(),true,false,false,false,0);
                    INSERT INTO "Branches" ("Id","Name","Code","IsActive") VALUES
                      ('00000000-0000-0000-0000-0000000000b1','Khartoum','KRT',true), ('00000000-0000-0000-0000-0000000000b2','Port Sudan','PZU',true);
                    INSERT INTO "InventoryLocations" ("Id","Name","Code","IsActive","BranchId") VALUES
                      ('00000000-0000-0000-0000-0000000000c0','Central','CW',true,NULL),
                      ('00000000-0000-0000-0000-0000000000c1','KRT shop','K1',true,'00000000-0000-0000-0000-0000000000b1'),
                      ('00000000-0000-0000-0000-0000000000c2','PZU shop','P1',true,'00000000-0000-0000-0000-0000000000b2');
                    INSERT INTO "Suppliers" ("Id","Name","Code","IsActive") VALUES ('00000000-0000-0000-0000-0000000000d1','Supplier','S1',true);
                    INSERT INTO "PurchaseInvoices" ("Id","Number","SupplierId","InventoryLocationId","InvoiceDate","Status","CreatedAtUtc","UpdatedAtUtc") VALUES
                      ('00000000-0000-0000-0000-000000000102','PI-second','00000000-0000-0000-0000-0000000000d1','00000000-0000-0000-0000-0000000000c0','2026-12-12',1,'2026-12-12 09:00Z','2026-12-12 09:00Z'),
                      ('00000000-0000-0000-0000-000000000101','PI-first','00000000-0000-0000-0000-0000000000d1','00000000-0000-0000-0000-0000000000c0','2026-12-12',1,'2026-12-11 22:00Z','2026-12-11 22:00Z'),
                      ('00000000-0000-0000-0000-000000000100','PI-older','00000000-0000-0000-0000-0000000000d1','00000000-0000-0000-0000-0000000000c0','2026-12-11',1,'2026-12-11 21:59Z','2026-12-11 21:59Z');
                    INSERT INTO "PurchaseReceipts" ("Id","ClientReceiptId","RequestHash","PurchaseInvoiceId","ReceivedByUserId","ReceivedAtUtc") VALUES
                      ('00000000-0000-0000-0000-000000000201',gen_random_uuid(),'','00000000-0000-0000-0000-000000000101','00000000-0000-0000-0000-0000000000aa','2026-12-12 10:00Z');
                    INSERT INTO "PurchaseCorrections" ("Id","Number","ClientCorrectionId","RequestHash","PurchaseInvoiceId","Reason","TotalChange","OwnerAdjustmentUsd","CreatedByUserId","CreatedAtUtc") VALUES
                      ('00000000-0000-0000-0000-000000000301','PI-first-C1',gen_random_uuid(),'','00000000-0000-0000-0000-000000000101','price',1,0,'00000000-0000-0000-0000-0000000000aa','2026-12-12 11:00Z');
                    INSERT INTO "StockTransfers" ("Id","Number","SourceLocationId","DestinationLocationId","Status","CreatedAtUtc","UpdatedAtUtc","ParentTransferId") VALUES
                      ('00000000-0000-0000-0000-000000000401','TR-a','00000000-0000-0000-0000-0000000000c1','00000000-0000-0000-0000-0000000000c0',1,'2026-12-12 08:00Z','2026-12-12 08:00Z',NULL),
                      ('00000000-0000-0000-0000-000000000402','TR-b','00000000-0000-0000-0000-0000000000c0','00000000-0000-0000-0000-0000000000c2',1,'2026-12-12 08:30Z','2026-12-12 08:30Z',NULL),
                      ('00000000-0000-0000-0000-000000000403','TR-a-2','00000000-0000-0000-0000-0000000000c0','00000000-0000-0000-0000-0000000000c2',1,'2026-12-12 12:00Z','2026-12-12 12:00Z','00000000-0000-0000-0000-000000000401'),
                      ('00000000-0000-0000-0000-000000000404','TR-c','00000000-0000-0000-0000-0000000000c1','00000000-0000-0000-0000-0000000000c2',1,'2026-12-12 13:00Z','2026-12-12 13:00Z',NULL);
                    INSERT INTO "BranchExpenses" ("Id","BranchId","ClientExpenseId","RequestHash","Category","Amount","OccurredAtUtc","Description","CreatedByUserId","CreatedAtUtc") VALUES
                      ('00000000-0000-0000-0000-000000000501','00000000-0000-0000-0000-0000000000b1',gen_random_uuid(),'','Other',10,'2026-12-12 07:00Z','tea','00000000-0000-0000-0000-0000000000aa','2026-12-12 07:00Z'),
                      ('00000000-0000-0000-0000-000000000502','00000000-0000-0000-0000-0000000000b1',gen_random_uuid(),'','Other',10,'2026-12-12 09:30Z','tea','00000000-0000-0000-0000-0000000000aa','2026-12-12 09:30Z');
                    INSERT INTO "StakeholderExpenses" ("Id","ClientExpenseId","RequestHash","Category","Amount","OccurredAtUtc","Description","CreatedByUserId","CreatedAtUtc","BranchId") VALUES
                      ('00000000-0000-0000-0000-000000000601',gen_random_uuid(),'','Rent',500,'2026-12-12 08:00Z','rent','00000000-0000-0000-0000-0000000000aa','2026-12-12 08:00Z','00000000-0000-0000-0000-0000000000b1'),
                      ('00000000-0000-0000-0000-000000000602',gen_random_uuid(),'','Other',50,'2026-12-12 08:00Z','customs','00000000-0000-0000-0000-0000000000aa','2026-12-12 08:00Z',NULL);
                    INSERT INTO "WithdrawalRequests" ("Id","Number","ClientRequestId","RequestHash","BranchId","ManagerUserId","AmountSdg","PaidFromDrawer","Note","RequestedAtUtc","Status","IsAdvance") VALUES
                      ('00000000-0000-0000-0000-000000000701','WR-KRT-00001',gen_random_uuid(),'','00000000-0000-0000-0000-0000000000b1','00000000-0000-0000-0000-0000000000aa',10,false,'n','2026-12-12 10:00Z',1,false);
                    INSERT INTO "DailyClosings" ("Id","Number","ClientClosingId","RequestHash","BranchId","SubmittedByUserId","SubmittedAtUtc","SalesCount","ReturnsCount","ExpensesCount","CashSalesSdg","BankakSalesSdg","CashRefundsSdg","BankakRefundsSdg","DrawerExpensesSdg","DrawerWithdrawalsSdg","CashFloatSdg","ExpectedCashSdg","ExpectedBankakSdg","CountedCashSdg","CashDifferenceSdg","Status") VALUES
                      ('00000000-0000-0000-0000-000000000801','DC-PZU-00001',gen_random_uuid(),'','00000000-0000-0000-0000-0000000000b2','00000000-0000-0000-0000-0000000000aa','2026-12-12 18:00Z',0,0,0,0,0,0,0,0,0,0,0,0,0,0,1);
                    INSERT INTO "GoodsRequests" ("Id","Number","ClientRequestId","RequestHash","BranchId","Status","CreatedByUserId","CreatedAtUtc") VALUES
                      ('00000000-0000-0000-0000-000000000901','GR-guid',gen_random_uuid(),'','00000000-0000-0000-0000-0000000000b2','Open','00000000-0000-0000-0000-0000000000aa','2026-12-12 06:00Z');
                    """);
            }

            await using (var db = Db()) await db.GetService<IMigrator>().MigrateAsync();

            await using (var db = Db())
            {
                async Task<Dictionary<string, string>> Numbers(string table) =>
                    await db.Database.SqlQueryRaw<NumberRow>($"SELECT \"Id\"::text AS \"Id\", \"Number\" FROM \"{table}\"").ToDictionaryAsync(r => r.Id[^3..], r => r.Number);
                Assert.Equal(new Dictionary<string, string> { ["100"] = "PO-20261211-0001", ["101"] = "PO-20261212-0001", ["102"] = "PO-20261212-0002" }, await Numbers("PurchaseInvoices"));
                Assert.Equal("GR-20261212-0001", (await Numbers("PurchaseReceipts"))["201"]);
                Assert.Equal("PO-20261212-0001-C1", (await Numbers("PurchaseCorrections"))["301"]);
                Assert.Equal(new Dictionary<string, string> { ["401"] = "TR-KRT-20261212-0001", ["402"] = "TR-20261212-0001", ["403"] = "TR-KRT-20261212-0001-2", ["404"] = "TR-KRT-20261212-0002" }, await Numbers("StockTransfers"));
                Assert.Equal(new Dictionary<string, string> { ["501"] = "EX-KRT-20261212-0001", ["502"] = "EX-KRT-20261212-0003" }, await Numbers("BranchExpenses"));
                Assert.Equal(new Dictionary<string, string> { ["601"] = "EX-KRT-20261212-0002", ["602"] = "EX-20261212-0001" }, await Numbers("StakeholderExpenses"));
                Assert.Equal("WD-KRT-20261212-0001", (await Numbers("WithdrawalRequests"))["701"]);
                Assert.Equal("DC-PZU-20261212-0001", (await Numbers("DailyClosings"))["801"]); // 18:00 UTC = 20:00 in Khartoum
                Assert.Equal("RQ-PZU-20261212-0001", (await Numbers("GoodsRequests"))["901"]);

                // New documents continue after the backfilled ones.
                var day = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
                await using var tx = await db.Database.BeginTransactionAsync();
                Assert.Equal("PO-20261212-0003", await DocumentSequences.NextAsync(db, DocumentNumber.Purchase, null, day, CancellationToken.None));
                Assert.Equal("EX-KRT-20261212-0004", await DocumentSequences.NextAsync(db, DocumentNumber.Expense, "KRT", day, CancellationToken.None));
                Assert.Equal("TR-PZU-20261212-0001", await DocumentSequences.NextAsync(db, DocumentNumber.Transfer, "PZU", day, CancellationToken.None));
                await tx.CommitAsync();
            }
        }
        finally
        {
            await using var cleanup = new NpgsqlConnection(connection); await cleanup.OpenAsync();
            await new NpgsqlCommand($"DROP SCHEMA {schema} CASCADE", cleanup).ExecuteNonQueryAsync();
        }
    }

    private sealed record NumberRow(string Id, string Number);
}
