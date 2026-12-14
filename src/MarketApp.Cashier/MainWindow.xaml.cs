using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using MarketApp.Cashier.Core.ViewModels;

namespace MarketApp.Cashier;

/// <summary>Views that have a main input (F2 focuses it, and it gets focus when the screen opens).</summary>
public interface IHasMainInput { void FocusMain(); }

public partial class MainWindow : Window
{
    private readonly ShellViewModel shell;
    private readonly DispatcherTimer heartbeat = new() { Interval = TimeSpan.FromSeconds(60) };
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(15) };

    public MainWindow(ShellViewModel shell)
    {
        this.shell = shell;
        shell.Dispatcher = new WpfDispatcher(Dispatcher);
        InitializeComponent();
        SourceInitialized += (_, _) => WorkArea.KeepOffTaskbar(this);
        DataContext = shell;
        ShowTheme();
        shell.Lock.Prepare();
        shell.PropertyChanged += ShellChanged;
        heartbeat.Tick += async (_, _) => await shell.TickAsync();
        clock.Tick += (_, _) => { if (!shell.IsLocked) shell.RefreshConnection(); ShowPrinter(); };
        heartbeat.Start(); clock.Start();
        ShowPrinter();
        Loaded += (_, _) => FocusLater();
        SizeChanged += (_, _) => FitToScreen();
    }

    // ---- Small screens ----
    // The screens are laid out for at least DesignWidth × DesignHeight (device-independent units). On a smaller work area
    // (e.g. 1366×768 at 125% Windows scaling ≈ 1093×582) the whole window content is scaled down evenly instead of being cut off.
    // Larger screens are not scaled up: they get more room (Windows scaling already enlarges text on 4K screens).
    private const double DesignWidth = 1180, DesignHeight = 700, SmallestScale = 0.7;

    /// <summary>The current content scale (1 on normal and large screens). Popups use it to match the window.</summary>
    public static double UiScale { get; private set; } = 1;

    private void FitToScreen()
    {
        double scale = Math.Clamp(Math.Min(ActualWidth / DesignWidth, ActualHeight / DesignHeight), SmallestScale, 1);
        if (Math.Abs(scale - UiScale) < 0.005 && Root.LayoutTransform is not null) return;
        UiScale = scale;
        Root.LayoutTransform = scale < 0.995 ? new ScaleTransform(scale, scale) : Transform.Identity;
        if (System.Windows.Shell.WindowChrome.GetWindowChrome(this) is { } chrome) chrome.CaptionHeight = 44 * scale;
    }

    private sealed class WpfDispatcher(Dispatcher dispatcher) : IUiDispatcher
    {
        public void Post(Action action) => dispatcher.BeginInvoke(action);
    }

    private void ShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ShellViewModel.Current) or nameof(ShellViewModel.IsLocked) ||
            (e.PropertyName == nameof(ShellViewModel.Dialog) && shell.Dialog is null))
            FocusLater();
    }

    /// <summary>After layout, focus the open screen's main input (or the dialog / sign-in box).</summary>
    private void FocusLater() => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        DependencyObject? scope = shell.IsLocked ? Root : shell.Dialog is not null ? DialogHost : Screen;
        if (FindDescendant<IHasMainInput>(scope) is { } view) view.FocusMain();
    });

    private static T? FindDescendant<T>(DependencyObject? parent) where T : class
    {
        if (parent is null) return null;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match && (child is not UIElement ui || ui.IsVisible)) return match;
            if (FindDescendant<T>(child) is { } found) return found;
        }
        return null;
    }

    private static string KeyName(KeyEventArgs e) => (e.Key == Key.System ? e.SystemKey : e.Key) switch
    {
        Key.Escape => "Escape",
        Key.Enter => "Enter",
        Key k when k >= Key.F1 && k <= Key.F12 => k.ToString(),
        _ => ""
    };

    private async void WindowKeyDown(object sender, KeyEventArgs e)
    {
        string key = KeyName(e);
        if (key.Length == 0) return;
        if (key == "F2" && !shell.IsLocked && shell.Dialog is null) { e.Handled = true; FocusLater(); return; }
        // Enter belongs to text boxes and buttons unless a dialog is open.
        if (key == "Enter" && shell.Dialog is null) return;
        if (key is "Enter" or "F12" or "Escape" or "F1" or "F3" or "F4" or "F5" or "F6" or "F7" or "F8" or "F9" or "F10")
        {
            // Make sure a text box being edited pushes its value to the view model first.
            if (Keyboard.FocusedElement is System.Windows.Controls.TextBox box)
                box.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
            // Decide before the first await: a handler that sets Handled later is too late, and an unhandled F10
            // puts Windows into menu mode, which swallows the next key (seen: F1 did nothing after F10).
            bool ours = !shell.IsLocked && (key.StartsWith('F') || shell.Dialog is not null || (key == "Escape" && shell.NotificationsOpen));
            if (!ours) return;
            e.Handled = true;
            await shell.HandleKeyAsync(key);
        }
    }

    private void ShowPrinter()
    {
        var printer = shell.Printer;
        PrinterText.Text = $"الطابعة {printer.PrinterName} {(printer.IsReady ? "جاهزة" : "غير جاهزة")}";
        PrinterDot.SetResourceReference(Shape.FillProperty, printer.IsReady ? "OkFgBrush" : "ErrorBrush");
    }

    private void ShowTheme()
    {
        ThemeGlyph.Text = App.IsDark ? "" : "";
    }

    private void ThemeClick(object sender, RoutedEventArgs e) { App.SetTheme(!App.IsDark); ShowTheme(); }
    private void CloseClick(object sender, RoutedEventArgs e) => Close();
    private void MinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void MaximizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void CloseNotifications(object sender, MouseButtonEventArgs e) => shell.NotificationsOpen = false;
    private void KeepNotifications(object sender, MouseButtonEventArgs e) => e.Handled = true;

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!shell.IsLocked && shell.Sale.Lines.Count > 0 &&
            MessageBox.Show(this, "في الفاتورة أصناف لم تُدفع. هل تريد إغلاق الكاشير؟", "ود الاستاذ — الكاشير",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No,
                MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) != MessageBoxResult.Yes)
            e.Cancel = true;
        base.OnClosing(e);
    }
}
