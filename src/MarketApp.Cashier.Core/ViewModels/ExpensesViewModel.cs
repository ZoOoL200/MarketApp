using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Sales;

namespace MarketApp.Cashier.Core.ViewModels;

/// <summary>
/// Branch expenses paid from the drawer (manager, no approval; BR-EXP-01). One expense type ("مصروفات عامة")
/// with a required description; no category list (Ahmed, 2026-12-08).
/// </summary>
public sealed partial class ExpensesViewModel(ShellViewModel shell) : ScreenViewModel(shell)
{
    public override Screen Key => Screen.Expenses;
    public override string Title => "المصروفات";
    public override string Glyph => Glyphs.Expenses;
    public override string FunctionKey => "F6";
    public override bool ManagerOnly => true;
    public override IReadOnlyList<KeyHint> Hints { get; } = [new("F2", "المبلغ"), new("F12", "تسجيل المصروف")];

    public ObservableCollection<ExpenseRow> Rows { get; } = [];
    public string TotalText => Fmt.Sdg(Rows.Sum(r => r.Amount));

    private decimal? expectedCash, expectedBankak;
    public string ExpectedCashText => IsBankak
        ? expectedBankak is decimal b ? $"بنكك المتوقع للتوريد {Fmt.Sdg(b)}" : ""
        : expectedCash is decimal c ? $"النقد المتوقع في الدرج {Fmt.Sdg(c)}" : "";

    // Ahmed 2026-12-11: an expense is paid in cash from the drawer or by Bankak; cash is preset.
    private bool isBankak;
    public bool IsBankak { get => isBankak; set { if (SetProperty(ref isBankak, value)) { OnPropertyChanged(nameof(IsCash)); OnPropertyChanged(nameof(ExpectedCashText)); Recalc(); } } }
    public bool IsCash { get => !isBankak; set { if (value) IsBankak = false; } }

    private string amountText = "";
    public string AmountText { get => amountText; set { if (SetProperty(ref amountText, value)) Recalc(); } }
    private string note = "";
    public string Note { get => note; set { if (SetProperty(ref note, value)) Recalc(); } }

    public string? Problem =>
        Fmt.Parse(AmountText) is not decimal a || a <= 0 ? "اكتب مبلغ المصروف"
        : !IsBankak && expectedCash is decimal c && a > c ? "المبلغ أكبر من النقد المتوقع في الدرج"
        : IsBankak && expectedBankak is decimal b && a > b ? "المبلغ أكبر من بنكك المتوقع للتوريد"
        : Note.Trim().Length < 3 ? "اكتب وصف المصروف (3 أحرف على الأقل)"
        : null;
    public bool CanSave => Problem is null && !IsBusy;
    // A stale error from the last save attempt goes away as soon as the manager changes the entry.
    private void Recalc() { if (!IsBusy) Error = null; OnPropertyChanged(nameof(Problem)); OnPropertyChanged(nameof(CanSave)); }

    public override Task ActivateAsync() => RunAsync(async () =>
    {
        var ctx = Shell.Context;
        var page = await ctx.Api.GetAsync<PagedResult<ExpenseDto>>($"api/branches/{ctx.Branch!.Id}/expenses?PageNumber=1&PageSize=100");
        Rows.ReplaceWith(page.Items.Where(e => e.DailyClosingId is null && e.VoidedAtUtc is null && e.PaidFromDrawer)
            .OrderBy(e => e.OccurredAtUtc).Select(e => new ExpenseRow(e, ctx.UtcNow())));
        var preview = await ctx.Api.GetAsync<DailyClosingPreviewDto>($"api/branches/{ctx.Branch.Id}/daily-closings/preview");
        expectedCash = ClosingViewModel.ExpectedInDrawer(preview);
        expectedBankak = preview.ExpectedBankak;
        OnPropertyChanged(nameof(TotalText)); OnPropertyChanged(nameof(ExpectedCashText)); Recalc();
    });

    public override Task PrimaryAsync() => SaveAsync();

    [RelayCommand]
    private Task SaveAsync()
    {
        if (!CanSave) { Error = Problem; return Task.CompletedTask; }
        return RunAsync(SubmitAsync);
    }

    private async Task SubmitAsync()
    {
        var ctx = Shell.Context;
        decimal amount = Fmt.Parse(AmountText)!.Value;
        string description = Note.Trim();
        var saved = await ctx.Api.PostAsync<ExpenseDto>($"api/branches/{ctx.Branch!.Id}/expenses", new CreateExpenseDto
        {
            ClientExpenseId = Guid.NewGuid(), Category = "Other", Amount = amount, OccurredAtUtc = ctx.UtcNow(),
            Description = description, PaidFromDrawer = true,
            PaymentMethod = IsBankak ? MarketApp.Domain.Enums.PaymentMethod.Bankak : MarketApp.Domain.Enums.PaymentMethod.Cash
        });
        var label = string.IsNullOrEmpty(saved.Number) ? $"مصروف · {(description.Length > 30 ? description[..30] + "…" : description)}" : saved.Number;
        Shell.Sync.Record(new Operation(OperationKind.Expense, label, amount, ctx.UtcNow(), false));
        Shell.ShowToast(string.IsNullOrEmpty(saved.Number) ? $"سُجّل المصروف {Fmt.Sdg(amount)}" : $"سُجّل المصروف {saved.Number} · {Fmt.Sdg(amount)}");
        AmountText = ""; Note = ""; IsBankak = false;
        IsBusy = false;
        await ActivateAsync();
    }
}

public sealed record ExpenseRow(ExpenseDto Expense, DateTime Now)
{
    public string Number => Expense.Number;
    public decimal Amount => Expense.Amount;
    public string AmountText => Fmt.Money(Amount);
    public string Time => Fmt.DayTime(Expense.OccurredAtUtc, Now).Replace("اليوم ", "");
    public string Note => Expense.PaymentMethod == MarketApp.Domain.Enums.PaymentMethod.Bankak ? "بنكك · " + Expense.Description : Expense.Description;
}
