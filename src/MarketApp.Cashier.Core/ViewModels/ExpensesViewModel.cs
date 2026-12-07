using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Sales;

namespace MarketApp.Cashier.Core.ViewModels;

/// <summary>
/// Branch expenses paid from the drawer (manager, no approval; BR-EXP-01). The approved model has one expense
/// type ("مصروفات عامة") plus a note, so the design's categories are kept as quick labels at the start of the note.
/// </summary>
public sealed partial class ExpensesViewModel(ShellViewModel shell) : ScreenViewModel(shell)
{
    public static readonly string[] Labels = ["نقل وترحيل", "وجبات", "كهرباء ومياه", "صيانة", "نظافة", "أخرى"];

    public override Screen Key => Screen.Expenses;
    public override string Title => "المصروفات";
    public override string Glyph => Glyphs.Expenses;
    public override string FunctionKey => "F6";
    public override bool ManagerOnly => true;
    public override IReadOnlyList<KeyHint> Hints { get; } = [new("F2", "المبلغ"), new("F12", "تسجيل المصروف")];

    public IReadOnlyList<FilterOption<string>> Categories { get; } = Labels.Select(l => new FilterOption<string>(l, l)).ToList();
    public ObservableCollection<ExpenseRow> Rows { get; } = [];
    public string TotalText => Fmt.Sdg(Rows.Sum(r => r.Amount));

    private decimal? expectedCash;
    public string ExpectedCashText => expectedCash is decimal c ? $"النقد المتوقع في الدرج {Fmt.Sdg(c)}" : "";

    private string amountText = "";
    public string AmountText { get => amountText; set { if (SetProperty(ref amountText, value)) Recalc(); } }
    private string note = "";
    public string Note { get => note; set { if (SetProperty(ref note, value)) Recalc(); } }
    public string? Category => Categories.FirstOrDefault(c => c.IsSelected)?.Value;

    [RelayCommand]
    private void Choose(FilterOption<string> option) { foreach (var c in Categories) c.IsSelected = c == option && !c.IsSelected; Recalc(); }

    public string? Problem =>
        Fmt.Parse(AmountText) is not decimal a || a <= 0 ? "اكتب مبلغ المصروف"
        : expectedCash is decimal c && a > c ? "المبلغ أكبر من النقد المتوقع في الدرج"
        : Category is null ? "اختر البند"
        : Category == "أخرى" && Note.Trim().Length < 3 ? "اكتب وصف المصروف"
        : null;
    public bool CanSave => Problem is null && !IsBusy;
    private void Recalc() { OnPropertyChanged(nameof(Problem)); OnPropertyChanged(nameof(CanSave)); OnPropertyChanged(nameof(Category)); }

    public override Task ActivateAsync() => RunAsync(async () =>
    {
        var ctx = Shell.Context;
        var page = await ctx.Api.GetAsync<PagedResult<ExpenseDto>>($"api/branches/{ctx.Branch!.Id}/expenses?PageNumber=1&PageSize=100");
        Rows.ReplaceWith(page.Items.Where(e => e.DailyClosingId is null && e.VoidedAtUtc is null && e.PaidFromDrawer)
            .OrderBy(e => e.OccurredAtUtc).Select(e => new ExpenseRow(e, ctx.UtcNow())));
        var preview = await ctx.Api.GetAsync<DailyClosingPreviewDto>($"api/branches/{ctx.Branch.Id}/daily-closings/preview");
        expectedCash = ClosingViewModel.ExpectedInDrawer(preview);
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
        string description = string.IsNullOrWhiteSpace(Note) ? Category! : $"{Category} · {Note.Trim()}";
        var saved = await ctx.Api.PostAsync<ExpenseDto>($"api/branches/{ctx.Branch!.Id}/expenses", new CreateExpenseDto
        {
            ClientExpenseId = Guid.NewGuid(), Category = "Other", Amount = amount, OccurredAtUtc = ctx.UtcNow(),
            Description = description.Length < 3 ? description + " — " : description, PaidFromDrawer = true
        });
        Shell.Sync.Record(new Operation(OperationKind.Expense, $"مصروف · {Category}", amount, ctx.UtcNow(), false));
        Shell.ShowToast($"سُجّل المصروف {Fmt.Sdg(amount)}");
        AmountText = ""; Note = ""; foreach (var c in Categories) c.IsSelected = false;
        IsBusy = false;
        await ActivateAsync();
    }
}

public sealed record ExpenseRow(ExpenseDto Expense, DateTime Now)
{
    public decimal Amount => Expense.Amount;
    public string AmountText => Fmt.Money(Amount);
    public string Time => Fmt.DayTime(Expense.OccurredAtUtc, Now).Replace("اليوم ", "");
    public string Category => Expense.Description.Split(" · ")[0];
    public string Note => Expense.Description.Contains(" · ") ? Expense.Description[(Expense.Description.IndexOf(" · ") + 3)..] : "";
}
