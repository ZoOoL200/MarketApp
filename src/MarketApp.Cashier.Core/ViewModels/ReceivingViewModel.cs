using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MarketApp.Application.DTOs.StockTransfers;

namespace MarketApp.Cashier.Core.ViewModels;

/// <summary>
/// Receiving a shipment into the branch store (manager). Each transfer is received in one go; the manager counts
/// every item. A shortage or surplus is reported with a note and goes to the owner for review (BR-TRF). A surplus is
/// not added to stock: the owner sends a corrective transfer for it.
/// </summary>
public sealed partial class ReceivingViewModel(ShellViewModel shell) : ScreenViewModel(shell)
{
    public override Screen Key => Screen.Receiving;
    public override string Title => "الاستلام";
    public override string Glyph => Glyphs.Receiving;
    public override string FunctionKey => "F3";
    public override bool ManagerOnly => true;
    public override IReadOnlyList<KeyHint> Hints { get; } = [new("F2", "الكمية المستلمة"), new("Enter", "التالي"), new("F12", "تأكيد الاستلام")];

    public ObservableCollection<ShipmentCard> Shipments { get; } = [];
    public ObservableCollection<ReceiveLineViewModel> Lines { get; } = [];

    private ShipmentCard? selected;
    public ShipmentCard? Selected
    {
        get => selected;
        set
        {
            if (!SetProperty(ref selected, value)) return;
            foreach (var s in Shipments) s.IsSelected = s == value;
            Lines.ReplaceWith(value?.Transfer.Lines.OrderBy(l => l.LineNumber).Select(l => new ReceiveLineViewModel(this, l, NameOf(l.ProductId), SkuOf(l.ProductId), value.IsOpen)) ?? []);
            Note = value?.Transfer.ReceiptNote ?? "";
            Recalc();
        }
    }

    private string NameOf(Guid id) => Shell.Context.Catalog.TryGetValue(id, out var p) ? p.Name : "صنف";
    private string SkuOf(Guid id) => Shell.Context.Catalog.TryGetValue(id, out var p) ? p.Sku : "";

    private string note = "";
    public string Note { get => note; set { if (SetProperty(ref note, value)) Recalc(); } }

    public bool IsOpen => Selected?.IsOpen == true;
    public int ItemCount => Lines.Count;
    public string SentTotal => Fmt.Qty(Lines.Sum(l => l.Sent)) + " وحدة";
    // Surplus never enters stock (approved 2026-12-11): the branch takes in at most what was sent.
    public string ReceivedTotal => Fmt.Qty(Lines.Sum(l => Math.Min(l.Received ?? 0, l.Sent))) + " وحدة";
    public bool HasSurplus => Lines.Any(l => l.Surplus > 0);
    public string SurplusTotal => Fmt.Qty(Lines.Sum(l => l.Surplus)) + " وحدة";
    public int SurplusCount => Lines.Count(l => l.Surplus > 0);
    public int DifferenceCount => Lines.Count(l => l.Received is decimal r && r != l.Sent);
    public bool HasDifference => DifferenceCount > 0;
    public int Uncounted => Lines.Count(l => l.Received is null);
    public string? Problem =>
        Selected is null ? "لا توجد شحنة بانتظار الاستلام"
        : !IsOpen ? "استُلمت هذه الشحنة"
        : Lines.FirstOrDefault(l => l.Error is not null)?.Error
        ?? (Uncounted > 0 ? $"اكتب الكمية المستلمة لكل الأصناف · تبقّى {Uncounted}" : null)
        ?? (HasDifference && Note.Trim().Length < 3 ? "اكتب ملاحظة توضح الفرق" : null);
    public bool CanConfirm => Problem is null && !IsBusy;

    internal void Recalc()
    {
        foreach (var n in new[] { nameof(IsOpen), nameof(ItemCount), nameof(SentTotal), nameof(ReceivedTotal), nameof(HasSurplus), nameof(SurplusTotal), nameof(DifferenceCount),
            nameof(HasDifference), nameof(Uncounted), nameof(Problem), nameof(CanConfirm) })
            OnPropertyChanged(n);
    }

    public override Task ActivateAsync() => RunAsync(async () =>
    {
        var ctx = Shell.Context;
        var all = await ctx.Api.PagesAsync<StockTransferDto>("api/stock-transfers");
        var mine = all.Where(t => t.DestinationLocationId == ctx.Store!.Id).ToList();
        var open = mine.Where(t => t.Status == "InTransit").OrderBy(t => t.ShippedAtUtc);
        var done = mine.Where(t => t.Status == "Received").OrderByDescending(t => t.ReceivedAtUtc).Take(3);
        var now = ctx.UtcNow();
        Shipments.ReplaceWith(open.Concat(done).Select(t => new ShipmentCard(t, now)));
        Selected = Shipments.FirstOrDefault(s => s.Transfer.Id == Selected?.Transfer.Id) ?? Shipments.FirstOrDefault();
    });

    [RelayCommand]
    private void Select(ShipmentCard card) => Selected = card;

