using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MarketApp.Application.DTOs.Monitoring;
using MarketApp.Cashier.Core.Session;

namespace MarketApp.Cashier.Core.ViewModels;

/// <summary>The register window: navigation, connection banner, notifications, dialogs, toast and lock.</summary>
public sealed partial class ShellViewModel : ObservableObject
{
    public ShellViewModel(CashierContext context, IReceiptPrinter printer, string? appVersion = null)
    {
        Context = context;
        Printer = printer;
        AppVersion = appVersion;
        Lock = new LockViewModel(this);
        Sale = new SaleViewModel(this);
        Return = new ReturnViewModel(this);
        Invoices = new InvoicesViewModel(this);
        Inventory = new InventoryViewModel(this);
        Receiving = new ReceivingViewModel(this);
        Expenses = new ExpensesViewModel(this);
        Withdrawals = new WithdrawalsViewModel(this);
        Close = new ClosingViewModel(this);
        Sync = new SyncViewModel(this);
        All = [Sale, Return, Invoices, Inventory, Receiving, Expenses, Withdrawals, Close, Sync];
        current = Sale;
        Sale.IsCurrent = true;
        context.Photos.PhotosChanged += () => Dispatcher.Post(() => PhotoVersion++);
    }

    private int photoVersion;
    /// <summary>Goes up when new product photos were saved, so photo bindings look again.</summary>
    public int PhotoVersion { get => photoVersion; private set => SetProperty(ref photoVersion, value); }

    /// <summary>The saved photo file of a product, or null (the views show a placeholder).</summary>
    public string? PhotoPath(Sales.SellableProduct? product) => Context.Photos.PathFor(product);

    public CashierContext Context { get; }
    public IReceiptPrinter Printer { get; }
    public string? AppVersion { get; }
    public LockViewModel Lock { get; }
    public SaleViewModel Sale { get; }
    public ReturnViewModel Return { get; }
    public InvoicesViewModel Invoices { get; }
    public InventoryViewModel Inventory { get; }
    public ReceivingViewModel Receiving { get; }
    public ExpensesViewModel Expenses { get; }
    public WithdrawalsViewModel Withdrawals { get; }
    public ClosingViewModel Close { get; }
    public SyncViewModel Sync { get; }
    public IReadOnlyList<ScreenViewModel> All { get; }

    /// <summary>Navigation items this user may open (sellers do not see manager tasks).</summary>
    public IEnumerable<ScreenViewModel> Navigation => All.Where(s => !s.ManagerOnly || Context.User?.IsManager == true);

    private ScreenViewModel current;
    public ScreenViewModel Current { get => current; private set => SetProperty(ref current, value); }

    private bool locked = true;
    /// <summary>True on the sign-in / lock screen.</summary>
    public bool IsLocked { get => locked; set { if (SetProperty(ref locked, value)) OnPropertyChanged(nameof(Navigation)); } }

    public string BranchName => Context.Branch?.Name ?? "";
    public string UserName => Context.User?.Name ?? "";
    public string UserInitial => Context.User?.Initial ?? "";
    public string UserRole => Context.User is { } u ? $"{u.RoleLabel} · {BranchName}" : "";

    // ---------- dialogs and toast ----------
    private object? dialog;
    /// <summary>The open dialog's view model (payment, receipt, confirmation), or null.</summary>
    public object? Dialog { get => dialog; set => SetProperty(ref dialog, value); }

    private string? toast;
    public string? Toast { get => toast; private set => SetProperty(ref toast, value); }
    private CancellationTokenSource? toastTimer;

    private bool toastIsWarning;
    public bool ToastIsWarning { get => toastIsWarning; private set => SetProperty(ref toastIsWarning, value); }

    public void ShowToast(string message, bool warning = false)
    {
        toastTimer?.Cancel();
        ToastIsWarning = warning;
        Toast = message;
        var timer = toastTimer = new CancellationTokenSource();
        _ = Task.Delay(3200, timer.Token).ContinueWith(t => { if (!t.IsCanceled) Dispatcher.Post(() => Toast = null); }, TaskScheduler.Default);
    }

    public IUiDispatcher Dispatcher { get; set; } = new InlineDispatcher();

    // ---------- navigation ----------
    public async Task GoAsync(Screen screen)
    {
        var target = All.First(s => s.Key == screen);
        if (target.ManagerOnly && Context.User?.IsManager != true) { ShowToast("هذه الشاشة لمدير الفرع فقط", warning: true); return; }
        Dialog = null; NotificationsOpen = false;
        Current.IsCurrent = false;
        Current = target;
        target.IsCurrent = true;
        await target.ActivateAsync();
    }

    [RelayCommand]
    private Task Navigate(ScreenViewModel screen) => GoAsync(screen.Key);

