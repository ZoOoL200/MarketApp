using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Domain.Enums;

namespace MarketApp.Cashier.Core.ViewModels;

/// <summary>
/// The branch manager's own withdrawals (from his third of branch net, BR-FIN). Each needs the owner's approval.
/// When paid from the drawer, the approved amount is taken from the drawer and the next daily closing subtracts it.
/// </summary>
public sealed partial class WithdrawalsViewModel(ShellViewModel shell) : ScreenViewModel(shell)
{
    public static readonly string[] Reasons = ["مصروف شخصي", "أخرى"];

    public override Screen Key => Screen.Withdrawals;
    public override string Title => "السحوبات";
    public override string Glyph => Glyphs.Withdrawals;
    public override string FunctionKey => "F7";
    public override bool ManagerOnly => true;
    public override IReadOnlyList<KeyHint> Hints { get; } = [new("F12", "إرسال الطلب")];

    public ObservableCollection<WithdrawalRow> Rows { get; } = [];
    public string DrawerTotalText => Fmt.Sdg(Rows.Where(r => r.Dto.Status == WithdrawalStatus.Approved && r.Dto.PaidFromDrawer && r.Dto.DailyClosingId is null).Sum(r => r.Dto.Amount));

    private WithdrawalRow? selected;
    public WithdrawalRow? Selected { get => selected; set { if (SetProperty(ref selected, value)) { if (value is not null) IsNew = false; OnPropertyChanged(nameof(CanCancel)); } } }
    public bool CanCancel => Selected?.Dto.Status == WithdrawalStatus.Pending;

    private bool isNew;
    public bool IsNew { get => isNew; set { if (SetProperty(ref isNew, value)) Recalc(); } }

    public IReadOnlyList<FilterOption<string>> ReasonOptions { get; } = Reasons.Select(r => new FilterOption<string>(r, r)).ToList();
    private string amountText = "";
    public string AmountText { get => amountText; set { if (SetProperty(ref amountText, value)) Recalc(); } }
    private string note = "";
    public string Note { get => note; set { if (SetProperty(ref note, value)) Recalc(); } }
    private bool fromDrawer = true;
    public bool FromDrawer { get => fromDrawer; set => SetProperty(ref fromDrawer, value); }
    public string? Reason => ReasonOptions.FirstOrDefault(r => r.IsSelected)?.Value;

    [RelayCommand]
    private void ChooseReason(FilterOption<string> option) { foreach (var r in ReasonOptions) r.IsSelected = r == option; Recalc(); }

    public string? Problem =>
        Fmt.Parse(AmountText) is not decimal a || a <= 0 ? "اكتب المبلغ"
        : Reason is null ? "اختر السبب"
        : Reason == "أخرى" && Note.Trim().Length < 3 ? "اكتب سبب السحب"
        : null;
    public bool CanSend => Problem is null && !IsBusy;
    private void Recalc() { OnPropertyChanged(nameof(Problem)); OnPropertyChanged(nameof(CanSend)); }

    [RelayCommand]
    private void StartNew() { Selected = null; IsNew = true; AmountText = ""; Note = ""; foreach (var r in ReasonOptions) r.IsSelected = false; }

    public override Task ActivateAsync() => RunAsync(async () =>
    {
        var ctx = Shell.Context;
        var page = await ctx.Api.GetAsync<PagedResult<WithdrawalDto>>($"api/branches/{ctx.Branch!.Id}/withdrawals?PageNumber=1&PageSize=50");
        var now = ctx.UtcNow();
        Rows.ReplaceWith(page.Items.Where(w => w.ManagerUserId == ctx.User!.Id).OrderByDescending(w => w.RequestedAtUtc).Select(w => new WithdrawalRow(w, now)));
        OnPropertyChanged(nameof(DrawerTotalText));
        if (!IsNew) Selected = Rows.FirstOrDefault(r => r.Dto.Id == Selected?.Dto.Id) ?? Rows.FirstOrDefault();
        if (Rows.Count == 0) IsNew = true;
    });