    [RelayCommand]
    private void FillSent() { foreach (var l in Lines.Where(l => l.Received is null)) l.ReceivedText = Fmt.Qty(l.Sent); }

    public override Task PrimaryAsync() { OpenConfirm(); return Task.CompletedTask; }

    [RelayCommand]
    private void OpenConfirm()
    {
        if (!CanConfirm) { Error = Problem; return; }
        Shell.Dialog = new ConfirmDialogViewModel(Shell, "تأكيد الاستلام",
            HasDifference ? $"يوجد فرق في {DifferenceCount} صنف ويُرسل للمالك للمراجعة." + (SurplusCount > 0 ? " الزيادة لا تدخل المخزون حتى يرسل المالك تحويلاً تصحيحياً؛ احفظها جانباً ولا تبعها." : "") + " بعد التأكيد تصبح الأصناف في مخزون الفرع ومسؤوليتك."
                          : "الكميات مطابقة للمرسل. بعد التأكيد تصبح الأصناف في مخزون الفرع ومسؤوليتك.",
            "المستلَم", ReceivedTotal,
            [("الشحنة", Selected!.Number), ("من", Selected.From), ("الأصناف", ItemCount.ToString())],
            "نعم، أكّد الاستلام", SubmitAsync);
    }

    private async Task SubmitAsync()
    {
        var ctx = Shell.Context;
        var t = Selected!.Transfer;
        await ctx.Api.PostAsync<StockTransferDto>($"api/stock-transfers/{t.Id}/receive", new ReceiveStockTransferDto
        {
            Note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim(),
            Lines = Lines.Where(l => l.Received != l.Sent).Select(l => new ReceiveStockTransferLineDto
            { StockTransferLineId = l.LineId, ShortQuantity = Math.Max(l.Sent - l.Received!.Value, 0), SurplusQuantity = l.Surplus }).ToList()
        });
        Shell.Sync.Record(new Operation(OperationKind.Receipt, t.Number, null, ctx.UtcNow(), false));
        Shell.ShowToast($"استُلمت الشحنة {t.Number}");
        try { await ctx.RefreshCatalogAsync(); } catch (HttpRequestException) { }
        await ActivateAsync();
    }
}

public sealed class ShipmentCard(StockTransferDto t, DateTime now) : ObservableObject
{
    public StockTransferDto Transfer { get; } = t;
    public string Number => Transfer.Number;
    public string From => Transfer.SourceLocationName ?? "المخزن الرئيسي";
    public bool IsOpen => Transfer.Status == "InTransit";
    public string Status => IsOpen ? "بانتظار الاستلام" : "استُلمت";
    public string Detail => $"{From} · أُرسلت {(Transfer.ShippedAtUtc is DateTime s ? Fmt.DayTime(s, now) : "—")} · {Transfer.Lines.Count} أصناف";
    private bool selected;
    public bool IsSelected { get => selected; set => SetProperty(ref selected, value); }
}

public sealed partial class ReceiveLineViewModel : ObservableObject
{
    private readonly ReceivingViewModel owner;
    public ReceiveLineViewModel(ReceivingViewModel owner, StockTransferLineDto line, string name, string sku, bool open)
    {
        this.owner = owner;
        LineId = line.Id; Name = name; Sku = sku; Sent = line.Quantity; IsOpen = open;
        if (!open) receivedText = Fmt.Qty(line.ReceivedQuantity + line.SurplusQuantity);
    }
    public Guid LineId { get; }
    public string Name { get; }
    public string Sku { get; }
    public decimal Sent { get; }
    public bool IsOpen { get; }
    public string SentText => Fmt.Qty(Sent);

    private string receivedText = "";
    public string ReceivedText
    {
        get => receivedText;
        set { if (SetProperty(ref receivedText, value)) { Notify(); owner.Recalc(); } }
    }
    public decimal? Received => string.IsNullOrWhiteSpace(ReceivedText) ? null : Fmt.Parse(ReceivedText);
    public decimal Surplus => Received is decimal r && r > Sent ? r - Sent : 0;
    public string? Error => Received is decimal r && r < 0 ? $"الكمية المستلمة من {Name} لا تكون سالبة"
        : !string.IsNullOrWhiteSpace(ReceivedText) && Received is null ? $"اكتب رقماً صحيحاً لـ {Name}" : null;
    public string DifferenceText => Received is not decimal r ? "لم تُعدّ بعد" : r == Sent ? "مطابق" : r < Sent ? $"ناقص {Fmt.Qty(Sent - r)}" : $"زيادة {Fmt.Qty(r - Sent)} · للمالك، لا تدخل المخزون";
    public Tone DifferenceTone => Received is not decimal r ? Tone.Muted : r == Sent ? Tone.Ok : r > Sent ? Tone.Warning : Tone.Error;
    private void Notify() { OnPropertyChanged(nameof(Received)); OnPropertyChanged(nameof(Surplus)); OnPropertyChanged(nameof(Error)); OnPropertyChanged(nameof(DifferenceText)); OnPropertyChanged(nameof(DifferenceTone)); }
}