    /// <summary>Keyboard: F1–F12 and Escape, as in the design. Returns true when handled.</summary>
    public async Task<bool> HandleKeyAsync(string key)
    {
        if (IsLocked) return false;
        if (NotificationsOpen && key == "Escape") { NotificationsOpen = false; return true; }
        if (Dialog is IDialog d)
        {
            if (key == "Escape") { await d.CancelAsync(); return true; }
            if (key is "Enter" or "F12") { await d.ConfirmAsync(); return true; }
            return false;
        }
        var map = new Dictionary<string, Screen>
        {
            ["F1"] = Screen.Sale, ["F3"] = Screen.Receiving, ["F4"] = Screen.Inventory, ["F5"] = Screen.Invoices,
            ["F6"] = Screen.Expenses, ["F7"] = Screen.Withdrawals, ["F8"] = Screen.Return, ["F9"] = Screen.Sync, ["F10"] = Screen.Close
        };
        if (map.TryGetValue(key, out var screen)) { await GoAsync(screen); return true; }
        if (key == "F12") { await Current.PrimaryAsync(); return true; }
        return false;
    }

    // ---------- connection ----------
    private Connection connection = Connection.Online;
    public Connection Connection { get => connection; private set => SetProperty(ref connection, value); }
    private string bannerTitle = "متصل", bannerText = "", bannerTrail = "";
    public string BannerTitle { get => bannerTitle; private set => SetProperty(ref bannerTitle, value); }
    public string BannerText { get => bannerText; private set => SetProperty(ref bannerText, value); }
    public string BannerTrail { get => bannerTrail; private set => SetProperty(ref bannerTrail, value); }
    public bool CanSell => Connection != Connection.Blocked;
    public bool IsOnline => Connection == Connection.Online;
    public int PendingSales => Context.Branch is null ? 0 : Context.Outbox.Count(Context.Branch.Id);

    public void RefreshConnection()
    {
        Connection = Context.ConnectionState();
        var prices = Context.CatalogLoadedAtUtc is DateTime at ? Fmt.Time(at) : "—";
        int pending = PendingSales;
        var offlineFor = Context.Window.EstimatedServerUtc() is DateTime now && Context.Window.SellUntilUtc is DateTime until
            ? now - until.AddHours(-Context.Window.OfflineHours) : (TimeSpan?)null;
        var left = Context.Window.Remaining();
        string queued = pending > 0 ? $"{pending} عملية بانتظار المزامنة" : "";
        (BannerTitle, BannerText, BannerTrail) = Connection switch
        {
            Connection.Online => ("متصل", pending > 0 ? $"{queued} · آخر تحديث للأسعار {prices}" : $"كل العمليات متزامنة · آخر تحديث للأسعار {prices}", ""),
            Connection.Offline => (offlineFor is TimeSpan f && f.TotalMinutes >= 1 ? $"غير متصل منذ {Fmt.Hours(f)}" : "غير متصل",
                "البيع مستمر بآخر أسعار معتمدة", $"يتوقف البيع بعد {Fmt.Hours(left)}" + (pending > 0 ? $" · {queued}" : "")),
            Connection.EndingSoon => ($"تبقّت {Fmt.Hours(left)} على إيقاف البيع", "اتصل بالإنترنت لتحديث الأسعار", queued),
            _ => ("البيع متوقف", "اتصل بالإنترنت لتحديث الأسعار",
                (Context.Window.HasHeartbeat ? $"مرّت {Context.Window.OfflineHours} ساعة دون اتصال" : "لم يتصل هذا الجهاز بالخادم بعد") + (pending > 0 ? $" · {queued}" : ""))
        };
        OnPropertyChanged(nameof(CanSell));
        OnPropertyChanged(nameof(IsOnline));
        OnPropertyChanged(nameof(PendingSales));
        Sale.RefreshSummary();
    }

    /// <summary>Called every minute by the window: heartbeat, then send queued sales and notifications.</summary>
    public async Task TickAsync()
    {
        if (IsLocked || Context.User is null) return;
        bool wasOnline = Context.IsOnline;
        if (await Context.HeartbeatAsync(AppVersion))
        {
            if (PendingSales > 0) await Context.SyncOutboxAsync();
            if (!wasOnline) { try { await Context.RefreshCatalogAsync(); } catch (HttpRequestException) { } }
            await LoadNotificationsAsync();
        }
        RefreshConnection();
    }

    [RelayCommand]
    private Task Retry() => TickAsync();

    // ---------- notifications ----------
    public ObservableCollection<NotificationItem> Notifications { get; } = [];
    private int unread;
    public int UnreadCount { get => unread; private set => SetProperty(ref unread, value); }
    private bool notificationsOpen;
    public bool NotificationsOpen { get => notificationsOpen; set => SetProperty(ref notificationsOpen, value); }

