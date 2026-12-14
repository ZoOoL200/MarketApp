namespace MarketApp.Cashier.Core.Printing;

/// <summary>
/// Code 128 (subset B) for product SKU labels. UI-free so the bar widths can be checked and decoded in tests.
/// Scanners read the ratio between bars (1, 2, 3 or 4 modules). If one module is not a whole number of
/// device pixels or printer dots, rounding turns 1:2 into 1:1 and the code becomes unreadable, so every
/// size here is chosen in whole dots.
/// </summary>
public static class Code128
{
    /// <summary>White margin on each side, in modules (the standard asks for at least 10).</summary>
    public const int QuietModules = 12;

    /// <summary>Thinnest bar we accept on paper: 0.25 mm, in WPF units (1/96 inch).</summary>
    public const double MinModuleDip = 0.25 / 25.4 * 96;

    /// <summary>Widest bar we draw: 0.38 mm, in WPF units.</summary>
    public const double MaxModuleDip = 1.44;

    // Code 128 widths, ordered from symbol 0 to the stop symbol (106): bar, space, bar, space...
    private static readonly string[] Patterns = "212222 222122 222221 121223 121322 131222 122213 122312 132212 221213 221312 231212 112232 122132 122231 113222 123122 123221 223211 221132 221231 213212 223112 312131 311222 321122 321221 312212 322112 322211 212123 212321 232121 111323 131123 131321 112313 132113 132311 211313 231113 231311 112133 112331 132131 113123 113321 133121 313121 211331 231131 213113 213311 213131 311123 311321 331121 312113 312311 332111 314111 221411 431111 111224 111422 121124 121421 141122 141221 112214 112412 122114 122411 142112 142211 241211 221114 413111 241112 134111 111242 121142 121241 114212 124112 124211 411212 421112 421211 212141 214121 412121 111143 111341 131141 114113 114311 411113 411311 113141 114131 311141 411131 211412 211214 211232 2331112".Split(' ');

    public const string InvalidSkuMessage = "يتطلب الملصق رمز SKU من 1 إلى 64 حرفًا قابلًا للطباعة بالأبجدية اللاتينية.";

    public static bool CanEncode(string sku) => sku.Length is >= 1 and <= 64 && sku.All(c => c is >= ' ' and <= '~');

    /// <summary>Start B, the data, the checksum and the stop symbol.</summary>
    public static IReadOnlyList<int> Symbols(string sku)
    {
        if (!CanEncode(sku)) throw new ArgumentException(InvalidSkuMessage, nameof(sku));
        var symbols = new List<int> { 104 };
        int checksum = 104;
        for (int i = 0; i < sku.Length; i++)
        {
            int code = sku[i] - 32;
            checksum += (i + 1) * code;
            symbols.Add(code);
        }
        symbols.Add(checksum % 103);
        symbols.Add(106);
        return symbols;
    }

    /// <summary>Widths in modules, alternating bar and space, starting with a bar (quiet zones not included).</summary>
    public static IReadOnlyList<int> Widths(string sku) =>
        Symbols(sku).SelectMany(s => Patterns[s].Select(c => c - '0')).ToList();

    /// <summary>Whole width in modules, quiet zones included.</summary>
    public static int TotalModules(string sku) => QuietModules * 2 + Widths(sku).Sum();

    /// <summary>
    /// The module in WPF units for a device of <paramref name="dotsPerInch"/>: the largest whole number of dots
    /// that fits <paramref name="availableDip"/> and is not wider than <paramref name="maxModuleDip"/>.
    /// Null when even one acceptable module does not fit.
    /// </summary>
    public static double? ModuleDip(string sku, double dotsPerInch, double availableDip,
        double maxModuleDip = MaxModuleDip, double minModuleDip = MinModuleDip)
    {
        if (dotsPerInch <= 0 || double.IsNaN(dotsPerInch)) throw new ArgumentOutOfRangeException(nameof(dotsPerInch));
        double dotDip = 96 / dotsPerInch;
        double wanted = Math.Min(maxModuleDip, availableDip / TotalModules(sku));
        int dots = (int)Math.Floor(wanted / dotDip + 1e-9);
        if (dots < 1) return null;
        double module = dots * dotDip;
        return module + 1e-9 < minModuleDip ? null : module;
    }

    /// <summary>One pixel row of the code, quiet zones included: true is black.</summary>
    public static bool[] Row(string sku, int dotsPerModule)
    {
        if (dotsPerModule < 1) throw new ArgumentOutOfRangeException(nameof(dotsPerModule));
        var row = new bool[TotalModules(sku) * dotsPerModule];
        int x = QuietModules * dotsPerModule;
        bool bar = true;
        foreach (int w in Widths(sku))
        {
            if (bar) Array.Fill(row, true, x, w * dotsPerModule);
            x += w * dotsPerModule;
            bar = !bar;
        }
        return row;
    }
}
