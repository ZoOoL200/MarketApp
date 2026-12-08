using System.Globalization;
using MarketApp.Application.Services;

namespace MarketApp.Web.Services;

// Number and time display of the design system: Latin digits, thousands separators, branch time (Khartoum).
public static class WaFormat
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // Negative amounts carry a leading minus sign that reads correctly inside Arabic text.
    public static string Amount(decimal value)
    {
        var abs = Math.Abs(value);
        var text = decimal.Round(abs, 2) == decimal.Round(abs, 0) ? abs.ToString("N0", Invariant) : abs.ToString("N2", Invariant);
        return value < 0 ? "− " + text : text;
    }

    public static string Sdg(decimal value) => Amount(value) + " ج.س";
    public static string Usd(decimal value) => "$" + value.ToString("N2", Invariant);
    public static string UsdSigned(decimal value) => value < 0 ? "− " + Usd(-value) : Usd(value);

    public static string Quantity(decimal value) =>
        decimal.Round(value, 0) == value ? value.ToString("N0", Invariant) : value.ToString("0.###", Invariant);

    public static DateTime Local(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), SaleReceiptNumber.BranchZone);

    public static DateOnly Today(DateTime? nowUtc = null) => SaleReceiptNumber.BusinessDay(nowUtc ?? DateTime.UtcNow);

    public static string Clock(DateTime utc)
    {
        var t = Local(utc);
        var hour = t.Hour % 12 == 0 ? 12 : t.Hour % 12;
        return $"{hour}:{t.Minute:00} {(t.Hour < 12 ? "ص" : "م")}";
    }

    // «اليوم 10:20 ص» · «أمس 11:05 م» · «03/12 · 1:40 م»
    public static string When(DateTime utc, DateTime? nowUtc = null)
    {
        var day = SaleReceiptNumber.BusinessDay(utc);
        var today = Today(nowUtc);
        var prefix = day == today ? "اليوم" : day == today.AddDays(-1) ? "أمس" : day.ToString("dd/MM", Invariant) + " ·";
        return $"{prefix} {Clock(utc)}";
    }

    // «منذ 5 دقائق» · «منذ ساعة» · «منذ 3 ساعات» · «منذ يومين»
    public static string Ago(DateTime utc, DateTime? nowUtc = null)
    {
        var span = (nowUtc ?? DateTime.UtcNow) - DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        if (span.TotalMinutes < 1) return "الآن";
        if (span.TotalMinutes < 60) return "منذ " + Count((int)span.TotalMinutes, "دقيقة", "دقيقتين", "دقائق");
        if (span.TotalHours < 24) return "منذ " + Count((int)span.TotalHours, "ساعة", "ساعتين", "ساعات");
        return "منذ " + Count((int)span.TotalDays, "يوم", "يومين", "أيام");
    }

    private static string Count(int n, string one, string two, string few) => n switch
    {
        1 => one, 2 => two, >= 3 and <= 10 => $"{n} {few}", _ => $"{n} {one}اً".Replace("ةاً", "ة")
    };

    public static string Date(DateOnly day) => day.ToString("dd/MM/yyyy", Invariant);

    public static string DayName(DateOnly day) => day.DayOfWeek switch
    {
        DayOfWeek.Sunday => "الأحد", DayOfWeek.Monday => "الاثنين", DayOfWeek.Tuesday => "الثلاثاء",
        DayOfWeek.Wednesday => "الأربعاء", DayOfWeek.Thursday => "الخميس", DayOfWeek.Friday => "الجمعة", _ => "السبت"
    };

    public static string Items(int n) => n switch { 0 => "بلا أصناف", 1 => "صنف واحد", 2 => "صنفان", >= 3 and <= 10 => $"{n} أصناف", _ => $"{n} صنفاً" };
}
