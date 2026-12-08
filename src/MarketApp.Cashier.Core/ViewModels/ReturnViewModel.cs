using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Cashier.Core.Sales;
using MarketApp.Domain.Enums;

namespace MarketApp.Cashier.Core.ViewModels;

/// <summary>
/// Returns (branch manager only, BR). A sound item goes back to the branch store; a defective one does not
/// and is charged to the manager at baseline by the server. Refund by cash or Bankak (Ahmed 2026-12-06).
/// </summary>
public sealed partial class ReturnViewModel(ShellViewModel shell) : ScreenViewModel(shell)
{
    public override Screen Key => Screen.Return;
    public override string Title => "مرتجع";
    public override string Glyph => Glyphs.Return;
    public override string FunctionKey => "F8";
    public override bool ManagerOnly => true;
    public override IReadOnlyList<KeyHint> Hints { get; } = [new("F2", "رقم الفاتورة"), new("Enter", "بحث"), new("F12", "تأكيد المرتجع")];

    private string number = "";
    public string InvoiceNumber { get => number; set => SetProperty(ref number, value); }

    private SaleDto? sale;
    public SaleDto? Sale { get => sale; private set { SetProperty(ref sale, value); OnPropertyChanged(nameof(HasSale)); OnPropertyChanged(nameof(SaleHeader)); } }
    public bool HasSale => Sale is not null;
    public string SaleHeader => Sale is null ? "" :
        $"{Fmt.Date(Sale.SoldAtUtc)} · {Fmt.Time(Sale.SoldAtUtc)}   {Sales.CashReceipt.MethodLabel(Sale.PaymentMethod)}";
    public string SaleTotal => Sale is null ? "" : Fmt.Sdg(Sale.Total);
    public ObservableCollection<ReturnLineViewModel> Lines { get; } = [];

    // No default: a defective return is charged to the manager at baseline (BR-SAL-09), so the
    // cashier must choose the condition on purpose instead of confirming a preselected one.
    private bool? defective;
    public bool IsDefective { get => defective == true; set { if (value) SetCondition(true); } }
    public bool IsSound { get => defective == false; set { if (value) SetCondition(false); } }
    private void SetCondition(bool? value)
    {
        if (defective == value) return;
        defective = value;
        OnPropertyChanged(nameof(IsDefective)); OnPropertyChanged(nameof(IsSound)); Recalc();
    }

    private PaymentMethod refund = PaymentMethod.Cash;
    public bool RefundCash { get => refund == PaymentMethod.Cash; set { if (value) { refund = PaymentMethod.Cash; Recalc(); } } }
    public bool RefundBankak { get => refund == PaymentMethod.Bankak; set { if (value) { refund = PaymentMethod.Bankak; Recalc(); } } }

    private string note = "";
    public string Note { get => note; set => SetProperty(ref note, value); }

    public int SelectedCount => Lines.Count(l => l.IsSelected);
    public string SelectedQuantity => Fmt.Qty(Lines.Where(l => l.IsSelected).Sum(l => l.Quantity ?? 0));
    public decimal Refund => Lines.Where(l => l.IsSelected && l.Problem is null).Sum(l => (l.Quantity ?? 0) * l.UnitPrice);
    public string RefundText => Fmt.Sdg(Refund);
    public string StockEffect => defective switch { true => "لا يعود إلى المخزون", false => "يعود إلى مخزون الفرع", null => "حالة الصنف لم تُحدد" };
    public string StockEffectAmount => defective is null ? SelectedQuantity : $"{SelectedQuantity} {(IsDefective ? "معيبة" : "سليمة")}";
    public string? Problem =>
        Sale is null ? "ابحث عن الفاتورة أولاً"
        : SelectedCount == 0 ? "اختر صنفاً واحداً على الأقل"
        : Lines.FirstOrDefault(l => l.IsSelected && l.Problem is not null)?.Problem
        ?? (defective is null ? "اختر حالة الصنف: سليم أو معيب" : null);
    public bool CanConfirm => Problem is null && !IsBusy;

    internal void Recalc()
    {
        foreach (var n in new[] { nameof(SelectedCount), nameof(SelectedQuantity), nameof(RefundText), nameof(StockEffect), nameof(StockEffectAmount),
            nameof(Problem), nameof(CanConfirm), nameof(RefundCash), nameof(RefundBankak) })
            OnPropertyChanged(n);
    }

