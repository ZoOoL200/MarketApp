using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Services;
using MarketApp.Cashier.Core.Offline;
using MarketApp.Cashier.Core.Sales;
using MarketApp.Domain.Enums;

namespace MarketApp.Cashier.Core.ViewModels;

/// <summary>
/// The payment dialog. BR-FIN-07 / Ahmed 2026-12-06: Bankak is selected first, one tap switches to cash;
/// mixed = a cash part, Bankak takes the rest. Cash shows the change to give back.
/// </summary>
public sealed partial class PaymentViewModel : ObservableObject, IDialog
{
    private readonly ShellViewModel shell;
    private readonly SaleViewModel sale;
    private readonly PaymentDraft draft = new();
    private readonly Guid clientSaleId = Guid.NewGuid();

    public PaymentViewModel(ShellViewModel shell, SaleViewModel sale)
    {
        this.shell = shell; this.sale = sale;
        Total = sale.Cart.Total;
    }

    public decimal Total { get; }
    public string TotalText => Fmt.Money(Total);
    public PaymentMethod Method
    {
        get => draft.Method;
        set { if (draft.Method == value) return; draft.Method = value; OnPropertyChanged(); Changed(); }
    }
    public bool IsCash => Method == PaymentMethod.Cash;
    public bool IsBankak => Method == PaymentMethod.Bankak;
    public bool IsMixed => Method == PaymentMethod.Mixed;

    [RelayCommand] private void UseCash() => Method = PaymentMethod.Cash;
    [RelayCommand] private void UseBankak() => Method = PaymentMethod.Bankak;
    [RelayCommand] private void UseMixed() => Method = PaymentMethod.Mixed;

    // Cash: what the customer handed over (optional; only for the change).
    private string receivedText = "";
    public string ReceivedText { get => receivedText; set { if (SetProperty(ref receivedText, value)) Changed(); } }
    public string ExactText => Fmt.Money(Total);
    /// <summary>The next round note amount above the total (e.g. 45,000 → 50,000).</summary>
    public decimal RoundUp
    {
        get
        {
            // Next round note amount: 45,000 → 50,000; 325,000 → 350,000. An exact round total has none.
            decimal step = Total < 10_000 ? 1_000 : Total < 100_000 ? 5_000 : 50_000;
            return Math.Ceiling(Total / step) * step;
        }
    }
    public string RoundUpText => Fmt.Money(RoundUp);
    public bool HasRoundUp => RoundUp > Total;
    [RelayCommand] private void Exact() => ReceivedText = Fmt.Money(Total);
    [RelayCommand] private void Round() => ReceivedText = Fmt.Money(RoundUp);
    public decimal? Received => Fmt.Parse(ReceivedText);
    public string? ChangeText => IsCash && Received is decimal r && r >= Total ? Fmt.Money(r - Total) : null;
    public string? ShortText => IsCash && Received is decimal r && r < Total ? Fmt.Money(Total - r) : null;

    // Mixed: the cash part; Bankak is the rest.
    private string cashPartText = "";
    public string CashPartText
    {
        get => cashPartText;
        set { if (SetProperty(ref cashPartText, value)) { draft.CashAmount = Fmt.Parse(value); Changed(); } }
    }
    public string BankakPartText => Fmt.Money(Math.Max(0, Total - (draft.CashAmount ?? 0)));

    public string BankakReference
    {
        get => draft.BankakReference ?? "";
        set { draft.BankakReference = string.IsNullOrWhiteSpace(value) ? null : value; Changed(); }
    }

    private bool print = true;
    public bool PrintReceipt { get => print; set => SetProperty(ref print, value); }

    public string? Problem => draft.Problem(Total) ?? (ShortText is not null ? "المبلغ المستلم أقل من الإجمالي" : null);
    public bool CanConfirm => Problem is null && !busy;
    private bool busy;
    public bool IsBusy { get => busy; private set { SetProperty(ref busy, value); OnPropertyChanged(nameof(CanConfirm)); } }
    private string? error;
    public string? Error { get => error; private set => SetProperty(ref error, value); }

    private void Changed()
    {
        foreach (var name in new[] { nameof(IsCash), nameof(IsBankak), nameof(IsMixed), nameof(ChangeText), nameof(ShortText),
            nameof(BankakPartText), nameof(Problem), nameof(CanConfirm), nameof(BankakReference) })
            OnPropertyChanged(name);
    }

    [RelayCommand]
    public Task CancelAsync() { if (!IsBusy) shell.Dialog = null; return Task.CompletedTask; }

    [RelayCommand]
    public async Task ConfirmAsync()
    {
        if (!CanConfirm) return;
        IsBusy = true; Error = null;
        var ctx = shell.Context;
        try
        {
            var payment = draft.ToDto(Total);
            var request = sale.Cart.ToSale(ctx.Store!.Id, payment, clientSaleId);
            CashReceipt receipt;
            bool queued = false;
            if (ctx.IsOnline)
            {
                try
                {
                    var posted = await ctx.Api.PostAsync<SaleDto>($"api/branches/{ctx.Branch!.Id}/sales", request);
                    receipt = CashReceipt.Posted(posted, ctx.Branch.Name, ctx.User!.Name);
                }
                catch (HttpRequestException e) when (e.StatusCode is null or >= System.Net.HttpStatusCode.InternalServerError)
                {
                    ctx.MarkOffline();
                    receipt = Queue(request);
                    queued = true;
                }
            }
            else { receipt = Queue(request); queued = true; }
            ctx.TakeFromStock(request.Lines.Select(l => (l.ProductId, l.Quantity)));
            shell.Sync.Record(new Operation(OperationKind.Sale, receipt.Number, receipt.Total, ctx.UtcNow(), queued));
            string? printError = null;
            bool printed = PrintReceipt && shell.Printer.TryPrint(receipt, out printError);
            sale.Completed();
            shell.RefreshConnection();
            shell.Dialog = new ReceiptDialogViewModel(shell, receipt, printed, printError, queued);
        }
        catch (HttpRequestException e) { Error = e.Message; }
        catch (InvalidOperationException e) { Error = e.Message; }
        finally { IsBusy = false; }
    }

