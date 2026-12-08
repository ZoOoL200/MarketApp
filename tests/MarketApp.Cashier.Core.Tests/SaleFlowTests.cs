using System.Net;
using System.Text;
using System.Text.Json;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Cashier.Core.Api;
using MarketApp.Cashier.Core.Device;
using MarketApp.Cashier.Core.Sales;
using MarketApp.Cashier.Core.Session;
using MarketApp.Cashier.Core.ViewModels;
using MarketApp.Domain.Enums;

namespace MarketApp.Cashier.Core.Tests;

/// <summary>
/// The whole register flow through the view models against a fake API:
/// sign in → add item → type price → pay with Bankak / cash → receipt; network drop → sale queued → sync.
/// </summary>
public sealed class SaleFlowTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "cashier-flow-" + Guid.NewGuid().ToString("N"));
    private static readonly DateTime Start = new(2026, 12, 7, 9, 0, 0, DateTimeKind.Utc);
    private DateTime now = Start;
    private readonly FakeApi api;
    private readonly FakePrinter printer = new();

    public SaleFlowTests() => api = new FakeApi(() => now);

    public void Dispose() { try { Directory.Delete(root, true); } catch (IOException) { } }

    private async Task<ShellViewModel> SignedInShell()
    {
        var context = new CashierContext(new DeviceStore(root), new CashierApiClient(new Uri("https://api.test/"), api), () => now,
            () => (long)(now - Start).TotalMilliseconds + 1_000_000);
        var shell = new ShellViewModel(context, printer);
        shell.Lock.UserName = "manager"; shell.Lock.Password = "secret";
        await shell.Lock.SignInAsync();
        Assert.Null(shell.Lock.Error);
        Assert.False(shell.IsLocked);
        return shell;
    }

    private static SaleLineViewModel AddCharger(ShellViewModel shell, string price)
    {
        shell.Sale.Query = "CH-USB";
        var line = shell.Sale.AddHighlighted();
        Assert.NotNull(line);
        line!.PriceText = price;
        return line;
    }

    [Fact]
    public async Task Price_starts_empty_and_payment_is_blocked_until_a_valid_price()
    {
        var shell = await SignedInShell();
        var line = AddCharger(shell, "");
        Assert.Null(line.Line.UnitPrice);
        Assert.False(shell.Sale.CanPay);

        line.PriceText = "2,500";                     // below the 3,000 minimum
        Assert.False(shell.Sale.CanPay);
        Assert.Contains("3,000", line.RowError);

        line.PriceText = "3,500";
        Assert.True(shell.Sale.CanPay);
    }

    [Fact]
    public async Task Bankak_is_the_default_and_an_online_sale_is_posted_with_the_payment()
    {
        var shell = await SignedInShell();
        var line = AddCharger(shell, "3,500");
        line.QuantityText = "2";
        shell.Sale.OpenPaymentCommand.Execute(null);
        var pay = Assert.IsType<PaymentViewModel>(shell.Dialog);
        Assert.Equal(PaymentMethod.Bankak, pay.Method);
        pay.BankakReference = "BK-77";

        await pay.ConfirmAsync();

        var receipt = Assert.IsType<ReceiptDialogViewModel>(shell.Dialog);
        Assert.False(receipt.Queued);
        var body = Assert.Single(api.PostedSales);
        Assert.Equal(2, body.GetProperty("payment").GetProperty("method").GetInt32());
        Assert.Equal("BK-77", body.GetProperty("payment").GetProperty("bankakReference").GetString());
        Assert.Equal(3500m, body.GetProperty("lines")[0].GetProperty("sellingUnitPrice").GetDecimal());
        Assert.Empty(shell.Sale.Lines);                         // ready for the next customer
        Assert.Equal(8m, shell.Context.Catalog[FakeApi.Charger].Available);   // 10 - 2
    }

    [Fact]
    public async Task Cash_shows_change_and_blocks_when_short()
    {
        var shell = await SignedInShell();
        AddCharger(shell, "4,500");
        shell.Sale.OpenPaymentCommand.Execute(null);
        var pay = (PaymentViewModel)shell.Dialog!;
        pay.UseCashCommand.Execute(null);

        pay.ReceivedText = "4,000";
        Assert.Equal("500", pay.ShortText);
        Assert.False(pay.CanConfirm);

        pay.RoundCommand.Execute(null);                         // 5,000
        Assert.Equal("500", pay.ChangeText);
        Assert.True(pay.CanConfirm);
    }

    [Fact]
    public async Task Typing_an_amount_does_not_signal_a_method_change()
    {
        // On Windows a Method notification refocused the box and select-all ate each digit.
        var shell = await SignedInShell();
        AddCharger(shell, "700,000");
        shell.Sale.OpenPaymentCommand.Execute(null);
        var pay = (PaymentViewModel)shell.Dialog!;
        pay.UseCashCommand.Execute(null);
        var changed = new List<string?>();
        pay.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        pay.ReceivedText = "6"; pay.ReceivedText = "60"; pay.ReceivedText = "600000";
        Assert.DoesNotContain(nameof(PaymentViewModel.Method), changed);
        Assert.False(pay.HasRoundUp);                           // 700,000 is already round
        pay.UseMixedCommand.Execute(null);
        Assert.Contains(nameof(PaymentViewModel.Method), changed);
    }

    [Fact]
    public async Task Network_drop_queues_the_sale_with_a_provisional_receipt_and_sync_sends_it()
    {
        var shell = await SignedInShell();
        AddCharger(shell, "3,000");
        shell.Sale.OpenPaymentCommand.Execute(null);
        var pay = (PaymentViewModel)shell.Dialog!;

        api.Down = true;
        await pay.ConfirmAsync();

        var receipt = Assert.IsType<ReceiptDialogViewModel>(shell.Dialog);
        Assert.True(receipt.Queued);
        Assert.StartsWith("L-", receipt.Receipt.Number);
        Assert.Equal(1, shell.PendingSales);
        Assert.Equal(Connection.Offline, shell.Connection);

        api.Down = false;
        var (sent, held, error) = await shell.Context.SyncOutboxAsync();
        Assert.Equal((1, 0, null), (sent, held, error));
        Assert.Equal(0, shell.PendingSales);
        Assert.Single(api.SyncedSales);

        // F9 shows the posted invoice number, not the provisional L- one.
        await shell.Sync.ActivateAsync();
        var row = Assert.Single(shell.Sync.Rows);
        Assert.Equal("INV-24-00412", row.Reference);
        Assert.False(row.Waiting);
    }

    [Fact]
    public async Task Return_needs_an_explicit_condition_and_prints_a_refund_slip()
    {
        var shell = await SignedInShell();
        shell.Return.InvoiceNumber = FakeApi.SoldNumber;
        await shell.Return.FindAsync();
        var line = Assert.Single(shell.Return.Lines);
        line.IsSelected = true;

        // Nothing preselected: a defective return is charged to the manager, so it must be a deliberate choice.
        Assert.False(shell.Return.IsSound);
        Assert.False(shell.Return.IsDefective);
        Assert.False(shell.Return.CanConfirm);
        Assert.Contains("سليم أو معيب", shell.Return.Problem);

        shell.Return.IsSound = true;
        Assert.True(shell.Return.CanConfirm);
        shell.Return.OpenConfirmCommand.Execute(null);
        await Assert.IsType<ConfirmDialogViewModel>(shell.Dialog).ConfirmAsync();

        var slip = Assert.Single(printer.Printed);
        Assert.True(slip.IsReturn);
        Assert.Equal("RT-BH-00001", slip.Number);
        Assert.Equal(FakeApi.SoldNumber, slip.ReturnOf);
        Assert.Equal(3000m, slip.Total);
        Assert.Equal(PaymentMethod.Cash, slip.Method);
        Assert.True(api.ReturnRestocked);
        Assert.False(shell.Return.IsSound);   // the next return starts without a condition again
    }

    [Fact]
    public async Task Selling_stops_after_the_offline_window()
    {
        var shell = await SignedInShell();
        await shell.Context.HeartbeatAsync(null);
        api.Down = true;
        await shell.Context.HeartbeatAsync(null);
        shell.RefreshConnection();
        Assert.True(shell.CanSell);

        now = now.AddHours(25);
        shell.RefreshConnection();
        Assert.Equal(Connection.Blocked, shell.Connection);
        Assert.True(shell.Sale.Blocked);
        Assert.False(shell.Sale.CanPay);
    }

    [Fact]
    public async Task Hold_parks_one_invoice_and_brings_it_back()
    {
        var shell = await SignedInShell();
        AddCharger(shell, "3,000");
        shell.Sale.ToggleHoldCommand.Execute(null);
        Assert.True(shell.Sale.IsEmpty);
        Assert.True(shell.Sale.HasHeld);
        shell.Sale.ToggleHoldCommand.Execute(null);
        Assert.Single(shell.Sale.Lines);
        Assert.False(shell.Sale.HasHeld);
    }

    private sealed class FakePrinter : IReceiptPrinter
    {
        public List<CashReceipt> Printed { get; } = [];
        public string PrinterName => "test";
        public bool IsReady => true;
        public bool TryPrint(CashReceipt receipt, out string? error) { error = null; Printed.Add(receipt); return true; }
    }

    /// <summary>Just enough of the MarketApp API for the register.</summary>
    private sealed class FakeApi(Func<DateTime> clock) : HttpMessageHandler
    {
        public static readonly Guid Charger = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid Branch = Guid.Parse("22222222-2222-2222-2222-222222222222");
        private static readonly Guid Store = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly Guid User = Guid.Parse("44444444-4444-4444-4444-444444444444");
        public const string SoldNumber = "BH-20261207-0001";
        private static readonly Guid SoldLine = Guid.Parse("55555555-5555-5555-5555-555555555555");
        public bool Down { get; set; }
        public bool? ReturnRestocked { get; private set; }
        public List<JsonElement> PostedSales { get; } = [];
        public List<JsonElement> SyncedSales { get; } = [];

        private static object Page(params object[] items) => new { items, totalCount = items.Length, pageNumber = 1, pageSize = 100 };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (Down) throw new HttpRequestException("network down");
            string path = request.RequestUri!.AbsolutePath.TrimStart('/');
            JsonElement? body = request.Content is null ? null : JsonDocument.Parse(await request.Content.ReadAsStringAsync(ct)).RootElement.Clone();
            object? result = path switch
            {
                "api/auth/login" => new { accessToken = "t", refreshToken = "r", expiresIn = 3600 },
                "api/auth/profile" => new { id = User, userName = "manager", fullName = "أحمد عثمان", roles = new[] { "BranchManager" }, branchIds = new[] { Branch }, isActive = true },
                "api/branches" => Page(new { id = Branch, name = "فرع بحري", code = "BH", isActive = true }),
                _ when path.EndsWith("/catalog/locations") => Page(new { id = Store, name = "مخزن الفرع", code = "S1" }),
                _ when path.EndsWith("/catalog/stock") => Page(new { productId = Charger, inventoryLocationId = Store, quantity = 10m }),
                _ when path.EndsWith("/catalog") => Page(new { id = Charger, name = "شاحن USB مزدوج", sku = "CH-USB-2P", minimumSellingPrice = 3000m, priceRevision = 1, photos = Array.Empty<object>() }),
                _ when path.EndsWith("/registers/heartbeat") => new RegisterHeartbeatResultDto(clock(), 24, clock().AddHours(24)),
                _ when path.EndsWith("/sales/sync") => Sale(Record(SyncedSales, body).GetProperty("sale")),
                _ when path.EndsWith("/sales") && request.Method == HttpMethod.Post => Sale(Record(PostedSales, body)),
                _ when path.EndsWith("/sales") => Page(Sold()),
                _ when path.EndsWith("/returns") => Return(body!.Value),
                "api/auth/logout" => new { },
                _ => Page()
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(result), Encoding.UTF8, "application/json") };
        }

        private static SaleDto Sold() =>
            new(Guid.NewGuid(), SoldNumber, Guid.NewGuid(), Branch, Store, User, DateTime.UtcNow, DateTime.UtcNow, null, 3000m,
                [new SaleLineDto(SoldLine, Charger, "شاحن USB مزدوج", "CH-USB-2P", 1, 3000m, 3000m)]) { PaymentMethod = PaymentMethod.Cash };

        private ReturnDto Return(JsonElement body)
        {
            var line = body.GetProperty("lines")[0];
            Assert.Equal(SoldLine, line.GetProperty("salesInvoiceLineId").GetGuid());
            ReturnRestocked = line.GetProperty("restock").GetBoolean();
            return new ReturnDto(Guid.NewGuid(), "RT-BH-00001", body.GetProperty("clientReturnId").GetGuid(), Guid.NewGuid(), User, clock(),
                body.GetProperty("reason").GetString()!, 3000m, []) { RefundMethod = PaymentMethod.Cash };
        }

        private static JsonElement Record(List<JsonElement> list, JsonElement? body) { list.Add(body!.Value); return body.Value; }

        private static SaleDto Sale(JsonElement body)
        {
            var line = body.GetProperty("lines")[0];
            decimal qty = line.GetProperty("quantity").GetDecimal(), price = line.GetProperty("sellingUnitPrice").GetDecimal();
            return new SaleDto(Guid.NewGuid(), "INV-24-00412", body.GetProperty("clientSaleId").GetGuid(), Branch, Store, User, DateTime.UtcNow, DateTime.UtcNow,
                null, qty * price, [new SaleLineDto(Guid.NewGuid(), Charger, "شاحن USB مزدوج", "CH-USB-2P", qty, price, qty * price)])
            { PaymentMethod = (PaymentMethod)body.GetProperty("payment").GetProperty("method").GetInt32() };
        }
    }
}
