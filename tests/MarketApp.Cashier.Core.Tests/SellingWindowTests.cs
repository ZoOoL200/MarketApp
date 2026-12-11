using MarketApp.Application.DTOs.Sales;
using MarketApp.Cashier.Core.Offline;

namespace MarketApp.Cashier.Core.Tests;

public sealed class SellingWindowTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("selling-window-").FullName;
    private DateTime wall = new(2026, 12, 7, 8, 0, 0, DateTimeKind.Utc);
    private long ticks = 3_600_000; // PC booted an hour ago
    private string File => Path.Combine(folder, "heartbeat.json");
    private static readonly DateTime Server = new(2026, 12, 7, 8, 0, 30, DateTimeKind.Utc);

    private SellingWindow Create() => new(File, () => wall, () => ticks);
    private void Pass(TimeSpan time) { wall += time; ticks += (long)time.TotalMilliseconds; }
    private static RegisterHeartbeatResultDto Beat() => new(Server, 24, Server.AddHours(24));

    [Fact]
    public void Without_a_heartbeat_offline_selling_is_locked()
    {
        var window = Create();
        Assert.False(window.HasHeartbeat);
        Assert.Equal(OfflineState.Locked, window.State());
    }

    [Fact]
    public void Sells_for_24_hours_of_server_time_then_locks()
    {
        var window = Create();
        window.Record(Beat());
        Assert.Equal(OfflineState.Allowed, window.State());
        Pass(TimeSpan.FromHours(22.5));
        Assert.Equal(OfflineState.EndingSoon, window.State());
        Assert.Equal(TimeSpan.FromHours(1.5), window.Remaining());
        Pass(TimeSpan.FromHours(1.5));
        Assert.Equal(OfflineState.Locked, window.State());
    }

    [Fact]
    public void Moving_the_pc_clock_back_does_not_extend_the_window_in_the_same_session()
    {
        var window = Create();
        window.Record(Beat());
        Pass(TimeSpan.FromHours(23));
        wall -= TimeSpan.FromHours(20); // seller moves the clock back
        Assert.Equal(TimeSpan.FromHours(1), window.Remaining());
    }

    [Fact]
    public void After_a_restart_the_window_survives_and_uses_the_wall_clock()
    {
        Create().Record(Beat());
        wall += TimeSpan.FromHours(10);
        ticks = 60_000; // restarted a minute ago
        var window = Create();
        Assert.Equal(TimeSpan.FromHours(14), window.Remaining());
    }

    [Fact]
    public void After_a_restart_a_clock_moved_back_locks_selling()
    {
        var first = Create();
        first.Record(Beat());
        Pass(TimeSpan.FromHours(5));
        Assert.Equal(TimeSpan.FromHours(19), first.Remaining()); // high-water mark saved
        wall -= TimeSpan.FromHours(4);
        ticks = 60_000;
        var window = Create();
        Assert.Equal(OfflineState.Locked, window.State());
    }

    [Fact]
    public void A_restart_with_a_tick_counter_past_the_old_one_is_not_mistaken_for_the_same_session()
    {
        Create().Record(Beat());          // synced an hour after boot
        wall += TimeSpan.FromHours(6);    // PC off for hours, then on for 3 hours
        ticks = 3 * 3_600_000;
        Assert.Equal(TimeSpan.FromHours(18), Create().Remaining());
    }

    [Fact]
    public void A_new_heartbeat_restarts_the_window()
    {
        var window = Create();
        window.Record(Beat());
        Pass(TimeSpan.FromHours(23));
        window.Record(new(Server.AddHours(23), 24, Server.AddHours(47)));
        Assert.Equal(TimeSpan.FromHours(24), window.Remaining());
    }

    public void Dispose() => Directory.Delete(folder, true);
}