    public override Task PrimaryAsync() => IsNew ? SendAsync() : Task.CompletedTask;

    [RelayCommand]
    private Task SendAsync()
    {
        if (!CanSend) { Error = Problem; return Task.CompletedTask; }
        return RunAsync(async () =>
        {
            var ctx = Shell.Context;
            decimal amount = Fmt.Parse(AmountText)!.Value;
            string text = string.IsNullOrWhiteSpace(Note) ? Reason! : $"{Reason} · {Note.Trim()}";
            var sent = await ctx.Api.PostAsync<WithdrawalDto>($"api/branches/{ctx.Branch!.Id}/withdrawals", new CreateWithdrawalDto
            { ClientRequestId = Guid.NewGuid(), Amount = amount, PaidFromDrawer = FromDrawer, Note = text.Length < 3 ? text + " — " : text });
            Shell.Sync.Record(new Operation(OperationKind.Withdrawal, sent.Number, amount, ctx.UtcNow(), false));
            Shell.ShowToast($"أُرسل الطلب {sent.Number} للمالك");
            IsNew = false; IsBusy = false;
            await ActivateAsync();
            Selected = Rows.FirstOrDefault(r => r.Dto.Id == sent.Id);
        });
    }

    [RelayCommand]
    private void Cancel()
    {
        if (Selected is not { } row || !CanCancel) return;
        Shell.Dialog = new ConfirmDialogViewModel(Shell, "إلغاء طلب السحب", $"سيُلغى الطلب {row.Dto.Number} ولن يصل إلى المالك.", "المبلغ", Fmt.Sdg(row.Dto.Amount),
            [], "نعم، ألغِ الطلب", async () =>
            {
                var ctx = Shell.Context;
                await ctx.Api.PostAsync<WithdrawalDto>($"api/branches/{ctx.Branch!.Id}/withdrawals/{row.Dto.Id}/cancel", new { });
                await ActivateAsync();
            }, danger: true);
    }
}

public sealed record WithdrawalRow(WithdrawalDto Dto, DateTime Now)
{
    public string Number => Dto.Number;
    public string Reason => Dto.Note;
    public string AmountText => Fmt.Money(Dto.Amount);
    public string Asked => Fmt.DayTime(Dto.RequestedAtUtc, Now);
    public string? Decided => Dto.DecidedAtUtc is DateTime d ? Fmt.DayTime(d, Now) : null;
    public string Status => Dto.Status switch
    {
        WithdrawalStatus.Pending => "بانتظار المالك",
        WithdrawalStatus.Approved when Dto.DailyClosingId is not null => "صُرف · في الإقفال",
        WithdrawalStatus.Approved => Dto.PaidFromDrawer ? "معتمد · اصرفه من الدرج" : "معتمد",
        WithdrawalStatus.Rejected => "مرفوض",
        _ => "ملغى"
    };
    public Tone StatusTone => Dto.Status switch
    {
        WithdrawalStatus.Pending => Tone.Warning,
        WithdrawalStatus.Approved when Dto.DailyClosingId is null => Tone.Info,
        WithdrawalStatus.Rejected => Tone.Error,
        _ => Tone.Muted
    };
    public string Guidance => Dto.Status switch
    {
        WithdrawalStatus.Pending => "الطلب عند المالك. يصلك إشعار عند القرار.",
        WithdrawalStatus.Approved when Dto.DailyClosingId is null && Dto.PaidFromDrawer => "اعتمده المالك. خذ المبلغ نقداً من الدرج، ويُخصم في الإقفال اليومي.",
        WithdrawalStatus.Approved => "اعتمده المالك" + (Dto.IsAdvance ? " فوق رصيدك، ويُخصم من حصتك لاحقاً." : "."),
        WithdrawalStatus.Rejected => "رفض المالك الطلب" + (string.IsNullOrWhiteSpace(Dto.DecisionNote) ? "." : $": {Dto.DecisionNote}"),
        _ => "أُلغي الطلب."
    };
}
