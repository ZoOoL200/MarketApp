using System.Globalization;

namespace MarketApp.Cashier.Core;

/// <summary>Numbers use Western digits with thousands separators, as in the design (e.g. 40,500).</summary>
public static class Fmt
{
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");
    private static readonly TimeZoneInfo Sudan = FindSudan();

    public static string Money(decimal value) => value.ToString("#,0.##", En);
    public static string Sdg(decimal value) => Money(value) + " ج.س";
    public static string Qty(decimal value) => value.ToString("#,0.###", En);

    /// <summary>Parses what the user typed ("18,000", " 2.5 ") or null.</summary>
    public static decimal? Parse(string? text)
    {
        string t = (text ?? "").Replace(",", "").Replace("٬", "").Trim();
        t = new string(t.Select(c => c is >= '٠' and <= '٩' ? (char)('0' + (c - '٠')) : c == '٫' ? '.' : c).ToArray());
        return decimal.TryParse(t, NumberStyles.Number, En, out var v) ? v : null;
    }

    public static int Decimals(string? text)
    {
        string t = (text ?? "").Replace(",", "").Trim();
        int i = t.IndexOf('.');
        return i < 0 ? 0 : t.Length - i - 1;
    }

    public static DateTime ToSudan(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Sudan);

    /// <summary>"10:31 ص" style clock time in Sudan.</summary>
    public static string Time(DateTime utc)
    {
        var t = ToSudan(utc);
        int h = t.Hour % 12 == 0 ? 12 : t.Hour % 12;
        return $"{h}:{t.Minute:00} {(t.Hour < 12 ? "ص" : "م")}";
    }

    public static string Day(DateTime utc, DateTime nowUtc)
    {
        var d = ToSudan(utc).Date; var today = ToSudan(nowUtc).Date;
        return d == today ? "اليوم" : d == today.AddDays(-1) ? "أمس" : d.ToString("dd/MM", En);
    }

    public static string DayTime(DateTime utc, DateTime nowUtc) => $"{Day(utc, nowUtc)} {Time(utc)}";
    public static string Date(DateTime utc) => ToSudan(utc).ToString("dd/MM/yyyy", En);

    public static string Hours(TimeSpan span) =>
        span.TotalHours >= 1 ? $"{Math.Floor(span.TotalHours):0} ساعة" : $"{Math.Max(1, Math.Ceiling(span.TotalMinutes)):0} دقيقة";

    private static TimeZoneInfo FindSudan()
    {
        foreach (string id in new[] { "Africa/Khartoum", "Sudan Standard Time" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { } catch (InvalidTimeZoneException) { }
        return TimeZoneInfo.CreateCustomTimeZone("Sudan", TimeSpan.FromHours(2), "Sudan", "Sudan");
    }
}
