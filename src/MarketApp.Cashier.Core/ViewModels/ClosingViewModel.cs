using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Domain.Enums;

namespace MarketApp.Cashier.Core.ViewModels;

/// <summary>
/// Daily closing (manager): everything not yet closed (BR-CLS-10). The manager counts the drawer; the float,
/// held surplus and cash of offline sales held for review stay in the drawer, so they are part of the expected count.
/// </summary>
public sealed partial class ClosingViewModel(ShellViewModel shell) : ScreenViewModel(shell)
{
    public override Screen Key => Screen.Close;
    public override string Title => "الإقفال";
    public override string Glyph => Glyphs.Close;
    public override string FunctionKey => "F10";
    public override bool ManagerOnly => true;
    public override IReadOnlyList<KeyHint> Hints { get; } = [new("F2", "النقد المعدود"), new("F12", "إرسال الإقفال")];

    /// <summary>Cash that should be in the drawer: same formula as the server's CashDifference.</summary>
    public static decimal ExpectedInDrawer(DailyClosingPreviewDto p) => p.ExpectedCash + p.CashFloat + p.HeldCash + p.PendingOfflineCash;

    private DailyClosingPreviewDto? preview;
    public DailyClosingPreviewDto? Preview
    {
        get => preview;
        private set { SetProperty(ref preview, value); Recalc(); }
    }
    private DailyClosingDto? last;
    public DailyClosingDto? Last { get => last; private set { SetProperty(ref last, value); Recalc(); } }

    public string Period => Last is { } l ? $"يشمل كل ما لم يُقفل منذ آخر إقفال · {Fmt.Date(l.SubmittedAtUtc)} {Fmt.Time(l.SubmittedAtUtc)}" : "يشمل كل ما لم يُقفل بعد";
    public string StatusText => Last?.Status == DailyClosingStatus.Submitted ? "بانتظار المالك" : "لم يُرسل بعد";
    public Tone StatusTone => Last?.Status == DailyClosingStatus.Submitted ? Tone.Warning : Tone.Muted;
    public bool WaitingForOwner => Last?.Status == DailyClosingStatus.Submitted;

    public string CashSales => Fmt.Sdg((Preview?.CashSales ?? 0) - (Preview?.CashRefunds ?? 0));
    public string BankakSales => Fmt.Sdg((Preview?.BankakSales ?? 0) - (Preview?.BankakRefunds ?? 0));
    public bool HasRefunds => (Preview?.CashRefunds ?? 0) + (Preview?.BankakRefunds ?? 0) > 0;
    public string Refunds => $"خُصمت منها مرتجعات: نقداً {Fmt.Money(Preview?.CashRefunds ?? 0)} · بنكك {Fmt.Money(Preview?.BankakRefunds ?? 0)}";
    public string Expenses => "- " + Fmt.Sdg(Preview?.DrawerExpenses ?? 0);
    public bool HasBankakExpenses => (Preview?.BankakExpenses ?? 0) > 0;
    public string BankakExpenses => "- " + Fmt.Sdg(Preview?.BankakExpenses ?? 0);
    public string Withdrawals => "- " + Fmt.Sdg(Preview?.DrawerWithdrawals ?? 0);
    public string TotalDue => Fmt.Sdg(Preview?.TotalDue ?? 0);
    public decimal Expected => Preview is null ? 0 : ExpectedInDrawer(Preview);
    public string ExpectedText => Fmt.Sdg(Expected);
    public string ExpectedFormula
    {
        get
        {
            if (Preview is null) return "";
            var parts = new List<string> { "مبيعات نقداً - المصروفات - السحوبات" };
            if (Preview.CashFloat > 0) parts.Add($"العهدة {Fmt.Money(Preview.CashFloat)}");
            if (Preview.HeldCash > 0) parts.Add($"أمانة {Fmt.Money(Preview.HeldCash)}");
            if (Preview.PendingOfflineCash > 0) parts.Add($"مبيعات قيد المراجعة {Fmt.Money(Preview.PendingOfflineCash)}");
            return string.Join(" + ", parts);
        }
    }
    public string FloatText => Fmt.Sdg(Preview?.CashFloat ?? 0);

