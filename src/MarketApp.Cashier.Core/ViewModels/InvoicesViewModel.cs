using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Cashier.Core.Sales;
using MarketApp.Domain.Enums;

namespace MarketApp.Cashier.Core.ViewModels;

/// <summary>Recent invoices of the branch (and sales still waiting on this PC), with reprint and return.</summary>
public sealed partial class InvoicesViewModel : ScreenViewModel
{
    public InvoicesViewModel(ShellViewModel shell) : base(shell)
    {
        Filters = [new(null, "الكل") { IsSelected = true }, new(PaymentMethod.Cash, "نقداً"), new(PaymentMethod.Bankak, "بنكك"), new(PaymentMethod.Mixed, "مختلط")];
    }
    public override Screen Key => Screen.Invoices;
    public override string Title => "الفواتير";
    public override string Glyph => Glyphs.Invoices;
    public override string FunctionKey => "F5";
    public override IReadOnlyList<KeyHint> Hints { get; } = [new("F2", "رقم الفاتورة"), new("↑↓", "اختيار"), new("F12", "إعادة الطباعة")];

    public IReadOnlyList<FilterOption<PaymentMethod?>> Filters { get; }
    private readonly List<InvoiceRow> all = [];
    public ObservableCollection<InvoiceRow> Rows { get; } = [];

    private string query = "";
    public string Query { get => query; set { if (SetProperty(ref query, value)) Apply(); } }

    private InvoiceRow? selected;
    public InvoiceRow? Selected
    {
        get => selected;
        set { if (SetProperty(ref selected, value)) { OnPropertyChanged(nameof(Preview)); OnPropertyChanged(nameof(HasSelection)); OnPropertyChanged(nameof(CanReturn)); } }
    }
    public ReceiptPreview? Preview => Selected is null ? null : new ReceiptPreview(Selected.Receipt);
    public bool HasSelection => Selected is not null;
    public bool CanReturn => Selected is { Queued: false } s && Shell.Context.User?.IsManager == true && s.Status != "مرتجع كامل";

    private SellerDaySummaryDto? myDay;
    /// <summary>The signed-in user's own sales today (Sudan day), from the server; null offline.</summary>
    public SellerDaySummaryDto? MyDay
    {
        get => myDay;
        set { if (SetProperty(ref myDay, value)) { OnPropertyChanged(nameof(MyDayTitle)); OnPropertyChanged(nameof(MyDayText)); } }
    }
    public string MyDayTitle => "ملخص ورديتي اليوم";
    public string? MyDayText => MyDay is not { } d ? null
        : d.SalesCount == 0 && d.ReturnsCount == 0 ? "لا مبيعات مسجلة باسمك اليوم."
        : $"{d.SalesCount} فاتورة · {Fmt.Sdg(d.SalesSdg)} (نقداً {Fmt.Money(d.CashSdg)} · بنكك {Fmt.Money(d.BankakSdg)})"
          + (d.ReturnsCount > 0 ? $" · مرتجعات {d.ReturnsCount}: {Fmt.Money(d.RefundsSdg)}" : "");

    [RelayCommand]
    private void Filter(FilterOption<PaymentMethod?> option)
    {
        foreach (var f in Filters) f.IsSelected = f == option;
        Apply();
    }

    public override Task ActivateAsync() => RunAsync(async () =>
    {
        var ctx = Shell.Context;
        all.Clear();
        foreach (var q in ctx.Outbox.Read(ctx.Branch!.Id).OrderByDescending(q => q.Submission.SoldAtUtc))
            all.Add(InvoiceRow.FromQueued(q.Receipt, q.Submission.Sale.Payment?.Method, ctx.UtcNow()));
        if (ctx.IsOnline)
        {
            var page = await ctx.Api.GetAsync<PagedResult<SaleDto>>($"api/branches/{ctx.Branch.Id}/sales?PageNumber=1&PageSize=100");
            all.AddRange(page.Items.Select(s => InvoiceRow.FromSale(s, ctx.Branch.Name, s.SoldByName.Length > 0 ? s.SoldByName : s.SoldByUserId == ctx.User!.Id ? ctx.User.Name : "", ctx.UtcNow())));
            try { MyDay = await ctx.Api.GetAsync<SellerDaySummaryDto>($"api/reports/my-day/{ctx.Branch.Id}"); }
            catch (HttpRequestException) { MyDay = null; } // an older server without the summary: the list still works
        }
        else MyDay = null;
        Apply();
        Selected ??= Rows.FirstOrDefault();
    });

    private void Apply()
    {
        var method = Filters.First(f => f.IsSelected).Value;
        string q = Query.Trim();
        Rows.ReplaceWith(all.Where(r => (method is null || r.Method == method) &&
            (q.Length == 0 || r.Number.Contains(q, StringComparison.OrdinalIgnoreCase))));
        foreach (var f in Filters) f.Label = f.Value switch { null => "الكل", PaymentMethod.Cash => "نقداً", PaymentMethod.Bankak => "بنكك", _ => "مختلط" };
        if (Selected is not null && !Rows.Contains(Selected)) Selected = Rows.FirstOrDefault();
    }

    public override Task PrimaryAsync() { Reprint(); return Task.CompletedTask; }

    [RelayCommand]
    private void Reprint()
    {
        if (Selected is null) return;
        Shell.ShowToast(Shell.Printer.TryPrint(Selected.Receipt with { IsCopy = true }, out var e) ? $"أُرسلت نسخة {Selected.Number} إلى الطابعة" : $"لم يُطبع الإيصال: {e}");
    }

    [RelayCommand]
    private Task ReturnFromInvoice() => Selected is null ? Task.CompletedTask : Shell.Return.OpenAsync(Selected.Number);
}

public sealed record InvoiceRow(string Number, string Time, string Day, PaymentMethod? Method, decimal Total, string ItemsText,
    string Status, Tone StatusTone, bool Queued, CashReceipt Receipt)
{
    public string MethodText => CashReceipt.MethodLabel(Method);
    public string TotalText => Fmt.Money(Total);
    public bool HasBadge => StatusTone != Tone.Neutral;

    private static string Items(int n) => n switch { 1 => "صنف واحد", 2 => "صنفان", <= 10 => $"{n} أصناف", _ => $"{n} صنفاً" };

    public static InvoiceRow FromSale(SaleDto s, string branch, string seller, DateTime now)
    {
        decimal sold = s.Lines.Sum(l => l.Quantity), back = s.Lines.Sum(l => l.ReturnedQuantity);
        var (status, tone) = back <= 0 ? ("مكتمل", Tone.Neutral) : back >= sold ? ("مرتجع كامل", Tone.Info) : ("مرتجع جزئي", Tone.Info);
        return new(s.Number, Fmt.Time(s.SoldAtUtc), Fmt.Day(s.SoldAtUtc, now), s.PaymentMethod, s.Total,
            Items(s.Lines.Select(l => l.ProductId).Distinct().Count()), status, tone, false, CashReceipt.Posted(s, branch, seller));
    }

    public static InvoiceRow FromQueued(CashReceipt r, PaymentMethod? method, DateTime now) =>
        new(r.Number, Fmt.Time(r.SoldAtUtc), Fmt.Day(r.SoldAtUtc, now), method ?? r.Method, r.Total, Items(r.Lines.Count),
            "بانتظار المزامنة", Tone.Warning, true, r);
}
