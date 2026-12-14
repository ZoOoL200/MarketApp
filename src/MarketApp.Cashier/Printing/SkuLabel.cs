using System.Windows.Documents;
using System.Windows.Media.Imaging;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MarketApp.Cashier.Core.Printing;

namespace MarketApp.Cashier.Printing;

internal static class SkuLabel
{
    internal static int Print(Window owner, string sku)
    {
        if (!Code128.CanEncode(sku)) throw new ArgumentException(Code128.InvalidSkuMessage);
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
        // Bars must be whole printer dots wide, or the driver's rounding breaks the 1:2:3:4 ratios.
        double printerDpi = ticket.PageResolution?.X is int dpi and > 0 ? dpi : 600;
        var label = DrawLabel(sku, printable.Size, printerDpi);
        var preview = new LabelPreview(PreviewImage(sku, owner), initial, dialog.PrintQueue.Name) { Owner = owner };
        if (preview.ShowDialog() != true) return 0;
        var pages = new Pages(label, printable, sheet, preview.Copies, printerDpi);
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

    internal static DrawingGroup CreateLabel(string sku, Size available, double dotsPerInch = 600) =>
        DrawLabel(sku, available, dotsPerInch);

    /// <summary>
    /// The on-screen preview as a bitmap with one bitmap pixel per screen pixel and whole pixels per module.
    /// A scaled vector preview gave modules of about 1.6 pixels, which a phone camera cannot read.
    /// </summary>
    internal static BitmapSource PreviewImage(string sku, Visual owner)
    {
        var dpi = VisualTreeHelper.GetDpi(owner);
        double screenDpi = dpi.PixelsPerInchX;
        // Up to 3 screen pixels per module at 100% (bigger than the paper label), inside the preview box (about 366 units wide).
        var drawing = DrawLabel(sku, new Size(360, 174), screenDpi, maxModuleDip: 3, minModuleDip: 96 / screenDpi);
        int width = (int)Math.Ceiling(drawing.Bounds.Width * dpi.DpiScaleX);
        int height = (int)Math.Ceiling(drawing.Bounds.Height * dpi.DpiScaleY);
        var visual = new DrawingVisual();
        RenderOptions.SetEdgeMode(visual, EdgeMode.Aliased);
        using (var dc = visual.RenderOpen()) dc.DrawDrawing(drawing);
        var bitmap = new RenderTargetBitmap(width, height, screenDpi, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static DrawingGroup DrawLabel(string sku, Size available, double dotsPerInch,
        double maxModuleDip = Code128.MaxModuleDip, double minModuleDip = Code128.MinModuleDip)
    {
        int modules = Code128.TotalModules(sku);
        var caption = new FormattedText(sku, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Consolas"), 13, Brushes.Black, 1.0);
        double logoSize = Math.Clamp(available.Height - caption.Height - 44, 24, 48);
        double barHeight = Math.Min(64, available.Height - logoSize - caption.Height - 10);
        double? fitted = Code128.ModuleDip(sku, dotsPerInch, available.Width - 4, maxModuleDip, minModuleDip);
        double module = fitted ?? 0;
        double width = modules * module;
        if (fitted is null || barHeight < 34 || caption.WidthIncludingTrailingWhitespace > width)
            throw new InvalidOperationException("مساحة الطباعة صغيرة. اختر ملصقًا أكبر أو ورق A4 من إعدادات الطابعة.");
        // Bar edges on whole dots: the quiet zone and every bar are whole multiples of the module.
        double dot = 96 / dotsPerInch;
        double top = Math.Round((logoSize + 4) / dot) * dot;

        var logo = new BitmapImage(new Uri("pack://application:,,,/MarketApp.Cashier;component/Assets/logo-mark.png"));
        var label = new DrawingGroup();
        using (var dc = label.Open())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, top + barHeight + 2 + caption.Height));
            dc.DrawImage(logo, new Rect((width - logoSize) / 2, 0, logoSize, logoSize));
            double x = Code128.QuietModules * module;
            bool isBar = true;
            foreach (int w in Code128.Widths(sku))
            {
                if (isBar) dc.DrawRectangle(Brushes.Black, null, new Rect(x, top, w * module, barHeight));
                x += w * module;
                isBar = !isBar;
            }
            dc.DrawText(caption, new Point((width - caption.WidthIncludingTrailingWhitespace) / 2,
                top + barHeight + 2));
        }
        label.Freeze();
        return label;
    }

    internal sealed class Pages(DrawingGroup label, Rect printable, Size sheet, int copies, double dotsPerInch) : DocumentPaginator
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
            RenderOptions.SetEdgeMode(visual, EdgeMode.Aliased);
            double dot = 96 / dotsPerInch;
            using (var dc = visual.RenderOpen())
            {
                // Whole-dot offset so every bar edge lands on a printer dot.
                dc.PushTransform(new TranslateTransform(
                    Math.Round((printable.X + (printable.Width - label.Bounds.Width) / 2) / dot) * dot,
                    Math.Round((printable.Y + 2) / dot) * dot));
                dc.DrawDrawing(label);
                dc.Pop();
            }
            return new DocumentPage(visual, PageSize, new Rect(PageSize), printable);
        }
    }
}
