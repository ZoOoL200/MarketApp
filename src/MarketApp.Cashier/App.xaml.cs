using System.IO;
using System.Reflection;
using System.Windows;
using MarketApp.Cashier.Core.Api;
using MarketApp.Cashier.Core.Device;
using MarketApp.Cashier.Core.Session;
using MarketApp.Cashier.Core.ViewModels;
using MarketApp.Cashier.Printing;

namespace MarketApp.Cashier;

public partial class App : System.Windows.Application
{
    private CashierContext? context;
    private static readonly string ThemeFile = Path.Combine(DeviceStore.DefaultRoot, "theme.txt");

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show("حدث خطأ غير متوقع. احفظ عملك وأعد تشغيل الكاشير.\n\n" + args.Exception.Message, "ود الاستاذ — الكاشير",
                MessageBoxButton.OK, MessageBoxImage.Error, MessageBoxResult.OK, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            args.Handled = true;
        };
        SetTheme(LoadTheme());
        var device = new DeviceStore();
        var server = e.Args.Length > 0 && e.Args[0].StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? DeviceStore.ParseServer(e.Args[0]) : device.LoadServer();
        if (e.Args.Length > 0) device.SaveServer(server);
        context = new CashierContext(device, new CashierApiClient(server));
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3);
        var shell = new ShellViewModel(context, new ReceiptPrinter(), version);
        Converters.ProductPhoto.Resolve = shell.PhotoPath;
        var window = new MainWindow(shell);
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        context?.Dispose();
        base.OnExit(e);
    }

    public static bool IsDark { get; private set; }

    /// <summary>Swaps the palette dictionary; every colour in the views is a DynamicResource.</summary>
    public static void SetTheme(bool dark)
    {
        IsDark = dark;
        var dictionaries = Current.Resources.MergedDictionaries;
        int index = dictionaries.ToList().FindIndex(d => d.Source?.OriginalString is "Theme/Light.xaml" or "Theme/Dark.xaml");
        var palette = new ResourceDictionary { Source = new Uri(dark ? "Theme/Dark.xaml" : "Theme/Light.xaml", UriKind.Relative) };
        if (index < 0) dictionaries.Insert(0, palette); else dictionaries[index] = palette;
        try { Directory.CreateDirectory(DeviceStore.DefaultRoot); File.WriteAllText(ThemeFile, dark ? "dark" : "light"); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static bool LoadTheme()
    {
        try { return File.ReadAllText(ThemeFile).Trim() == "dark"; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
}
