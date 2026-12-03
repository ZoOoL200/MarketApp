using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using MarketApp.Application.DTOs.Sales;

namespace MarketApp.Cashier;

internal sealed record ReceiptLine(string Name, string Sku, decimal Quantity, decimal Price, decimal Total);

internal sealed record CashReceipt(string Number, string Branch, string Seller, DateTime SoldAtUtc,
    decimal Total, IReadOnlyList<ReceiptLine> Lines, bool Provisional)
{
    public string? OriginalReference { get; init; }

    public static CashReceipt Posted(SaleDto sale, string branch, string seller) =>
        new(sale.Number, branch, seller, sale.SoldAtUtc, sale.Total,
            sale.Lines.GroupBy(l => new { l.ProductId, l.ProductName, l.Sku, l.SellingUnitPrice })
                .Select(g => new ReceiptLine(g.Key.ProductName, g.Key.Sku, g.Sum(l => l.Quantity),
                    g.Key.SellingUnitPrice, g.Sum(l => l.Total))).ToList(), false)
        { OriginalReference = sale.IsOffline && sale.Notes?.StartsWith("مرجع الإيصال المؤقت L-", StringComparison.Ordinal) == true ? sale.Notes : null };

    public bool Print()
    {
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true) return false;
        var area = dialog.PrintQueue.GetPrintCapabilities(dialog.PrintTicket).PageImageableArea;
        double width = dialog.PrintableAreaWidth, height = dialog.PrintableAreaHeight;
        if (width <= 0 || height <= 0) throw new InvalidOperationException("تعذر تحديد مقاس الورق.");
        var paper = new FlowDocument
        {
            FlowDirection = FlowDirection.RightToLeft,
            FontFamily = new FontFamily("Segoe UI"), FontSize = 13,
            Foreground = Brushes.Black, Background = Brushes.White,
            PageWidth = width, PageHeight = height, ColumnWidth = width,
            PagePadding = new Thickness((area?.OriginWidth ?? 0) + 8, (area?.OriginHeight ?? 0) + 8,
                Math.Max(0, width - (area?.OriginWidth ?? 0) - (area?.ExtentWidth ?? width)) + 8,
                Math.Max(0, height - (area?.OriginHeight ?? 0) - (area?.ExtentHeight ?? height)) + 8)
        };
        void Add(string text, bool bold = false, bool latin = false, double top = 0)
        {
            paper.Blocks.Add(new Paragraph(new Run(text))
            {
                TextAlignment = TextAlignment.Right, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                FlowDirection = latin ? FlowDirection.LeftToRight : FlowDirection.RightToLeft,
                Margin = new Thickness(0, top, 0, 2)
            });
        }
        Add(Provisional ? "ماركت · إيصال مؤقت بانتظار المزامنة" : "ماركت · إيصال بيع", true);
        Add(Number, latin: true);
        if (OriginalReference != null) Add(OriginalReference);
        Add($"الفرع: {Branch}"); Add($"البائع: {Seller}");
        var local = TimeZoneInfo.ConvertTimeFromUtc(SoldAtUtc, TimeZoneInfo.FindSystemTimeZoneById("Sudan Standard Time"));
        Add($"وقت السودان: {local:yyyy-MM-dd HH:mm}");
        foreach (var line in Lines)
        {
            Add(line.Name, true, top: 6); Add(line.Sku, latin: true);
            Add($"{line.Quantity:0.###} × {line.Price:#,0.00##} = {line.Total:#,0.00##} ج.س");
        }
        Add($"الإجمالي: {Total:#,0.00##} ج.س", true, top: 8);
        var paginator = ((IDocumentPaginatorSource)paper).DocumentPaginator;
        paginator.PageSize = new Size(width, height);
        dialog.PrintDocument(paginator, $"MarketApp {Number}");
        return true;
    }
}
