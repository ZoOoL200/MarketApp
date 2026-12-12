using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.Input;

namespace MarketApp.Cashier.Core.ViewModels;

public enum OperationKind { Sale, Return, Expense, Withdrawal, Closing, Receipt }

/// <summary>One thing this register did today; kept in a small daily journal on the PC.</summary>
public sealed record Operation(OperationKind Kind, string Reference, decimal? Amount, DateTime AtUtc, bool Queued);

/// <summary>Connection, last sync and price refresh, today's operations, and "sync now" (F12).</summary>
public sealed partial class SyncViewModel : ScreenViewModel
{
    public SyncViewModel(ShellViewModel shell) : base(shell) => shell.Context.SaleSynced += Renumber;

    public override Screen Key => Screen.Sync;
    public override string Title => "المزامنة";
    public override string Glyph => Glyphs.Sync;
    public override string FunctionKey => "F9";
    public override IReadOnlyList<KeyHint> Hints { get; } = [new("F12", "مزامنة")];

    public ObservableCollection<OperationRow> Rows { get; } = [];
    public string CountText => $"{Rows.Count} عملية";
    public string LastSync => Shell.Context.LastSyncUtc is DateTime s ? Fmt.Time(s) : "—";
    public string LastPrices => Shell.Context.CatalogLoadedAtUtc is DateTime p ? Fmt.DayTime(p, Shell.Context.UtcNow()) : "—";
    public string SellingText => Shell.Connection switch
    {
        Session.Connection.Online => "متاح",
        Session.Connection.Blocked => "متوقف",
        _ => $"متاح لمدة {Fmt.Hours(Shell.Context.Window.Remaining())}"
    };
    public string StateTitle => Shell.BannerTitle;
    public string StateText => Shell.PendingSales > 0 ? $"{Shell.PendingSales} عملية محفوظة على الجهاز بانتظار الإرسال" :
        Shell.Connection == Session.Connection.Online ? "كل العمليات أُرسلت والأسعار محدّثة." : Shell.BannerText;

    private string JournalFile => Path.Combine(Shell.Context.DataFolder, "Journal", $"{Fmt.ToSudan(Shell.Context.UtcNow()):yyyyMMdd}.json");

    public void Record(Operation operation)
    {
        try
        {
            var items = Load();
            items.Add(operation);
            Directory.CreateDirectory(Path.GetDirectoryName(JournalFile)!);
            File.WriteAllBytes(JournalFile, JsonSerializer.SerializeToUtf8Bytes(items));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // An offline sale keeps its local L- reference until it syncs; then show the branch number.
    private void Renumber(string local, string number)
    {
        try
        {
            var items = Load();
            if (!items.Any(o => o.Reference == local)) return;
            File.WriteAllBytes(JournalFile, JsonSerializer.SerializeToUtf8Bytes(
                items.Select(o => o.Reference == local ? o with { Reference = number, Queued = false } : o).ToList()));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private List<Operation> Load()
    {
        try { return JsonSerializer.Deserialize<List<Operation>>(File.ReadAllBytes(JournalFile)) ?? []; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return []; }
    }

    public override Task ActivateAsync()
    {
        var ctx = Shell.Context;
        var waiting = ctx.Branch is null ? [] : ctx.Outbox.Read(ctx.Branch.Id).Select(q => q.Receipt.Number).ToHashSet();
        Rows.ReplaceWith(Load().OrderBy(o => o.AtUtc).Select(o => new OperationRow(o, o.Queued && waiting.Contains(o.Reference))));
        foreach (var n in new[] { nameof(CountText), nameof(LastSync), nameof(LastPrices), nameof(SellingText), nameof(StateTitle), nameof(StateText) })
            OnPropertyChanged(n);
        return Task.CompletedTask;
    }

    public override Task PrimaryAsync() => SyncNowAsync();

    [RelayCommand]
    private Task SyncNowAsync() => RunAsync(async () =>
    {
        var ctx = Shell.Context;
        if (!await ctx.HeartbeatAsync(Shell.AppVersion)) throw new InvalidOperationException("تعذر الاتصال بالخادم. تحقق من الإنترنت ثم أعد المحاولة.");
        var (sent, held, error) = await ctx.SyncOutboxAsync();
        await ctx.RefreshCatalogAsync();
        Shell.RefreshConnection();
        if (error is not null) throw new InvalidOperationException(error);
        Shell.ShowToast(held > 0 ? $"أُرسلت {sent + held} فاتورة، منها {held} بانتظار مراجعة المالك" : sent > 0 ? $"أُرسلت {sent} فاتورة وحُدّثت الأسعار" : "حُدّثت الأسعار");
        await ActivateAsync();
    });
}

public sealed record OperationRow(Operation Op, bool Waiting)
{
    public string Title => Op.Kind switch
    {
        OperationKind.Sale => "فاتورة بيع", OperationKind.Return => "مرتجع", OperationKind.Expense => NumberedExpense ? "مصروف" : Op.Reference,
        OperationKind.Withdrawal => "طلب سحب", OperationKind.Closing => "إقفال يومي", _ => "استلام شحنة"
    };
    // Expenses recorded before readable numbers kept their description as the reference.
    private bool NumberedExpense => Op.Reference.StartsWith("EX-", StringComparison.Ordinal);
    public string Reference => Op.Kind == OperationKind.Expense && !NumberedExpense ? "" : Op.Reference;
    public string Time => Fmt.Time(Op.AtUtc);
    public string AmountText => Op.Amount is decimal a ? Fmt.Sdg(a) : "—";
    public string Glyph => Op.Kind switch
    {
        OperationKind.Sale => Glyphs.Invoices, OperationKind.Return => Glyphs.Return, OperationKind.Expense => Glyphs.Expenses,
        OperationKind.Withdrawal => Glyphs.Withdrawals, OperationKind.Closing => Glyphs.Close, _ => Glyphs.Receiving
    };
    public string StatusGlyph => Waiting ? Glyphs.Schedule : Glyphs.CheckCircle;
    public Tone StatusTone => Waiting ? Tone.Warning : Tone.Ok;
}
