using System.Data;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Domain.Entity.Main;
using MarketApp.Domain.Enums;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Infrastructure.Services;
public sealed class ProductReportService(AppDbContext db)
{
    private IQueryable<Branch> Branches(Guid actor, bool financial) => db.Branches.AsNoTracking()
        .Where(b => financial || db.UserBranchAssignments.Any(a => a.UserId == actor && a.BranchId == b.Id));
    private async Task<List<Guid>> Scope(Guid actor, bool financial, Guid? branch, CancellationToken ct)
    {
        if (branch == Guid.Empty) throw new RequestException(400, "معرّف الفرع غير صحيح.");
        var ids = await Branches(actor, financial).Where(b => branch == null || b.Id == branch).Select(b => b.Id).ToListAsync(ct);
        if (branch.HasValue && ids.Count == 0) throw new RequestException(financial ? 404 : 403, "الفرع غير متاح لهذا الحساب.");
        return ids;
    }
    public async Task<ProductReportOptions> OptionsAsync(Guid actor, bool financial, CancellationToken ct)
    {
        var branches = await Branches(actor, financial).OrderBy(x => x.Name).Select(x => new ReportChoice(x.Id, x.Name)).ToListAsync(ct);
        var ids = branches.Select(x => x.Id).ToArray();
        var categories = await db.Categories.AsNoTracking().Where(c => db.SalesInvoiceLines.Any(l => ids.Contains(l.SalesInvoice.BranchId) && l.Product.CategoryId == c.Id))
            .OrderBy(c => c.Name).Select(c => new ReportChoice(c.Id, c.Name)).ToListAsync(ct);
        var sellers = await db.Users.AsNoTracking().Where(u => db.SalesInvoices.Any(i => i.SoldByUserId == u.Id && ids.Contains(i.BranchId)))
            .OrderBy(u => u.FullName).Select(u => new ReportChoice(u.Id, u.FullName)).ToListAsync(ct);
        return new(financial, branches, categories) { Sellers = sellers };
    }
    public async Task<PagedResult<ReportProductChoice>> ProductsAsync(Guid actor, bool financial, Guid? branch, Guid? category, PageQuery page, CancellationToken ct)
    {
        if (category == Guid.Empty || page.PageNumber is < 1 or > 1000000 || page.PageSize is < 1 or > 100 || page.Search?.Length > 100)
            throw new RequestException(400, "خيارات البحث أو الصفحة غير صحيحة.");
        var ids = await Scope(actor, financial, branch, ct); var term = page.Search?.Trim().ToLowerInvariant();
        var q = db.Products.AsNoTracking().Where(p => (category == null || p.CategoryId == category) &&
            (string.IsNullOrEmpty(term) || p.Name.ToLower().Contains(term) || p.Sku.ToLower().Contains(term)) &&
            db.SalesInvoiceLines.Any(l => l.ProductId == p.Id && ids.Contains(l.SalesInvoice.BranchId)));
        var count = await q.CountAsync(ct);
        var items = await q.OrderBy(p => p.Name).ThenBy(p => p.Id).Skip((page.PageNumber - 1) * page.PageSize).Take(page.PageSize)
            .Select(p => new ReportProductChoice(p.Id, p.Name, p.Sku)).ToListAsync(ct);
        return new(items, count, page.PageNumber, page.PageSize);
    }
    private static void Validate(ProductReportQuery q)
    {
        if (q.FromUtc.Kind != DateTimeKind.Utc || q.ToUtc.Kind != DateTimeKind.Utc || q.FromUtc >= q.ToUtc || q.ToUtc - q.FromUtc > TimeSpan.FromDays(366)
            || q.FromUtc.Year < 2000 || q.ToUtc.Year > 2100)
            throw new RequestException(400, "استخدم UTC (Z) وفترة موجبة حتى 366 يوماً بين 2000 و2100. النهاية غير مشمولة.");
        if (q.GroupBy is not ("Product" or "Category" or "Branch" or "Seller" or "Payment") || q.SellerId == Guid.Empty || q.Payment is not (null or "Cash" or "Bankak" or "Mixed") || q.Period is not ("Day" or "Week" or "Month") ||
            q.ProductId == Guid.Empty || q.CategoryId == Guid.Empty || q.Search?.Length > 100 || q.PageNumber is < 1 or > 1000000 || q.PageSize is < 1 or > 100)
            throw new RequestException(400, "التجميع أو الفترة أو خيارات البحث غير صحيحة.");
    }
    private sealed class Aggregate
    {
        public decimal Sold, Returned, Restocked, Revenue, Refund, Baseline, DefectiveBaseline, Cost, Expenses;
        public int Missing;
        public void Add(decimal quantity, decimal sale, decimal baseline, decimal? cost, bool isReturn, bool restock)
        {
            if (!isReturn) { Sold += quantity; Revenue += quantity * sale; Baseline += quantity * baseline; }
            else { Returned += quantity; Refund += quantity * sale; if (restock) { Restocked += quantity; Baseline -= quantity * baseline; } else DefectiveBaseline += quantity * baseline; }
            // BR-SAL-10: a defective return keeps the owner's baseline and cost (B − C stays with the owner);
            // the branch margin reverses only S − B, because the manager pays B (BR-SAL-09).
            if (!isReturn || restock) { if (cost.HasValue) Cost += (isReturn ? -1 : 1) * quantity * cost.Value; else Missing++; }
        }
        public ProductReportTotals Totals() => new(Sold, Returned, Restocked, Revenue, Refund, Revenue - Refund, Baseline, Revenue - Refund - Baseline + DefectiveBaseline);
        public ProductReportFinancials Financials() => new(Missing == 0 ? Cost : null, Missing == 0 ? Baseline - Cost : null, Missing);
    }
    private sealed record Event(Guid ProductId, string ProductName, string Sku, Guid CategoryId, string CategoryName,
        Guid BranchId, string BranchName, Guid SellerId, string? SellerName, PaymentMethod Payment, DateTime At, decimal Quantity, decimal Sale, decimal Baseline, decimal? Cost, bool IsReturn, bool Restock);
    // D3 (approved 2026-12-11): days, weeks and months follow Sudan time; buckets are returned as UTC instants.
    private static readonly TimeZoneInfo Zone = MarketApp.Application.Services.SaleReceiptNumber.BranchZone;
    private static DateTime Bucket(DateTime at, string period)
    {
        var day = TimeZoneInfo.ConvertTimeFromUtc(at, Zone).Date;
        var local = period switch { "Week" => day.AddDays(-((int)day.DayOfWeek + 6) % 7), "Month" => new DateTime(day.Year, day.Month, 1), _ => day };
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Zone);
    }
    private static DateTime Next(DateTime d, string period)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(d, Zone);
        local = period switch { "Week" => local.AddDays(7), "Month" => local.AddMonths(1), _ => local.AddDays(1) };
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Zone);
    }
    private static readonly Dictionary<string, PaymentMethod> Payments = new() { ["Cash"] = PaymentMethod.Cash, ["Bankak"] = PaymentMethod.Bankak, ["Mixed"] = PaymentMethod.Mixed };
    private static string PaymentLabel(PaymentMethod p) => p switch { PaymentMethod.Cash => "نقداً", PaymentMethod.Bankak => "بنكك", _ => "مختلط" };
    private static Guid PaymentKey(PaymentMethod p) => new((int)p, 0, 0, new byte[8]);
    public async Task<ProductReportDto> ReportAsync(Guid actor, bool financial, ProductReportQuery q, CancellationToken ct)
    {
        Validate(q);
        await using var snapshot = await db.Database.BeginTransactionAsync(db.Database.IsNpgsql() ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct);
        var branches = await Scope(actor, financial, q.BranchId, ct);
        var term = q.Search?.Trim().ToLowerInvariant();
        bool filtered = q.ProductId.HasValue || q.CategoryId.HasValue || !string.IsNullOrEmpty(term) || q.SellerId.HasValue || q.Payment is not null;
        PaymentMethod? payment = q.Payment is null ? null : Payments[q.Payment];
        var total = new Aggregate();
        var groups = new Dictionary<Guid, (string Name, string? Sku, Aggregate Values)>();
        var periods = new SortedDictionary<DateTime, Aggregate>();
        for (var at = Bucket(q.FromUtc, q.Period); at < q.ToUtc; at = Next(at, q.Period)) periods[at] = new();
        void Add(Event e)
        {
            var id = q.GroupBy switch { "Category" => e.CategoryId, "Branch" => e.BranchId, "Seller" => e.SellerId, "Payment" => PaymentKey(e.Payment), _ => e.ProductId };
            if (!groups.TryGetValue(id, out var group))
            {
                if (groups.Count >= 50000) throw new RequestException(409, "التقرير يتجاوز 50000 مجموعة. ضيّق النطاق؛ لم تُعرض نتيجة مبتورة.");
                group = (q.GroupBy switch { "Category" => e.CategoryName, "Branch" => e.BranchName, "Seller" => e.SellerName ?? "مستخدم غير معروف", "Payment" => PaymentLabel(e.Payment), _ => e.ProductName }, q.GroupBy == "Product" ? e.Sku : null, new Aggregate());
                groups[id] = group;
            }
            foreach (var target in new[] { total, group.Values, periods[Bucket(e.At, q.Period)] })
                target.Add(e.Quantity, e.Sale, e.Baseline, e.Cost, e.IsReturn, e.Restock);
        }
        // Current product/category names classify historical activity; money always uses sale-time snapshots.
        var sales = db.SalesInvoiceLines.AsNoTracking().Where(l => branches.Contains(l.SalesInvoice.BranchId) &&
            l.SalesInvoice.SoldAtUtc >= q.FromUtc && l.SalesInvoice.SoldAtUtc < q.ToUtc &&
            (q.ProductId == null || l.ProductId == q.ProductId) && (q.CategoryId == null || l.Product.CategoryId == q.CategoryId) &&
            (string.IsNullOrEmpty(term) || l.Product.Name.ToLower().Contains(term) || l.Product.Sku.ToLower().Contains(term)) &&
            (q.SellerId == null || l.SalesInvoice.SoldByUserId == q.SellerId) && (payment == null || l.SalesInvoice.PaymentMethod == payment));
        await foreach (var e in sales.Select(l => new Event(l.ProductId, l.Product.Name, l.Product.Sku, l.Product.CategoryId, l.Product.Category.Name,
            l.SalesInvoice.BranchId, l.SalesInvoice.Branch.Name, l.SalesInvoice.SoldByUserId, db.Users.Where(u => u.Id == l.SalesInvoice.SoldByUserId).Select(u => u.FullName).FirstOrDefault(),
            l.SalesInvoice.PaymentMethod, l.SalesInvoice.SoldAtUtc, l.Quantity, l.SellingUnitPrice,
            l.BaselineUnitPriceSnapshot, financial ? l.UnitCostUsdSnapshot * l.SdgPerUsdSnapshot : null, false, false)).AsAsyncEnumerable().WithCancellation(ct)) Add(e);
        var returns = db.SalesReturnLines.AsNoTracking().Where(l => branches.Contains(l.SalesReturn.BranchId) &&
            l.SalesReturn.CreatedAtUtc >= q.FromUtc && l.SalesReturn.CreatedAtUtc < q.ToUtc &&
            (q.ProductId == null || l.SalesInvoiceLine.ProductId == q.ProductId) && (q.CategoryId == null || l.SalesInvoiceLine.Product.CategoryId == q.CategoryId) &&
            (string.IsNullOrEmpty(term) || l.SalesInvoiceLine.Product.Name.ToLower().Contains(term) || l.SalesInvoiceLine.Product.Sku.ToLower().Contains(term)) &&
            (q.SellerId == null || l.SalesReturn.SalesInvoice.SoldByUserId == q.SellerId) && (payment == null || l.SalesReturn.SalesInvoice.PaymentMethod == payment));
        await foreach (var e in returns.Select(l => new Event(l.SalesInvoiceLine.ProductId, l.SalesInvoiceLine.Product.Name, l.SalesInvoiceLine.Product.Sku,
            l.SalesInvoiceLine.Product.CategoryId, l.SalesInvoiceLine.Product.Category.Name, l.SalesReturn.BranchId, l.SalesReturn.Branch.Name,
            l.SalesReturn.SalesInvoice.SoldByUserId, db.Users.Where(u => u.Id == l.SalesReturn.SalesInvoice.SoldByUserId).Select(u => u.FullName).FirstOrDefault(), l.SalesReturn.SalesInvoice.PaymentMethod, l.SalesReturn.CreatedAtUtc,
            l.Quantity, l.SalesInvoiceLine.SellingUnitPrice, l.SalesInvoiceLine.BaselineUnitPriceSnapshot, financial ? l.SalesInvoiceLine.UnitCostUsdSnapshot * l.SalesInvoiceLine.SdgPerUsdSnapshot : null, true, l.Restock))
            .AsAsyncEnumerable().WithCancellation(ct)) Add(e);
        if (!filtered)
        {
            await foreach (var e in db.BranchExpenses.AsNoTracking().Where(e => branches.Contains(e.BranchId) && e.VoidedAtUtc == null && e.OccurredAtUtc >= q.FromUtc && e.OccurredAtUtc < q.ToUtc)
                .Select(e => new { e.Amount, e.OccurredAtUtc, e.BranchId, e.Branch.Name }).AsAsyncEnumerable().WithCancellation(ct))
            {
                total.Expenses += e.Amount; periods[Bucket(e.OccurredAtUtc, q.Period)].Expenses += e.Amount;
                if (q.GroupBy == "Branch")
                {
                    if (!groups.ContainsKey(e.BranchId))
                    {
                        if (groups.Count >= 50000) throw new RequestException(409, "التقرير يتجاوز 50000 مجموعة. ضيّق النطاق؛ لم تُعرض نتيجة مبتورة.");
                        groups[e.BranchId] = (e.Name, null, new Aggregate());
                    }
                    groups[e.BranchId].Values.Expenses += e.Amount;
                }
            }
        }
        var rows = groups.OrderBy(x => x.Value.Name, StringComparer.Ordinal).ThenBy(x => x.Key).Skip((q.PageNumber - 1) * q.PageSize).Take(q.PageSize)
            .Select(x => new ProductReportRow(x.Key, x.Value.Name, x.Value.Sku, x.Value.Values.Totals(), q.GroupBy == "Branch" && !filtered ? x.Value.Values.Expenses : null,
                q.GroupBy == "Branch" && !filtered ? x.Value.Values.Totals().BranchGrossProfitSdg - x.Value.Values.Expenses : null,
                financial ? x.Value.Values.Financials() : null)).ToList();
        var timeline = periods.Select(x => new ProductReportPeriod(x.Key < q.FromUtc ? q.FromUtc : x.Key, Next(x.Key, q.Period) > q.ToUtc ? q.ToUtc : Next(x.Key, q.Period),
            x.Value.Totals(), filtered ? null : x.Value.Expenses, filtered ? null : x.Value.Totals().BranchGrossProfitSdg - x.Value.Expenses,
            financial ? x.Value.Financials() : null)).ToList();
        return new(q.FromUtc, q.ToUtc, DateTime.UtcNow, q.GroupBy, q.Period, total.Totals(), filtered, filtered ? null : total.Expenses,
            filtered ? null : total.Totals().BranchGrossProfitSdg - total.Expenses, rows, groups.Count, q.PageNumber, q.PageSize, timeline, financial ? total.Financials() : null);
    }
}