    /// <summary>Opens the screen with an invoice from the invoices list.</summary>
    public async Task OpenAsync(string invoiceNumber)
    {
        InvoiceNumber = invoiceNumber;
        await Shell.GoAsync(Screen.Return);
        await FindAsync();
    }

    [RelayCommand]
    public Task FindAsync() => RunAsync(async () =>
    {
        Sale = null; Lines.Clear();
        string n = InvoiceNumber.Trim();
        if (n.Length == 0) throw new InvalidOperationException("اكتب رقم الفاتورة");
        var ctx = Shell.Context;
        var page = await ctx.Api.GetAsync<PagedResult<SaleDto>>($"api/branches/{ctx.Branch!.Id}/sales?PageNumber=1&PageSize=5&Search={Uri.EscapeDataString(n)}");
        var found = page.Items.FirstOrDefault(s => string.Equals(s.Number, n, StringComparison.OrdinalIgnoreCase))
            ?? page.Items.FirstOrDefault(s => s.Notes?.EndsWith(n, StringComparison.OrdinalIgnoreCase) == true)
            ?? (page.Items.Count == 1 ? page.Items[0] : null)
            ?? throw new InvalidOperationException("لم نجد فاتورة بهذا الرقم في هذا الفرع");
        Sale = found;
        SetCondition(null);
        refund = found.PaymentMethod == PaymentMethod.Bankak ? PaymentMethod.Bankak : PaymentMethod.Cash;
        Lines.ReplaceWith(found.Lines.Select(l => new ReturnLineViewModel(this, l)));
        Recalc();
    });

    public override Task PrimaryAsync() { OpenConfirm(); return Task.CompletedTask; }

    [RelayCommand]
    private void OpenConfirm()
    {
        if (!CanConfirm) { Error = Problem; return; }
        var lines = Lines.Where(l => l.IsSelected).Select(l => $"{l.Name} × {Fmt.Qty(l.Quantity!.Value)}");
        Shell.Dialog = new ConfirmDialogViewModel(Shell,
            IsDefective ? "تأكيد مرتجع معيب" : "تأكيد مرتجع سليم",
            IsDefective ? $"الصنف معيب ولن يعود إلى مخزون الفرع، ويُرد {RefundText} للعميل. هل تؤكد؟"
                        : $"الصنف يعود إلى مخزون الفرع، ويُرد {RefundText} للعميل. هل تؤكد؟",
            "يُرد للعميل", RefundText,
            [("الفاتورة", Sale!.Number), ("الصنف", string.Join("، ", lines)), ("طريقة الرد", refund == PaymentMethod.Cash ? "نقداً من الدرج" : "بنكك")],
            "نعم، أكّد المرتجع", SubmitAsync);
    }

    private async Task SubmitAsync()
    {
        var ctx = Shell.Context;
        string reason = (IsDefective ? "مرتجع معيب" : "مرتجع سليم") + (string.IsNullOrWhiteSpace(Note) ? "" : " · " + Note.Trim());
        var result = await ctx.Api.PostAsync<ReturnDto>($"api/branches/{ctx.Branch!.Id}/sales/{Sale!.Id}/returns", new CreateReturnDto
        {
            ClientReturnId = Guid.NewGuid(), Reason = reason, RefundMethod = refund,
            Lines = Lines.Where(l => l.IsSelected).Select(l => new CreateReturnLineDto
            { SalesInvoiceLineId = l.LineId, Quantity = l.Quantity!.Value, Restock = !IsDefective }).ToList()
        });
        Shell.Sync.Record(new Operation(OperationKind.Return, result.Number, Refund, ctx.UtcNow(), false));
        // The customer gets a refund slip as proof, and the drawer has paper behind the cash that left it.
        var slip = new CashReceipt(result.Number, ctx.Branch.Name, ctx.User!.Name, result.CreatedAtUtc, result.Refund,
            Lines.Where(l => l.IsSelected).Select(l => new ReceiptLine(l.Name, l.Sku, l.Quantity!.Value, l.UnitPrice, l.Quantity!.Value * l.UnitPrice)).ToList(), false)
            { IsReturn = true, ReturnOf = Sale!.Number, Method = refund };
        string done = $"سُجّل المرتجع {result.Number} · يُردّ {Fmt.Sdg(result.Refund)} للعميل {(refund == PaymentMethod.Cash ? "نقداً من الدرج" : "عبر بنكك")}";
        if (Shell.Printer.TryPrint(slip, out var printError)) Shell.ShowToast(done);
        else Shell.ShowToast($"{done} · لم يُطبع الإيصال: {printError}", warning: true);
        if (!IsDefective) try { await ctx.RefreshCatalogAsync(); } catch (HttpRequestException) { }
        Sale = null; Lines.Clear(); InvoiceNumber = ""; Note = ""; SetCondition(null); Recalc();
    }
}

