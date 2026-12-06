using System.Threading;
using System.Windows;

namespace MarketApp.Cashier;

public partial class App : System.Windows.Application
{
    private Mutex? instance;
    protected override void OnStartup(StartupEventArgs e)
    {
        instance = new Mutex(false, @"Local\MarketApp.Cashier", out bool first);
        if (!first)
        {
            MessageBox.Show("تطبيق الكاشير مفتوح بالفعل.");
            Shutdown();
            return;
        }
        base.OnStartup(e);
    }
    protected override void OnExit(ExitEventArgs e)
    {
        instance?.Dispose();
        base.OnExit(e);
    }
}
