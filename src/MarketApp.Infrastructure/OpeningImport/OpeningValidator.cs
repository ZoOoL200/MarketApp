using System.Globalization;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Infrastructure.OpeningImport;

public sealed record OpeningIssue(string Sheet, int Row, bool IsError, string Message);

public sealed record OpeningSummary(
    int NewCategories, int ExistingCategories, int NewProducts, int ExistingProducts, int PriceRows, int StockRows,
    IReadOnlyList<OpeningLocationValue> StockByLocation);

public sealed record OpeningLocationValue(string LocationCode, int Lines, decimal Quantity, decimal ValueUsd);

public sealed record OpeningReport(bool CanApply, int Errors, int Warnings, OpeningSummary Summary, IReadOnlyList<OpeningIssue> Issues);

/// <summary>Read-only dry run: checks the workbook against the data already in the system and writes nothing.</summary>
public sealed class OpeningValidator(AppDbContext db)
{
    private const int MaxIssues = 500;

    public async Task<OpeningReport> ValidateAsync(Stream file, CancellationToken ct)
    {
        var parsed = OpeningWorkbook.Parse(file);
        var issues = new List<OpeningIssue>();
        void Error(string sheet, int row, string message) => issues.Add(new(sheet, row, true, message));
        void Warn(string sheet, int row, string message) => issues.Add(new(sheet, row, false, message));
        foreach (var problem in parsed.Problems) Error("الملف", 0, problem);
        if (parsed.Problems.Count > 0) return Finish(issues, new(0, 0, 0, 0, 0, 0, []));

        var existingCategories = (await db.Categories.AsNoTracking().Select(c => c.Name).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existingSkus = (await db.Products.AsNoTracking().Select(p => p.Sku).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        var branches = await db.Branches.AsNoTracking().Where(b => b.IsActive).Select(b => new { b.Id, b.Code }).ToListAsync(ct);
        var branchByCode = branches.ToDictionary(b => b.Code.ToUpperInvariant(), b => b.Id);
        var locations = await db.InventoryLocations.AsNoTracking().Where(l => l.IsActive)
            .Select(l => new { l.Code, l.BranchId }).ToListAsync(ct);
        var locationByCode = locations.ToDictionary(l => l.Code.ToUpperInvariant(), l => l.BranchId);
        var existingPrices = (await db.BranchProductPrices.AsNoTracking().Select(p => new { p.BranchId, p.Product.Sku }).ToListAsync(ct))
            .Select(p => (p.BranchId, p.Sku)).ToHashSet();

        // Categories
        var sheetCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var newCategories = 0; var oldCategories = 0;
        foreach (var row in parsed.Categories)
        {
            var name = row.Cells[0];
            if (name.Length == 0) { Error(OpeningWorkbook.Categories, row.Number, "اسم التصنيف فارغ."); continue; }
            if (name.Length > 100) { Error(OpeningWorkbook.Categories, row.Number, "اسم التصنيف أطول من 100 حرف."); continue; }
            if (!sheetCategories.Add(name)) { Error(OpeningWorkbook.Categories, row.Number, $"التصنيف «{name}» مكرر في الورقة."); continue; }
            if (existingCategories.Contains(name)) { oldCategories++; Warn(OpeningWorkbook.Categories, row.Number, $"التصنيف «{name}» موجود في النظام ولن يُنشأ مرة أخرى."); }
            else newCategories++;
        }

        // Products
        var sheetSkus = new HashSet<string>(StringComparer.Ordinal);
        var newProducts = 0; var oldProducts = 0;
        foreach (var row in parsed.Products)
        {
            var sku = row.Cells[0].ToUpperInvariant();
            var ok = true;
            if (sku.Length == 0 || sku.Length > 64 || sku.Any(char.IsWhiteSpace)) { Error(OpeningWorkbook.Products, row.Number, "SKU مطلوب، بدون مسافات، وحتى 64 حرفاً."); ok = false; }
            if (row.Cells[1].Length == 0 || row.Cells[1].Length > 200) { Error(OpeningWorkbook.Products, row.Number, "اسم المنتج مطلوب وحتى 200 حرف."); ok = false; }
            var category = row.Cells[2];
            if (category.Length == 0) { Error(OpeningWorkbook.Products, row.Number, "التصنيف مطلوب."); ok = false; }
            else if (!sheetCategories.Contains(category) && !existingCategories.Contains(category))
            { Error(OpeningWorkbook.Products, row.Number, $"التصنيف «{category}» غير موجود في ورقة التصنيفات ولا في النظام."); ok = false; }
            if (!ok) continue;
            if (!sheetSkus.Add(sku)) { Error(OpeningWorkbook.Products, row.Number, $"SKU «{sku}» مكرر في الورقة."); continue; }
            if (existingSkus.Contains(sku)) { oldProducts++; Warn(OpeningWorkbook.Products, row.Number, $"SKU «{sku}» موجود في النظام ولن يُنشأ مرة أخرى."); }
            else newProducts++;
        }
        bool KnownSku(string sku) => sheetSkus.Contains(sku) || existingSkus.Contains(sku);

        // Stock first: prices are checked against its costs.
        var stockKeys = new HashSet<(string, string)>();
        var costByBranchSku = new Dictionary<(Guid, string), decimal>();
        var perLocation = new Dictionary<string, (int Lines, decimal Qty, decimal Value)>();
        var stockRows = 0;
        foreach (var row in parsed.Stock)
        {
            var sku = row.Cells[0].ToUpperInvariant(); var code = row.Cells[1].ToUpperInvariant();
            var ok = true;
            if (!KnownSku(sku)) { Error(OpeningWorkbook.Stock, row.Number, $"SKU «{sku}» غير موجود في ورقة المنتجات ولا في النظام."); ok = false; }
            if (!locationByCode.TryGetValue(code, out var branchId)) { Error(OpeningWorkbook.Stock, row.Number, $"موقع المخزون «{row.Cells[1]}» غير موجود أو غير فعّال."); ok = false; }
            if (!TryNumber(row.Cells[2], out var quantity) || quantity <= 0 || decimal.Round(quantity, 3) != quantity)
            { Error(OpeningWorkbook.Stock, row.Number, "الكمية يجب أن تكون رقماً أكبر من صفر (حتى 3 خانات عشرية)."); ok = false; }
            if (!TryNumber(row.Cells[3], out var cost) || cost <= 0 || decimal.Round(cost, 6) != cost)
            { Error(OpeningWorkbook.Stock, row.Number, "تكلفة الوحدة بالدولار مطلوبة ويجب أن تكون أكبر من صفر."); ok = false; }
            if (!ok) continue;
            if (!stockKeys.Add((sku, code))) { Error(OpeningWorkbook.Stock, row.Number, $"السطر ({sku}، {code}) مكرر في الورقة."); continue; }
            stockRows++;
            var t = perLocation.GetValueOrDefault(code);
            perLocation[code] = (t.Lines + 1, t.Qty + quantity, t.Value + quantity * cost);
            if (branchId is { } b) costByBranchSku[(b, sku)] = cost;
        }

        // Prices
        var priceKeys = new HashSet<(string, Guid)>();
        var priceRows = 0;
        var pricedBranchSkus = new HashSet<(Guid, string)>();
        foreach (var row in parsed.Prices)
        {
            var sku = row.Cells[0].ToUpperInvariant(); var code = row.Cells[1].ToUpperInvariant();
            var ok = true;
            if (!KnownSku(sku)) { Error(OpeningWorkbook.Prices, row.Number, $"SKU «{sku}» غير موجود في ورقة المنتجات ولا في النظام."); ok = false; }
            var targets = code == "ALL" ? branches.Select(b => b.Id).ToList()
                : branchByCode.TryGetValue(code, out var id) ? [id] : [];
            if (targets.Count == 0) { Error(OpeningWorkbook.Prices, row.Number, $"رمز الفرع «{row.Cells[1]}» غير موجود أو غير فعّال (استخدم ALL لكل الفروع)."); ok = false; }
            if (!TryNumber(row.Cells[2], out var baseline) || baseline <= 0) { Error(OpeningWorkbook.Prices, row.Number, "سعر الأساس USD مطلوب وأكبر من صفر."); ok = false; }
            if (!TryNumber(row.Cells[3], out var minimum) || minimum <= 0) { Error(OpeningWorkbook.Prices, row.Number, "الحد الأدنى للبيع USD مطلوب وأكبر من صفر."); ok = false; }
            else if (ok && minimum < baseline) { Error(OpeningWorkbook.Prices, row.Number, "الحد الأدنى للبيع لا يجوز أن يقل عن سعر الأساس."); ok = false; }
            if (!ok) continue;
            foreach (var branch in targets)
            {
                if (!priceKeys.Add((sku, branch))) { Error(OpeningWorkbook.Prices, row.Number, $"السعر للمنتج «{sku}» والفرع «{row.Cells[1]}» مكرر (قد يتداخل مع ALL)."); break; }
                priceRows++;
                pricedBranchSkus.Add((branch, sku));
                if (existingPrices.Contains((branch, sku))) Warn(OpeningWorkbook.Prices, row.Number, $"للمنتج «{sku}» سعر موجود في النظام لهذا الفرع ولن يُستبدل.");
                if (costByBranchSku.TryGetValue((branch, sku), out var known) && baseline < known)
                    Warn(OpeningWorkbook.Prices, row.Number, $"سعر الأساس ({baseline}) أقل من تكلفة المخزون ({known}) للمنتج «{sku}»: هامش المالك سالب.");
            }
        }

        // Branch stock that nobody can sell yet.
        foreach (var row in parsed.Stock)
        {
            var sku = row.Cells[0].ToUpperInvariant();
            if (locationByCode.TryGetValue(row.Cells[1].ToUpperInvariant(), out var branch) && branch is { } id
                && !pricedBranchSkus.Contains((id, sku)) && !existingPrices.Contains((id, sku)))
                Warn(OpeningWorkbook.Stock, row.Number, $"المنتج «{sku}» له مخزون في فرع بلا سعر: لن يستطيع الكاشير بيعه.");
        }

        var summary = new OpeningSummary(newCategories, oldCategories, newProducts, oldProducts, priceRows, stockRows,
            perLocation.OrderBy(p => p.Key).Select(p => new OpeningLocationValue(p.Key, p.Value.Lines, p.Value.Qty, decimal.Round(p.Value.Value, 2))).ToList());
        return Finish(issues, summary);
    }

    private static OpeningReport Finish(List<OpeningIssue> issues, OpeningSummary summary)
    {
        var errors = issues.Count(i => i.IsError); var warnings = issues.Count - errors;
        var shown = issues.OrderByDescending(i => i.IsError).ThenBy(i => i.Sheet).ThenBy(i => i.Row).Take(MaxIssues).ToList();
        return new(errors == 0, errors, warnings, summary, shown);
    }

    private static bool TryNumber(string text, out decimal value)
        => decimal.TryParse(text.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out value);
}