    /// <summary>Offline: keep the sale on this PC with a provisional receipt (BR-SAL-12).</summary>
    private CashReceipt Queue(CreateSaleDto request)
    {
        var ctx = shell.Context;
        if (!ctx.CanSell) throw new InvalidOperationException("البيع متوقف: مرّت 24 ساعة دون اتصال. اتصل بالإنترنت لتحديث الأسعار.");
        var now = ctx.UtcNow();
        var day = SaleReceiptNumber.BusinessDay(now);
        // Final number with this register's code; a register that never got its code keeps the old provisional reference.
        string number = ctx.Numbers.Next(ctx.Branch!.Id, ctx.Branch.Code, day) ?? SaleReceiptNumber.OfflineReference(request.ClientSaleId, day);
        request.Notes = SaleReceiptNumber.OfflineNotePrefix + number;
        var receipt = CashReceipt.ForQueuedSale(number, ctx.Branch!.Name, ctx.User!.Name, now, sale.Cart, draft);
        ctx.Outbox.Save(new QueuedSale(ctx.Branch.Id, ctx.User.Id, new SyncSaleDto { SoldAtUtc = now, Sale = request }, receipt));
        return receipt;
    }
}

/// <summary>"تم البيع": receipt preview, reprint, Enter for a new invoice.</summary>
public sealed partial class ReceiptDialogViewModel(ShellViewModel shell, CashReceipt receipt, bool printed, string? printError, bool queued)
    : ObservableObject, IDialog
{
    public CashReceipt Receipt { get; } = receipt;
    public ReceiptPreview Preview { get; } = new(receipt);
    public bool Queued { get; } = queued;
    private string message = printed ? "أُرسل الإيصال إلى طابعة الكاشير. إن لم يخرج، اضغط إعادة الطباعة."
        : printError is not null ? $"لم يُطبع الإيصال: {printError}" : "لم تُطبع الفاتورة. يمكنك طباعتها الآن.";
    public string Message { get => message; private set => SetProperty(ref message, value); }
    public string? QueuedNote => Queued ? "حُفظت الفاتورة على الجهاز وتُرسل تلقائياً عند الاتصال." : null;

    [RelayCommand]
    private void Reprint() => Message = shell.Printer.TryPrint(Receipt with { IsCopy = true }, out var e) ? "أُرسلت نسخة الإيصال إلى الطابعة." : $"لم يُطبع الإيصال: {e}";

    public Task ConfirmAsync() { shell.Dialog = null; return Task.CompletedTask; }
    public Task CancelAsync() => ConfirmAsync();
    [RelayCommand] private Task NewInvoice() => ConfirmAsync();
}

/// <summary>Text of an 80mm receipt, shared by the on-screen preview and the printer.</summary>
public sealed class ReceiptPreview(CashReceipt r)
{
    public string Branch => $"{r.Branch} · إكسسوارات السيارات";
    public string Number => r.Number;
    public string When => $"{Fmt.Date(r.SoldAtUtc)} · {Fmt.Time(r.SoldAtUtc)}";
    public string Seller => r.Seller;
    public string Title => string.Join(" · ", new[] { IsReturn ? "إيصال مرتجع" : "", r.IsCopy ? "نسخة" : "", r.Provisional ? "إيصال مؤقت · بانتظار المزامنة" : "" }.Where(t => t.Length > 0));
    public bool IsReturn => r.ReturnOf is not null;
    public string NumberLabel => IsReturn ? "المرتجع" : "الفاتورة";
    public string SellerLabel => IsReturn ? "المدير" : "البائع";
    public string TotalLabel => IsReturn ? "المبلغ المردود" : "الإجمالي";
    public string MethodLabel => IsReturn ? "طريقة الرد" : "الدفع";
    public string? ReturnOf => r.ReturnOf;
    public string? Note => r.Note;
    public IEnumerable<ReceiptPreviewLine> Lines => r.Lines.Select(l => new ReceiptPreviewLine(l.Name, $"{Fmt.Money(l.Price)} × {Fmt.Qty(l.Quantity)}", Fmt.Money(l.Total)));
    public string Total => Fmt.Sdg(r.Total);
    public string Method => r.Method is null ? "" : CashReceipt.MethodLabel(r.Method);
    public string? Split => r.Method == PaymentMethod.Mixed ? $"نقداً {Fmt.Money(r.CashSdg)} · بنكك {Fmt.Money(r.BankakSdg)}" : null;
    public string? Reference => string.IsNullOrEmpty(r.BankakReference) ? null : $"مرجع بنكك {r.BankakReference}";
    public string? Original => r.OriginalReference;
}

public sealed record ReceiptPreviewLine(string Name, string QuantityPrice, string Total);
