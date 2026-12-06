using System.Globalization;
using System.Numerics;

namespace MarketApp.Application.Services;

public static class SaleReceiptNumber
{
    public const string OfflineNotePrefix = "مرجع الإيصال المؤقت ";
    public static TimeZoneInfo BranchZone { get; } = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Sudan Standard Time" : "Africa/Khartoum");

    public static DateOnly BusinessDay(DateTime soldAtUtc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(soldAtUtc, BranchZone));

    public static string Format(string code, DateOnly day, long sequence) =>
        FormattableString.Invariant($"{code}-{day:yyyyMMdd}-{sequence:D4}");

    public static string OfflineReference(Guid clientId, DateOnly day)
    {
        // Encode all 128 bits: disconnected tills never share a counter.
        const string alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        var value = new BigInteger(clientId.ToByteArray(), isUnsigned: true);
        Span<char> digits = stackalloc char[26];
        for (int i = digits.Length - 1; i >= 0; --i)
        {
            digits[i] = alphabet[(int)(value & 31)];
            value >>= 5;
        }
        return "L-" + day.ToString("yyMMdd", CultureInfo.InvariantCulture) + "-" + new string(digits);
    }

    public static string? PrintedReference(string? notes, Guid clientId, DateOnly day)
    {
        if (notes?.StartsWith(OfflineNotePrefix, StringComparison.Ordinal) != true) return null;
        string reference = notes[OfflineNotePrefix.Length..];
        if (reference == OfflineReference(clientId, day)) return reference;
        // Older tills printed the date in their workstation calendar and the first 12 hex digits.
        if (reference.Length == 21 && reference.StartsWith("L-", StringComparison.Ordinal) &&
            reference[8] == '-' && reference.AsSpan(2, 6).IndexOfAnyExceptInRange('0', '9') < 0 &&
            reference[9..] == clientId.ToString("N")[..12].ToUpperInvariant()) return reference;
        return null;
    }
}
