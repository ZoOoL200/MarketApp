using System.Text.Json;
using MarketApp.Application.Services;

namespace MarketApp.Cashier.Core.Offline;

/// <summary>
/// Final receipt numbers for sales made offline: branch, this register's code (from the server), the business day and
/// this register's own sequence for that day, e.g. BR-001-K1-20261211-0005. The number is printed once and never
/// changes on sync. Kept per branch in register.json so a restart never reuses a number.
/// </summary>
public sealed class OfflineNumbers(string dataFolder)
{
    // Codes and counters are kept per branch: a code is only valid in the branch that gave it.
    private sealed record State(Dictionary<string, string> Codes, Dictionary<string, Dictionary<string, int>> Last);
    private readonly object gate = new();
    private string Path => System.IO.Path.Combine(dataFolder, "register.json");

    private State Load()
    {
        try { return JsonSerializer.Deserialize<State>(File.ReadAllBytes(Path)) ?? new([], []); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return new([], []); }
    }

    private void Save(State state)
    {
        Directory.CreateDirectory(dataFolder);
        string temp = Path + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(state));
        File.Move(temp, Path, overwrite: true);
    }

    public string? RegisterCode(Guid branchId) { lock (gate) return Load().Codes.GetValueOrDefault(branchId.ToString("N")); }

    /// <summary>Remember the code the server gave this register in this branch (heartbeat).</summary>
    public void SetCode(Guid branchId, string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return;
        lock (gate)
        {
            var s = Load(); var key = branchId.ToString("N");
            if (s.Codes.GetValueOrDefault(key) == code) return;
            s.Codes[key] = code; Save(s);
        }
    }

    /// <summary>Takes the next number for this branch and day; null until the register has received its code.</summary>
    public string? Next(Guid branchId, string branchCode, DateOnly day)
    {
        lock (gate)
        {
            var s = Load();
            var key = branchId.ToString("N");
            if (!s.Codes.TryGetValue(key, out var code)) return null;
            if (!s.Last.TryGetValue(key, out var days)) s.Last[key] = days = [];
            var dayKey = day.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
            int next = days.GetValueOrDefault(dayKey) + 1;
            // Only today's counter is needed; older days are dropped so the file stays small.
            foreach (var old in days.Keys.Where(k => k != dayKey).ToList()) days.Remove(old);
            days[dayKey] = next;
            Save(s);
            return SaleReceiptNumber.OfflineNumber(branchCode, code, day, next);
        }
    }
}
