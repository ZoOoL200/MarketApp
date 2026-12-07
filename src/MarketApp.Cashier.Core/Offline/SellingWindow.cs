using System.Text.Json;
using MarketApp.Application.DTOs.Sales;

namespace MarketApp.Cashier.Core.Offline;

/// <summary>
/// BR-SAL-12: while offline the register may keep selling only until the server's SellUntilUtc from the last
/// successful heartbeat (LastSeen + OfflineHours, 24h today). Time is estimated from the server's clock:
/// within one Windows session the monotonic tick counter is used, so moving the PC clock does not extend the window.
/// After a restart (or a wall-clock change) the wall clock is used, and an estimate earlier than one the register
/// already reached means the clock was moved back: selling locks until the next heartbeat.
/// </summary>
public sealed class SellingWindow
{
    public static readonly TimeSpan WarnBefore = TimeSpan.FromHours(2);
    private static readonly TimeSpan BootTolerance = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan BackwardTolerance = TimeSpan.FromMinutes(5);

    private readonly string? path;
    private readonly Func<DateTime> utcNow;
    private readonly Func<long> tickNow;
    private Snapshot? last;
    private DateTime savedHighWater;
    private bool recordedThisRun; // a heartbeat in this process means the tick counter is from the same Windows session

    public SellingWindow(string? path, Func<DateTime>? utcNow = null, Func<long>? tickNow = null)
    {
        this.path = path;
        this.utcNow = utcNow ?? (() => DateTime.UtcNow);
        this.tickNow = tickNow ?? (() => Environment.TickCount64);
        last = Load();
        savedHighWater = last?.HighWaterServerUtc ?? default;
    }

    public bool HasHeartbeat => last is not null;
    public int OfflineHours => last?.OfflineHours ?? 0;
    public DateTime? SellUntilUtc => last?.SellUntilUtc;

    public void Record(RegisterHeartbeatResultDto heartbeat)
    {
        DateTime local = utcNow();
        long ticks = tickNow();
        last = new Snapshot(heartbeat.ServerTimeUtc, heartbeat.SellUntilUtc, heartbeat.OfflineHours,
            local, ticks, local - TimeSpan.FromMilliseconds(ticks), heartbeat.ServerTimeUtc);
        recordedThisRun = true;
        Save();
    }

    /// <summary>Best estimate of the server's current time, or null when it cannot be trusted.</summary>
    public DateTime? EstimatedServerUtc()
    {
        if (last is null) return null;
        DateTime local = utcNow();
        long ticks = tickNow();
        DateTime boot = local - TimeSpan.FromMilliseconds(ticks);
        DateTime estimate;
        if (ticks >= last.TickAtSync && (recordedThisRun || (boot - last.BootUtc).Duration() <= BootTolerance))
            estimate = last.ServerUtc + TimeSpan.FromMilliseconds(ticks - last.TickAtSync);
        else
        {
            estimate = last.ServerUtc + (local - last.LocalUtcAtSync);
            if (estimate < last.HighWaterServerUtc - BackwardTolerance) return null;
        }
        if (estimate > last.HighWaterServerUtc)
        {
            last = last with { HighWaterServerUtc = estimate };
            if (estimate - savedHighWater >= TimeSpan.FromMinutes(1)) Save();
        }
        return estimate;
    }

    /// <summary>Time left to sell offline; zero when locked.</summary>
    public TimeSpan Remaining()
    {
        if (last is null || EstimatedServerUtc() is not DateTime now) return TimeSpan.Zero;
        var left = last.SellUntilUtc - now;
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    public OfflineState State()
    {
        var left = Remaining();
        return left == TimeSpan.Zero ? OfflineState.Locked : left <= WarnBefore ? OfflineState.EndingSoon : OfflineState.Allowed;
    }

    private Snapshot? Load()
    {
        if (path is null || !File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<Snapshot>(File.ReadAllBytes(path)); }
        catch (JsonException) { return null; }
    }

    private void Save()
    {
        if (path is null || last is null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(last));
        File.Move(temp, path, overwrite: true);
        savedHighWater = last.HighWaterServerUtc;
    }

    internal sealed record Snapshot(DateTime ServerUtc, DateTime SellUntilUtc, int OfflineHours,
        DateTime LocalUtcAtSync, long TickAtSync, DateTime BootUtc, DateTime HighWaterServerUtc);
}

public enum OfflineState { Allowed, EndingSoon, Locked }
