using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MarketApp.Cashier.Core;
using MarketApp.Cashier.Core.Device;
using MarketApp.Cashier.Core.Sales;
using MarketApp.Cashier.Core.ViewModels;

namespace MarketApp.Cashier.Printing;

/// <summary>
/// Prints the 80mm receipt (72mm printable) through the Windows driver of the receipt printer, so Arabic shapes
/// correctly (ESC/POS code pages do not). The printer is the one named in %LocalAppData%\MarketApp\Cashier\printer.txt,
/// otherwise the Windows default printer. No dialog: one tap prints.
/// </summary>
public sealed class ReceiptPrinter : IReceiptPrinter
{
    private const double PaperWidth = 72 / 25.4 * 96; // 72mm printable area of 80mm paper, in WPF units
    private static readonly string SettingFile = Path.Combine(DeviceStore.DefaultRoot, "printer.txt");

    public string PrinterName => Queue()?.Name ?? "لا توجد طابعة";
    public bool IsReady => Queue() is { IsOffline: false, IsInError: false };

    private static PrintQueue? Queue()
    {
        try
        {
            var server = new LocalPrintServer();
            string? name = File.Exists(SettingFile) ? File.ReadAllText(SettingFile).Trim() : null;
            if (!string.IsNullOrEmpty(name))
                foreach (var q in server.GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections]))
                    if (string.Equals(q.Name, name, StringComparison.OrdinalIgnoreCase)) return q;
            return LocalPrintServer.GetDefaultPrintQueue();
        }
        catch (Exception e) when (e is PrintQueueException or PrintSystemException or IOException or UnauthorizedAccessException) { return null; }
    }

    public bool TryPrint(CashReceipt receipt, out string? error)
    {
        error = null;
        try
        {
            var queue = Queue();
            if (queue is null) { error = "لا توجد طابعة معرّفة على الجهاز"; return false; }
            var dialog = new PrintDialog { PrintQueue = queue };
            double width = dialog.PrintableAreaWidth is > 0 and < 600 ? dialog.PrintableAreaWidth : PaperWidth;
            double height = dialog.PrintableAreaHeight > 0 ? dialog.PrintableAreaHeight : 1122;
            var document = Build(receipt, width, height);
            var paginator = ((IDocumentPaginatorSource)document).DocumentPaginator;
            paginator.PageSize = new Size(width, height);
            dialog.PrintDocument(paginator, $"MarketApp {receipt.Number}");
            return true;
        }
        catch (Exception e) when (e is PrintQueueException or PrintSystemException or InvalidOperationException or IOException)
        {
            error = e.Message;
            return false;
        }
    }

    /// <summary>The receipt layout, same content as the on-screen preview.</summary>
    public static FlowDocument Build(CashReceipt receipt, double width, double height)
    {
        var p = new ReceiptPreview(receipt);
        var doc = new FlowDocument
        {
            FlowDirection = FlowDirection.RightToLeft, FontFamily = new FontFamily(new Uri("pack://application:,,,/"), "./Fonts/#Noto Sans Arabic"),
            FontSize = 12, Foreground = Brushes.Black, Background = Brushes.White,
            PageWidth = width, PageHeight = height, ColumnWidth = width, PagePadding = new Thickness(6, 4, 6, 8)
        };
        Paragraph Center(string text, double size = 12, bool bold = false) =>
            new(new Run(text)) { TextAlignment = TextAlignment.Center, FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, Margin = new Thickness(0, 0, 0, 2) };
        void Rule() => doc.Blocks.Add(new BlockUIContainer(new Border { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0, 1), Margin = new Thickness(0, 4, 0, 4) }));
        Block Row(string right, string left, bool bold = false)
        {
            var grid = new Grid { FlowDirection = FlowDirection.RightToLeft };
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var r = new TextBlock { Text = right, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
            var l = new TextBlock { Text = left, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, Margin = new Thickness(6, 0, 0, 0) };
            Grid.SetColumn(l, 1);
            grid.Children.Add(r); grid.Children.Add(l);
            return new BlockUIContainer(grid) { Margin = new Thickness(0, 1, 0, 1) };
        }

        try
        {
            var logo = new BitmapImage(new Uri("pack://application:,,,/Assets/logo-mark.png"));
            doc.Blocks.Add(new BlockUIContainer(new Image { Source = logo, Height = 40, HorizontalAlignment = HorizontalAlignment.Center }));
        }
        catch (IOException) { }
        doc.Blocks.Add(Center("ود الاستاذ", 15, true));
        doc.Blocks.Add(Center(p.Branch, 11));
        if (p.Title.Length > 0) doc.Blocks.Add(Center(p.Title, 11, true));
        Rule();
        if (p.Number.Length <= 16) doc.Blocks.Add(Row(p.NumberLabel, p.Number));
        else { doc.Blocks.Add(Row(p.NumberLabel, "")); doc.Blocks.Add(Center(p.Number, 10)); }
        if (p.Original is not null)
        {
            if (p.Original.Length <= 16) doc.Blocks.Add(Row("المرجع", p.Original));
            else { doc.Blocks.Add(Row("المرجع المؤقت", "")); doc.Blocks.Add(Center(p.Original, 10)); }
        }
        if (p.ReturnOf is not null)
        {
            if (p.ReturnOf.Length <= 16) doc.Blocks.Add(Row("الفاتورة الأصلية", p.ReturnOf));
            else { doc.Blocks.Add(Row("الفاتورة الأصلية", "")); doc.Blocks.Add(Center(p.ReturnOf, 10)); }
        }
        doc.Blocks.Add(Row("التاريخ", p.When));
        if (!string.IsNullOrEmpty(p.Seller)) doc.Blocks.Add(Row(p.SellerLabel, p.Seller));
        Rule();
        foreach (var line in p.Lines)
        {
            doc.Blocks.Add(new Paragraph(new Run(line.Name)) { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 3, 0, 0) });
            doc.Blocks.Add(Row(line.QuantityPrice, line.Total));
        }
        Rule();
        doc.Blocks.Add(Row(p.TotalLabel, p.Total, bold: true));
        if (p.Method.Length > 0) doc.Blocks.Add(Row(p.MethodLabel, p.Method));
        if (p.Split is not null) doc.Blocks.Add(Center(p.Split, 11));
        if (p.Reference is not null) doc.Blocks.Add(Center(p.Reference, 11));
        if (!string.IsNullOrEmpty(p.Note)) doc.Blocks.Add(Center(p.Note, 11));
        Rule();
        doc.Blocks.Add(Center("شكراً لزيارتكم", 11));
        return doc;
    }
}
