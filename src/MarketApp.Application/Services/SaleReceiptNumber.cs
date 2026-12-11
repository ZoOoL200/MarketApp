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

    /// <summary>Final number a register prints while offline: branch, register code, day, the register's own sequence
    /// (e.g. BR-001-K1-20261211-0005). It never changes when the sale is synced.</summary>
    public static string OfflineNumber(string branchCode, string registerCode, DateOnly day, int sequence) =>
        FormattableString.Invariant($"{branchCode}-{registerCode}-{day:yyyyMMdd}-{sequence:D4}");

    /// <summary>The final offline number written in the sale notes, if it is well formed for this branch and day.</summary>
    public static string? FinalOfflineNumber(string? notes, string branchCode, DateOnly day)
    {
        if (notes?.StartsWith(OfflineNotePrefix, StringComparison.Ordinal) != true) return null;
        string reference = notes[OfflineNotePrefix.Length..];
        var match = System.Text.RegularExpressions.Regex.Match(reference,
            "^" + System.Text.RegularExpressions.Regex.Escape(branchCode) + @"-K([1-9][0-9]{0,2})-([0-9]{8})-([0-9]{4})$");
        if (!match.Success || match.Groups[2].Value != day.ToString("yyyyMMdd", CultureInfo.InvariantCulture) || match.Groups[3].Value == "0000") return null;
        return reference;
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
