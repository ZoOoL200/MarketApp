using System.Diagnostics;
using System.Windows.Threading;

namespace MarketApp.Cashier;

public partial class MainWindow
{
    private readonly DispatcherTimer monitor = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly Stopwatch priceAge = new();
    private DateTime validUntil;
    private TimeSpan allowedAge;
    private bool probing, manualOffline;
    private DateTime nextRetry;

    private TimeSpan Remaining => TimeSpan.FromTicks(Math.Min((validUntil - DateTime.UtcNow).Ticks,
        (allowedAge - priceAge.Elapsed).Ticks));

    private void ShowConnection()
    {
        ConnectionBadge.Text = offline ? "دون اتصال" : "متصل";
        ModeNote.Visibility = VisibleWhen(offline);
        if (!offline) return;
        var left = Remaining;
        ModeNote.Text = left <= TimeSpan.Zero ? "انتهت المهلة · حدّث الأسعار للمتابعة" :
            $"{(left <= TimeSpan.FromMinutes(30) ? "تنبيه · " : "")}دون اتصال · متبقٍ {Math.Ceiling(left.TotalMinutes)} دقيقة";
        Confirm.IsEnabled = pending != null || (left > TimeSpan.Zero && rows.Count > 0 && !draftChanged);
    }

    private async void MonitorConnection(object? sender, EventArgs e)
    {
        if (busy || ReviewOverlay.IsVisible || probing || !SalePanel.IsVisible || pending != null) return;
        ShowConnection();
        if (manualOffline || DateTime.UtcNow < nextRetry) return;
        var currentSeller = seller;
        probing = true;
        try
        {
            bool reachable = await api.ReachableAsync();
            if (busy || ReviewOverlay.IsVisible || currentSeller != seller || branch == null || manualOffline || pending != null) return;
            if (!reachable)
            {
                offline = true;
                UpdateMode();
                return;
            }
            if (draftChanged || rows.Count != 0 || (!offline && !MyQueue.Any())) return;
            nextRetry = DateTime.UtcNow.AddMinutes(2);
            await RunAsync(SyncRegister);
        }
        catch (ObjectDisposedException) { }
        finally { probing = false; }
    }
}