public sealed partial class ReturnLineViewModel : ObservableObject
{
    private readonly ReturnViewModel owner;
    public ReturnLineViewModel(ReturnViewModel owner, SaleLineDto line)
    {
        this.owner = owner;
        LineId = line.Id; Name = line.ProductName; Sku = line.Sku;
        Sold = line.Quantity; Returned = line.ReturnedQuantity; UnitPrice = line.SellingUnitPrice;
    }
    public Guid LineId { get; }
    public string Name { get; }
    public string Sku { get; }
    public decimal Sold { get; }
    public decimal Returned { get; }
    public decimal UnitPrice { get; }
    public decimal Left => Sold - Returned;
    public string SoldText => Fmt.Qty(Sold);
    public string ReturnedText => Fmt.Qty(Returned);
    public string PriceText => Fmt.Money(UnitPrice);
    public bool CanReturn => Left > 0;

    private bool selected;
    public bool IsSelected
    {
        get => selected;
        set
        {
            if (!CanReturn || !SetProperty(ref selected, value)) return;
            if (value && string.IsNullOrWhiteSpace(QuantityText)) QuantityText = Fmt.Qty(Math.Min(1, Left));
            owner.Recalc();
        }
    }

    private string quantityText = "";
    public string QuantityText
    {
        get => quantityText;
        set
        {
            if (!SetProperty(ref quantityText, value)) return;
            if (Quantity > 0 && !selected) { selected = true; OnPropertyChanged(nameof(IsSelected)); }
            OnPropertyChanged(nameof(Problem));
            owner.Recalc();
        }
    }
    public decimal? Quantity => Fmt.Parse(QuantityText);
    public string? Problem =>
        !IsSelected ? null
        : Quantity is not decimal q || q <= 0 ? $"اكتب كمية المرتجع لـ {Name}"
        : q > Left ? $"أقصى كمية يمكن إرجاعها من {Name} هي {Fmt.Qty(Left)}"
        : null;
}

/// <summary>A yes/no confirmation with an amount box and detail rows, as in the design.</summary>
public sealed partial class ConfirmDialogViewModel(ShellViewModel shell, string title, string message, string amountLabel, string amount,
    IReadOnlyList<(string Label, string Value)> rows, string confirmText, Func<Task> action, bool danger = false) : ObservableObject, IDialog
{
    public string Title { get; } = title;
    public string Message { get; } = message;
    public string AmountLabel { get; } = amountLabel;
    public string Amount { get; } = amount;
    public bool HasAmount => !string.IsNullOrEmpty(Amount);
    public IEnumerable<KeyValuePair<string, string>> Rows { get; } = rows.Select(r => new KeyValuePair<string, string>(r.Label, r.Value)).ToList();
    public string ConfirmText { get; } = confirmText;
    public bool Danger { get; } = danger;
    private bool busy;
    public bool IsBusy { get => busy; private set => SetProperty(ref busy, value); }
    private string? error;
    public string? Error { get => error; private set => SetProperty(ref error, value); }

    [RelayCommand]
    public async Task ConfirmAsync()
    {
        if (IsBusy) return;
        IsBusy = true; Error = null;
        try { await action(); shell.Dialog = null; }
        catch (HttpRequestException e) when (e.StatusCode is null or >= System.Net.HttpStatusCode.InternalServerError)
        { shell.Context.MarkOffline(); shell.RefreshConnection(); Error = "تعذر الاتصال بالخادم. هذه العملية تحتاج اتصالاً بالإنترنت."; }
        catch (HttpRequestException e) { Error = e.Message; }
        catch (InvalidOperationException e) { Error = e.Message; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    public Task CancelAsync() { if (!IsBusy) shell.Dialog = null; return Task.CompletedTask; }
}
