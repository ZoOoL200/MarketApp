using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MarketApp.Cashier;

internal static class SkuLabel
{
    // Code 128 widths, ordered from symbol 0 to the stop symbol (106).
    private static readonly string[] Patterns = "212222 222122 222221 121223 121322 131222 122213 122312 132212 221213 221312 231212 112232 122132 122231 113222 123122 123221 223211 221132 221231 213212 223112 312131 311222 321122 321221 312212 322112 322211 212123 212321 232121 111323 131123 131321 112313 132113 132311 211313 231113 231311 112133 112331 132131 113123 113321 133121 313121 211331 231131 213113 213311 213131 311123 311321 331121 312113 312311 332111 314111 221411 431111 111224 111422 121124 121421 141122 141221 112214 112412 122114 122411 142112 142211 241211 221114 413111 241112 134111 111242 121142 121241 114212 124112 124211 411212 421112 421211 212141 214121 412121 111143 111341 131141 114113 114311 411113 411311 113141 114131 311141 411131 211412 211214 211232 2331112".Split(' ');

    private static List<int> Encode(string sku)
    {
        if (sku.Length is 0 or > 64 || sku.Any(c => c < ' ' || c > '~'))
            throw new ArgumentException("يتطلب الملصق رمز SKU من 1 إلى 64 حرفًا قابلًا للطباعة بالأبجدية اللاتينية.");
        var symbols = new List<int> { 104 }; // Code B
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

    internal static bool Print(string sku)
    {
        var symbols = Encode(sku);
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true) return false;
        var area = dialog.PrintQueue.GetPrintCapabilities(dialog.PrintTicket).PageImageableArea;
        double width = area?.ExtentWidth ?? dialog.PrintableAreaWidth;
        double height = area?.ExtentHeight ?? dialog.PrintableAreaHeight;
        const int quietModules = 12;
        int modules = quietModules * 2 + symbols.Sum(s => Patterns[s].Sum(c => c - '0'));
        double module = Math.Min(1.44, (width - 4) / modules);
        if (module < 0.96 || height < 58)
            throw new InvalidOperationException("اختر مقاس ملصق أعرض أو ورق A4 من إعدادات الطابعة.");
        double barHeight = Math.Min(64, height - 24);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            double left = (area?.OriginWidth ?? 0) + (width - modules * module) / 2;
            double top = (area?.OriginHeight ?? 0) + 2;
            dc.DrawRectangle(Brushes.White, null, new Rect(left, top, modules * module, barHeight + 20));
            double x = left + quietModules * module;
            foreach (int symbol in symbols)
            {
                bool isBar = true;
                foreach (char digit in Patterns[symbol])
                {
                    double w = (digit - '0') * module;
                    if (isBar) dc.DrawRectangle(Brushes.Black, null, new Rect(x, top, w, barHeight));
                    x += w;
                    isBar = !isBar;
                }
            }
            var caption = new FormattedText(sku, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Consolas"), 13, Brushes.Black, 1.0);
            dc.DrawText(caption, new Point(left + (modules * module - caption.WidthIncludingTrailingWhitespace) / 2,
                top + barHeight + 2));
        }
        dialog.PrintVisual(visual, $"MarketApp SKU {sku}");
        return true;
    }
}
