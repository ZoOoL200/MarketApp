using ClosedXML.Excel;

namespace MarketApp.Infrastructure.OpeningImport;

/// <summary>
/// The opening-data Excel workbook (Phase 9): one template and one parser, so what the owner fills in is exactly what is read.
/// Arabic headers; data starts on row 2 of each sheet. Reference lists (branches, locations) come from the database.
/// </summary>
public static class OpeningWorkbook
{
    public const string Instructions = "تعليمات";
    public const string Categories = "التصنيفات";
    public const string Products = "المنتجات";
    public const string Prices = "الأسعار";
    public const string Stock = "المخزون الافتتاحي";

    public static readonly string[] CategoryHeaders = ["الاسم"];
    public static readonly string[] ProductHeaders = ["SKU", "الاسم", "التصنيف"];
    public static readonly string[] PriceHeaders = ["SKU", "رمز الفرع", "سعر الأساس USD", "الحد الأدنى للبيع USD"];
    public static readonly string[] StockHeaders = ["SKU", "رمز الموقع", "الكمية", "تكلفة الوحدة USD"];

    public sealed record Row(int Number, string[] Cells);

    public sealed record Parsed(
        IReadOnlyList<Row> Categories, IReadOnlyList<Row> Products, IReadOnlyList<Row> Prices, IReadOnlyList<Row> Stock,
        IReadOnlyList<string> Problems);

    public static byte[] BuildTemplate(IEnumerable<(string Code, string Name)> branches, IEnumerable<(string Code, string Name)> locations)
    {
        using var book = new XLWorkbook();
        var info = book.AddWorksheet(Instructions);
        info.RightToLeft = true;
        var lines = new List<string>
        {
            "ملف الأرصدة الافتتاحية — ود الاستاذ",
            "املأ الأوراق: التصنيفات، المنتجات، الأسعار، المخزون الافتتاحي. اترك صف العناوين (الصف 1) كما هو وابدأ من الصف 2.",
            "كل المبالغ بالدولار (USD). الكميات من جرد فعلي يوم التشغيل، لا من الدفتر القديم.",
            "SKU: رمز فريد لكل منتج بدون مسافات (يُحوَّل لحروف كبيرة). هو الذي يُطبع في الباركود.",
            "ورقة الأسعار: رمز الفرع من القائمة أدناه، أو ALL لتطبيق السعر على كل الفروع الفعالة. الحد الأدنى للبيع يجب ألا يقل عن سعر الأساس.",
            "ورقة المخزون: رمز الموقع من القائمة أدناه (المخزن المركزي أو موقع فرع). تكلفة الوحدة بالدولار مطلوبة لكل صف، ولا يُقبل صفر.",
            "لا يُكتب أي شيء في النظام من هذا الملف قبل التجربة الجافة وموافقتك على تقريرها.",
            "",
            "الفروع الموجودة في النظام:"
        };
        lines.AddRange(branches.Select(b => $"  {b.Code} — {b.Name}"));
        lines.Add("");
        lines.Add("مواقع المخزون الموجودة في النظام:");
        lines.AddRange(locations.Select(l => $"  {l.Code} — {l.Name}"));
        for (var i = 0; i < lines.Count; i++) info.Cell(i + 1, 1).Value = lines[i];
        info.Cell(1, 1).Style.Font.Bold = true;
        info.Column(1).Width = 110;

        Sheet(book, Categories, CategoryHeaders, [40]);
        Sheet(book, Products, ProductHeaders, [20, 45, 30]);
        Sheet(book, Prices, PriceHeaders, [20, 16, 20, 24]);
        Sheet(book, Stock, StockHeaders, [20, 18, 14, 20]);

        using var stream = new MemoryStream();
        book.SaveAs(stream);
        return stream.ToArray();
    }

    private static void Sheet(XLWorkbook book, string name, string[] headers, double[] widths)
    {
        var sheet = book.AddWorksheet(name);
        sheet.RightToLeft = true;
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = sheet.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightGray;
            sheet.Column(i + 1).Width = widths[i];
        }
        sheet.SheetView.FreezeRows(1);
    }

    public static Parsed Parse(Stream stream)
    {
        var problems = new List<string>();
        XLWorkbook book;
        try { book = new XLWorkbook(stream); }
        catch (Exception)
        {
            return new([], [], [], [], ["الملف ليس ملف Excel (xlsx) صالحاً."]);
        }
        using (book)
        {
            return new(
                Read(book, Categories, CategoryHeaders, problems), Read(book, Products, ProductHeaders, problems),
                Read(book, Prices, PriceHeaders, problems), Read(book, Stock, StockHeaders, problems), problems);
        }
    }

    private static IReadOnlyList<Row> Read(XLWorkbook book, string name, string[] headers, List<string> problems)
    {
        if (!book.TryGetWorksheet(name, out var sheet))
        {
            problems.Add($"الورقة «{name}» غير موجودة. استخدم القالب الأصلي.");
            return [];
        }
        for (var i = 0; i < headers.Length; i++)
        {
            if (!string.Equals(sheet.Cell(1, i + 1).GetString().Trim(), headers[i], StringComparison.Ordinal))
            {
                problems.Add($"الورقة «{name}»: عنوان العمود {i + 1} يجب أن يكون «{headers[i]}». استخدم القالب الأصلي.");
                return [];
            }
        }
        var rows = new List<Row>();
        var last = sheet.LastRowUsed()?.RowNumber() ?? 1;
        for (var r = 2; r <= last; r++)
        {
            var cells = new string[headers.Length];
            for (var c = 0; c < headers.Length; c++)
            {
                var cell = sheet.Cell(r, c + 1);
                cells[c] = cell.DataType == XLDataType.Number
                    ? cell.GetDouble().ToString("0.#########", System.Globalization.CultureInfo.InvariantCulture)
                    : cell.GetString().Trim();
            }
            if (cells.All(string.IsNullOrWhiteSpace)) continue;
            rows.Add(new(r, cells));
        }
        return rows;
    }
}
