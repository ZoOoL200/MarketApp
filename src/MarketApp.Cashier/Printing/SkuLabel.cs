using System.Windows.Documents;
using System.Windows.Media.Imaging;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MarketApp.Cashier.Printing;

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

    internal static int Print(Window owner, string sku)
    {
        var symbols = Encode(sku);
        var dialog = new PrintDialog();
        // Labels go to their own printer, never the receipt printer: the last label printer chosen is offered again.
        if (LoadLabelPrinter() is { } remembered) dialog.PrintQueue = remembered;
        if (dialog.ShowDialog() != true) return 0;
        SaveLabelPrinter(dialog.PrintQueue);

        // The preview is authoritative. Send one page per label in a single job.
        var ticket = dialog.PrintTicket;
        int initial = ticket.CopyCount ?? 1;
        ticket.CopyCount = 1;
        dialog.PrintTicket = ticket;
        var caps = dialog.PrintQueue.GetPrintCapabilities(ticket);
        var area = caps.PageImageableArea;
        var printable = new Rect(area?.OriginWidth ?? 0, area?.OriginHeight ?? 0,
            area?.ExtentWidth ?? dialog.PrintableAreaWidth, area?.ExtentHeight ?? dialog.PrintableAreaHeight);
        var sheet = new Size(caps.OrientedPageMediaWidth ?? ticket.PageMediaSize?.Width ?? printable.Right,
            caps.OrientedPageMediaHeight ?? ticket.PageMediaSize?.Height ?? printable.Bottom);
        var label = DrawLabel(sku, symbols, printable.Size);
        var preview = new LabelPreview(new DrawingImage(label), initial, dialog.PrintQueue.Name) { Owner = owner };
        if (preview.ShowDialog() != true) return 0;
        var pages = new Pages(label, printable, sheet, preview.Copies);
        dialog.PrintDocument(pages, $"MarketApp SKU {sku}");
        return preview.Copies;
    }

    private static readonly string LabelPrinterFile =
        System.IO.Path.Combine(MarketApp.Cashier.Core.Device.DeviceStore.DefaultRoot, "label-printer.txt");

    private static System.Printing.PrintQueue? LoadLabelPrinter()
    {
        try
        {
            if (!System.IO.File.Exists(LabelPrinterFile)) return null;
            string name = System.IO.File.ReadAllText(LabelPrinterFile).Trim();
            if (name.Length == 0) return null;
            var server = new System.Printing.LocalPrintServer();   // not disposed: the returned queue belongs to it
            return server.GetPrintQueues([System.Printing.EnumeratedPrintQueueTypes.Local, System.Printing.EnumeratedPrintQueueTypes.Connections])
                .FirstOrDefault(q => string.Equals(q.FullName, name, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception e) when (e is System.Printing.PrintSystemException or System.IO.IOException or UnauthorizedAccessException) { return null; }
    }

    private static void SaveLabelPrinter(System.Printing.PrintQueue? queue)
    {
        if (queue is null) return;
        try
        {
            System.IO.Directory.CreateDirectory(MarketApp.Cashier.Core.Device.DeviceStore.DefaultRoot);
            System.IO.File.WriteAllText(LabelPrinterFile, queue.FullName);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { }
    }

    internal static DrawingGroup CreateLabel(string sku, Size available) =>
        DrawLabel(sku, Encode(sku), available);

    private static DrawingGroup DrawLabel(string sku, List<int> symbols, Size available)
    {
        const int quietModules = 12;
        int modules = quietModules * 2 + symbols.Sum(s => Patterns[s].Sum(c => c - '0'));
        double module = Math.Min(1.44, (available.Width - 4) / modules);
        var caption = new FormattedText(sku, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Consolas"), 13, Brushes.Black, 1.0);
        double width = modules * module;
        double logoSize = Math.Clamp(available.Height - caption.Height - 44, 24, 48);
        double barHeight = Math.Min(64, available.Height - logoSize - caption.Height - 10);
        if (module < 0.96 || barHeight < 34 || caption.WidthIncludingTrailingWhitespace > width)
            throw new InvalidOperationException("مساحة الطباعة صغيرة. اختر ملصقًا أكبر أو ورق A4 من إعدادات الطابعة.");

        var logo = new BitmapImage(new Uri("pack://application:,,,/MarketApp.Cashier;component/Assets/logo-mark.png"));
        var label = new DrawingGroup();
        using (var dc = label.Open())
        {
            double top = logoSize + 4;
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, top + barHeight + 2 + caption.Height));
            dc.DrawImage(logo, new Rect((width - logoSize) / 2, 0, logoSize, logoSize));
            double x = quietModules * module;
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
            dc.DrawText(caption, new Point((width - caption.WidthIncludingTrailingWhitespace) / 2,
                top + barHeight + 2));
        }
        label.Freeze();
        return label;
    }

    internal sealed class Pages(DrawingGroup label, Rect printable, Size sheet, int copies) : DocumentPaginator
    {
        public override bool IsPageCountValid => true;
        public override int PageCount { get; } = copies is >= 1 and <= 999
            ? copies : throw new ArgumentOutOfRangeException(nameof(copies));
        public override Size PageSize { get; set; } = sheet;
        public override IDocumentPaginatorSource Source => null!;

        public override DocumentPage GetPage(int pageNumber)
        {
            if (pageNumber < 0 || pageNumber >= PageCount) return DocumentPage.Missing;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.PushTransform(new TranslateTransform(
                    printable.X + (printable.Width - label.Bounds.Width) / 2, printable.Y + 2));
                dc.DrawDrawing(label);
                dc.Pop();
            }
            return new DocumentPage(visual, PageSize, new Rect(PageSize), printable);
        }
    }
}