    private string countedText = "";
    public string CountedText { get => countedText; set { if (SetProperty(ref countedText, value)) Recalc(); } }
    public decimal? Counted => Fmt.Parse(CountedText);
    public decimal? Difference => Counted is decimal c && Preview is not null ? c - Expected : null;
    public string DifferenceText => Difference is decimal d ? (d < 0 ? "- " : d > 0 ? "+ " : "") + Fmt.Sdg(Math.Abs(d)) : "—";
    public string DifferenceTitle => Difference switch { null => "اكتب النقد المعدود", < 0 => "عجز في الإقفال", > 0 => "زيادة في الإقفال", _ => "الدرج مطابق" };
    public string DifferenceNote => Difference switch
    {
        null => "عُدّ الدرج واكتب المبلغ كاملاً",
        < 0 => $"النقد المعدود أقل من المتوقع بـ {Fmt.Sdg(-Difference.Value)} ويُخصم من حصتك بعد اعتماد المالك",
        > 0 => $"النقد المعدود أكثر من المتوقع بـ {Fmt.Sdg(Difference.Value)} ويبقى في الدرج أمانة",
        _ => "النقد المعدود يساوي المتوقع"
    };
    public Tone DifferenceTone => Difference switch { null => Tone.Muted, < 0 => Tone.Error, > 0 => Tone.Warning, _ => Tone.Ok };
    public string RemitText => Fmt.Sdg(Preview?.TotalDue ?? 0);

    private string note = "";
    public string Note { get => note; set => SetProperty(ref note, value); }

    public string? Problem =>
        Preview is null ? "تعذر تحميل أرقام الإقفال"
        : WaitingForOwner ? "الإقفال السابق بانتظار المالك"
        : Preview.SalesCount + Preview.ReturnsCount + Preview.ExpensesCount + Preview.WithdrawalsCount == 0 ? "لا توجد عمليات جديدة منذ آخر إقفال"
        : Counted is not decimal c || c < 0 ? "اكتب النقد المعدود في الدرج"
        : null;
    public bool CanSubmit => Problem is null && !IsBusy;

    private void Recalc()
    {
        foreach (var n in new[] { nameof(Period), nameof(StatusText), nameof(StatusTone), nameof(WaitingForOwner), nameof(CashSales), nameof(BankakSales),
            nameof(HasRefunds), nameof(Refunds), nameof(Expenses), nameof(HasBankakExpenses), nameof(BankakExpenses), nameof(Withdrawals), nameof(TotalDue), nameof(ExpectedText), nameof(ExpectedFormula),
            nameof(FloatText), nameof(Counted), nameof(DifferenceText), nameof(DifferenceTitle), nameof(DifferenceNote), nameof(DifferenceTone),
            nameof(RemitText), nameof(Problem), nameof(CanSubmit) })
            OnPropertyChanged(n);
    }

    public override Task ActivateAsync() => RunAsync(async () =>
    {
        var ctx = Shell.Context;
        var list = await ctx.Api.GetAsync<PagedResult<DailyClosingDto>>($"api/branches/{ctx.Branch!.Id}/daily-closings?PageNumber=1&PageSize=1");
        Last = list.Items.FirstOrDefault();
        Preview = await ctx.Api.GetAsync<DailyClosingPreviewDto>($"api/branches/{ctx.Branch.Id}/daily-closings/preview");
    });

    public override Task PrimaryAsync() { OpenConfirm(); return Task.CompletedTask; }

    [RelayCommand]
    private void OpenConfirm()
    {
        if (!CanSubmit) { Error = Problem; return; }
        if (Shell.PendingSales > 0) { Error = "أرسل المبيعات المحفوظة على الجهاز أولاً (المزامنة) ثم أعد الإقفال"; return; }
        Shell.Dialog = new ConfirmDialogViewModel(Shell, "إرسال الإقفال",
            "يُرسل الإقفال للمالك للاعتماد، ولا يمكن تعديله بعد الإرسال إلا إذا أعاده المالك.",
            "يُورَّد للمالك", RemitText,
            [("النقد المعدود", Fmt.Sdg(Counted!.Value)), (DifferenceTitle, DifferenceText)],
            "نعم، أرسل الإقفال", SubmitAsync);
    }

    private async Task SubmitAsync()
    {
        var ctx = Shell.Context;
        var closing = await ctx.Api.PostAsync<DailyClosingDto>($"api/branches/{ctx.Branch!.Id}/daily-closings", new SubmitDailyClosingDto
        { ClientClosingId = Guid.NewGuid(), CountedCash = Counted!.Value, Note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim() });
        Shell.Sync.Record(new Operation(OperationKind.Closing, closing.Number, closing.CountedCash, ctx.UtcNow(), false));
        Shell.ShowToast($"أُرسل الإقفال {closing.Number} للمالك");
        CountedText = ""; Note = "";
        await ActivateAsync();
    }
}