    public async Task LoadNotificationsAsync()
    {
        try
        {
            var page = await Context.Api.GetAsync<MarketApp.Application.Common.PagedResult<NotificationDto>>("api/notifications?PageNumber=1&PageSize=30");
            var now = Context.UtcNow();
            Notifications.ReplaceWith(page.Items.Select(n => new NotificationItem(n, Fmt.DayTime(n.CreatedAtUtc, now))));
            UnreadCount = Notifications.Count(n => !n.IsRead);
        }
        catch (HttpRequestException) { }
    }

    [RelayCommand]
    private void ToggleNotifications() => NotificationsOpen = !NotificationsOpen;

    [RelayCommand]
    private async Task OpenNotification(NotificationItem item)
    {
        NotificationsOpen = false;
        if (!item.IsRead)
        {
            try { await Context.Api.PostAsync<object>($"api/notifications/{item.Id}/read", new { }); } catch (HttpRequestException) { }
            item.IsRead = true;
            UnreadCount = Notifications.Count(n => !n.IsRead);
        }
        if (item.Target is Screen s) await GoAsync(s);
    }

    [RelayCommand]
    private async Task MarkAllRead()
    {
        foreach (var item in Notifications.Where(n => !n.IsRead).ToList())
        {
            try { await Context.Api.PostAsync<object>($"api/notifications/{item.Id}/read", new { }); item.IsRead = true; }
            catch (HttpRequestException) { break; }
        }
        UnreadCount = Notifications.Count(n => !n.IsRead);
    }

    // ---------- session ----------
    /// <summary>After sign-in: open the sale screen and start syncing.</summary>
    public async Task OnSignedInAsync()
    {
        IsLocked = false;
        OnPropertyChanged(nameof(BranchName)); OnPropertyChanged(nameof(UserName));
        OnPropertyChanged(nameof(UserInitial)); OnPropertyChanged(nameof(UserRole)); OnPropertyChanged(nameof(Navigation));
        await GoAsync(Screen.Sale);
        await TickAsync();
    }

    [RelayCommand]
    private void LockRegister()
    {
        Dialog = null; NotificationsOpen = false;
        Lock.Prepare();
        IsLocked = true;
    }
}

public sealed class NotificationItem(NotificationDto dto, string time) : ObservableObject
{
    public Guid Id { get; } = dto.Id;
    public string Title { get; } = dto.Title;
    public string Time { get; } = time;
    public Tone Tone { get; } = dto.Severity switch { "Critical" or "Error" => Tone.Error, "Warning" => Tone.Warning, "Info" => Tone.Info, _ => Tone.Neutral };
    public string Glyph { get; } = Glyphs.ForLink(dto.Link);
    public Screen? Target { get; } = Glyphs.ScreenForLink(dto.Link);
    private bool read = dto.ReadAtUtc is not null;
    public bool IsRead { get => read; set => SetProperty(ref read, value); }
}

/// <summary>Material Symbols codepoints used by the cashier (font bundled with the app).</summary>
public static class Glyphs
{
    public const string Sale = "", Return = "", Invoices = "", Inventory = "", Receiving = "",
        Expenses = "", Withdrawals = "", Close = "", Sync = "", Lock = "", Bell = "",
        Search = "", Print = "", Cash = "", Bank = "", Split = "", Check = "",
        CheckCircle = "", Close_ = "", Add = "", Remove = "", Info = "", Warning = "",
        Error = "", Block = "", CloudDone = "", CloudOff = "", Schedule = "", Refresh = "",
        Cart = "", TaskAlt = "", Sell = "", ArrowDown = "", DoneAll = "", Backspace = "",
        DarkMode = "", LightMode = "";

    public static string ForLink(string? link) => ScreenForLink(link) switch
    {
        Screen.Receiving => Receiving, Screen.Withdrawals => TaskAlt, Screen.Inventory => Inventory, Screen.Close => Close,
        Screen.Expenses => Expenses, Screen.Invoices => Invoices, _ => Bell
    };

    public static Screen? ScreenForLink(string? link)
    {
        string l = (link ?? "").ToLowerInvariant();
        return l.Contains("transfer") ? Screen.Receiving : l.Contains("withdrawal") ? Screen.Withdrawals
            : l.Contains("closing") ? Screen.Close : l.Contains("expense") ? Screen.Expenses
            : l.Contains("price") || l.Contains("stock") || l.Contains("product") ? Screen.Inventory
            : l.Contains("sale") ? Screen.Invoices : null;
    }
}

/// <summary>A modal dialog: Enter/F12 confirms, Escape cancels.</summary>
public interface IDialog
{
    Task ConfirmAsync();
    Task CancelAsync();
}
