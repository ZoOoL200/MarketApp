using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MarketApp.Cashier.Core.Sales;

namespace MarketApp.Cashier.Core.ViewModels;

public enum Screen { Sale, Return, Invoices, Inventory, Receiving, Expenses, Withdrawals, Close, Sync }

public sealed record KeyHint(string Key, string Label);

/// <summary>Visual tone of a badge or notice; the view maps it to the design colours.</summary>
public enum Tone { Neutral, Ok, Info, Warning, Error, Muted }

/// <summary>Printing is done by the desktop shell; the view models only ask for it.</summary>
public interface IReceiptPrinter
{
    string PrinterName { get; }
    bool IsReady { get; }
    /// <summary>Prints on the receipt printer; returns false with a reason instead of throwing.</summary>
    bool TryPrint(CashReceipt receipt, out string? error);
}

/// <summary>Runs UI-bound continuations; the shell passes the WPF dispatcher, tests run inline.</summary>
public interface IUiDispatcher { void Post(Action action); }

public sealed class InlineDispatcher : IUiDispatcher { public void Post(Action action) => action(); }

public abstract class ScreenViewModel(ShellViewModel shell) : ObservableObject
{
    protected ShellViewModel Shell { get; } = shell;
    /// <summary>For bindings that need the window (connection state, retry).</summary>
    public ShellViewModel Window => Shell;
    public abstract Screen Key { get; }
    public abstract string Title { get; }
    public abstract string Glyph { get; }
    public abstract string FunctionKey { get; }
    public virtual bool ManagerOnly => false;
    public abstract IReadOnlyList<KeyHint> Hints { get; }

    private bool current;
    /// <summary>True for the open screen (highlights its navigation item).</summary>
    public bool IsCurrent { get => current; set => SetProperty(ref current, value); }

    private bool busy;
    public bool IsBusy { get => busy; protected set => SetProperty(ref busy, value); }

    private string? error;
    /// <summary>A problem with the last action, shown on the screen in red.</summary>
    public string? Error { get => error; protected set => SetProperty(ref error, value); }

    /// <summary>Called each time the screen is opened.</summary>
    public virtual Task ActivateAsync() => Task.CompletedTask;

    /// <summary>F12: the screen's main action.</summary>
    public virtual Task PrimaryAsync() => Task.CompletedTask;

    /// <summary>Runs an action with the busy flag and turns failures into an Arabic message.</summary>
    protected async Task RunAsync(Func<Task> action)
    {
        if (IsBusy) return;
        IsBusy = true; Error = null;
        try { await action(); }
        catch (HttpRequestException e) when (e.StatusCode is null or >= System.Net.HttpStatusCode.InternalServerError)
        {
            Shell.Context.MarkOffline(); Shell.RefreshConnection();
            Error = "تعذر الاتصال بالخادم. هذه العملية تحتاج اتصالاً بالإنترنت.";
        }
        catch (HttpRequestException e) { Error = e.Message; }
        catch (InvalidOperationException e) { Error = e.Message; }
        catch (TaskCanceledException) { Error = "انتهت مهلة الاتصال بالخادم. حاول مرة أخرى."; }
        finally { IsBusy = false; }
    }
}

/// <summary>A selectable chip in a segmented filter ("الكل · نقداً · بنكك").</summary>
public sealed class FilterOption<T>(T value, string label) : ObservableObject
{
    public T Value { get; } = value;
    private string label = label;
    public string Label { get => label; set => SetProperty(ref label, value); }
    private bool selected;
    public bool IsSelected { get => selected; set => SetProperty(ref selected, value); }
}

public static class CollectionExtensions
{
    public static void ReplaceWith<T>(this ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items) target.Add(item);
    }
}
