using System.Text;

namespace MarketApp.Cashier.Core.Sales;

/// <summary>
/// A barcode scanner types like a keyboard. When Windows is on the Arabic (101) layout, the letters of a SKU arrive
/// as Arabic characters (A → ِ , B → لآ ...). Digits and '-' are the same on both layouts.
/// This maps the Arabic layout back to the Latin keys so a scanned SKU is still found; it is used only for an
/// exact SKU match, never for searching product names.
/// </summary>
public static class ScanCode
{
    // Arabic (101) layout: character(s) typed → the Latin key that produced them. Longest sequences first (لا, لأ, لإ, لآ).
    private static readonly (string Arabic, char Latin)[] Keys =
    [
        ("لآ", 'B'), ("لأ", 'G'), ("لإ", 'T'), ("لا", 'b'),
        ("ض", 'q'), ("ص", 'w'), ("ث", 'e'), ("ق", 'r'), ("ف", 't'), ("غ", 'y'), ("ع", 'u'), ("ه", 'i'), ("خ", 'o'), ("ح", 'p'),
        ("ج", '['), ("د", ']'), ("ش", 'a'), ("س", 's'), ("ي", 'd'), ("ب", 'f'), ("ل", 'g'), ("ا", 'h'), ("ت", 'j'), ("ن", 'k'),
        ("م", 'l'), ("ك", ';'), ("ط", '\''), ("ئ", 'z'), ("ء", 'x'), ("ؤ", 'c'), ("ر", 'v'), ("ى", 'n'), ("ة", 'm'), ("و", ','),
        ("ز", '.'), ("ظ", '/'), ("ذ", '`'),
        // Shift layer: upper-case letters, which is what most scanners send for a SKU.
        ("َ", 'Q'), ("ً", 'W'), ("ُ", 'E'), ("ٌ", 'R'), ("إ", 'Y'), ("‘", 'U'), ("÷", 'I'), ("×", 'O'), ("؛", 'P'),
        ("ِ", 'A'), ("ٍ", 'S'), ("]", 'D'), ("[", 'F'), ("أ", 'H'), ("ـ", 'J'), ("،", 'K'), ("/", 'L'), ("~", 'Z'),
        ("ْ", 'X'), ("}", 'C'), ("{", 'V'), ("آ", 'N'), ("’", 'M'), ("؟", '?'),
        // Arabic-Indic digits typed by some layouts / number pads.
        ("٠", '0'), ("١", '1'), ("٢", '2'), ("٣", '3'), ("٤", '4'), ("٥", '5'), ("٦", '6'), ("٧", '7'), ("٨", '8'), ("٩", '9'),
    ];

    /// <summary>The Latin text the same keys would have typed; text with no Arabic characters is returned unchanged.</summary>
    public static string ToLatinKeys(string text)
    {
        if (!text.Any(c => c >= '؀' && c <= 'ۿ' || c is '‘' or '’' or '÷' or '×')) return text;
        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length;)
        {
            var match = Keys.FirstOrDefault(k => string.CompareOrdinal(text, i, k.Arabic, 0, k.Arabic.Length) == 0);
            if (match.Arabic is null) { result.Append(text[i]); i++; continue; }
            result.Append(match.Latin);
            i += match.Arabic.Length;
        }
        return result.ToString();
    }

    /// <summary>The product whose SKU equals the code exactly (case ignored), also when it was typed on the Arabic layout.</summary>
    public static SellableProduct? Find(IEnumerable<SellableProduct> catalog, string code)
    {
        code = code.Trim();
        if (code.Length == 0) return null;
        var list = catalog as IReadOnlyCollection<SellableProduct> ?? catalog.ToList();
        var exact = list.FirstOrDefault(p => string.Equals(p.Sku, code, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;
        string latin = ToLatinKeys(code);
        return latin == code ? null : list.FirstOrDefault(p => string.Equals(p.Sku, latin, StringComparison.OrdinalIgnoreCase));
    }
}
