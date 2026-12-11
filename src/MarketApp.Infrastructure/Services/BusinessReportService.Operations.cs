using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Application.Services;
using MarketApp.Domain.Enums;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Infrastructure.Services;

// Reports catalog batch 2: R-05, R-08, R-09, R-10, R-11, R-12, R-14. Read-only; uses only approved rules.
public sealed partial class BusinessReportService
{
    private static string Month(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), SaleReceiptNumber.BranchZone).ToString("yyyy-MM");
    public static string ExpenseCategory(string c) => c switch { "Rent" => "إيجار", "Salary" => "رواتب", "Other" => "مصروفات عامة", _ => c };
    private static DateTime Utc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);

    // R-05. Branch margin follows the product report: a return reverses S − B whatever its condition. The owner margin
    // (finance only) is (baseline USD − cost USD) × the sale's rate, reversed only for restocked returns (AccountingQueries).
    public async Task<ProductProfitDto> ProductProfitAsync(Guid actor, bool financial, Guid? branchId, Guid? categoryId, DateTime from, DateTime to, int top, CancellationToken ct)
    {
        Period(from, to);
        if (top is < 5 or > 100) throw new RequestException(400, "عدد الأصناف بين 5 و100.");
        var ids = (await Scope(actor, financial, branchId, ct)).Select(b => b.Id).ToList();
        var sales = await db.SalesInvoiceLines.AsNoTracking().Where(l => ids.Contains(l.SalesInvoice.BranchId) && l.SalesInvoice.SoldAtUtc >= from && l.SalesInvoice.SoldAtUtc < to
                && (categoryId == null || l.Product.CategoryId == categoryId))
            .Select(l => new { l.ProductId, l.Quantity, l.SellingUnitPrice, l.BaselineUnitPriceSnapshot, l.BaselineUsdSnapshot, l.UnitCostUsdSnapshot, l.SdgPerUsdSnapshot }).ToListAsync(ct);
        var returns = await db.SalesReturnLines.AsNoTracking().Where(r => ids.Contains(r.SalesReturn.BranchId) && r.SalesReturn.CreatedAtUtc >= from && r.SalesReturn.CreatedAtUtc < to
                && (categoryId == null || r.SalesInvoiceLine.Product.CategoryId == categoryId))
            .Select(r => new { r.SalesInvoiceLine.ProductId, r.Quantity, r.Restock, r.SalesInvoiceLine.SellingUnitPrice, r.SalesInvoiceLine.BaselineUnitPriceSnapshot,
                r.SalesInvoiceLine.BaselineUsdSnapshot, r.SalesInvoiceLine.UnitCostUsdSnapshot, r.SalesInvoiceLine.SdgPerUsdSnapshot }).ToListAsync(ct);
        static decimal? Owner(decimal q, decimal? b, decimal? c, decimal? rate) => b.HasValue && c.HasValue && rate.HasValue ? q * (b.Value - c.Value) * rate.Value : null;
        var productIds = sales.Select(s => s.ProductId).Concat(returns.Select(r => r.ProductId)).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).Select(p => new { p.Id, p.Name, p.Sku, Category = p.Category.Name }).ToDictionaryAsync(p => p.Id, ct);
        var rows = productIds.Where(products.ContainsKey).Select(id =>
        {
            var s = sales.Where(x => x.ProductId == id).ToList(); var r = returns.Where(x => x.ProductId == id).ToList();
            decimal sold = s.Sum(x => x.Quantity), back = r.Sum(x => x.Quantity);
            decimal revenue = s.Sum(x => x.Quantity * x.SellingUnitPrice), refund = r.Sum(x => x.Quantity * x.SellingUnitPrice);
            decimal baseline = s.Sum(x => x.Quantity * x.BaselineUnitPriceSnapshot), baseBack = r.Sum(x => x.Quantity * x.BaselineUnitPriceSnapshot);
            var margin = Round(revenue - refund - (baseline - baseBack));
            decimal? owner = null;
            if (financial)
            {
                var parts = s.Select(x => Owner(x.Quantity, x.BaselineUsdSnapshot, x.UnitCostUsdSnapshot, x.SdgPerUsdSnapshot))
                    .Concat(r.Where(x => x.Restock).Select(x => -Owner(x.Quantity, x.BaselineUsdSnapshot, x.UnitCostUsdSnapshot, x.SdgPerUsdSnapshot))).ToList();
                owner = parts.All(p => p.HasValue) ? Round(parts.Sum(p => p!.Value)) : null;
            }
            var p = products[id];
            return new ProductProfitRow(id, p.Name, p.Sku, p.Category, sold, back, revenue - refund, margin,
                sold > 0 ? Round(revenue / sold) : 0, sold > 0 ? Round(baseline / sold) : 0, revenue - refund > 0 ? decimal.Round(margin / (revenue - refund) * 100, 1) : 0, owner);
        }).ToList();
        var ranked = rows.OrderByDescending(r => r.BranchMarginSdg).ThenBy(r => r.ProductName, StringComparer.Ordinal).ToList();
        var bottom = ranked.AsEnumerable().Reverse().Take(top).Where(r => !ranked.Take(top).Contains(r)).ToList();
        return new(from, to, DateTime.UtcNow, financial, rows.Count, ranked.Take(top).ToList(), bottom);
    }

    // R-08. "Sells in" names the branch that sold most of the product over the same window, as a transfer hint.
    public async Task<DeadStockDto> DeadStockAsync(Guid actor, bool financial, Guid? branchId, int days, int page, int pageSize, CancellationToken ct)
    {
        if (days is not (30 or 60 or 90 or 180) || page < 1 || pageSize is < 1 or > 200) throw new RequestException(400, "خيارات التقرير غير صحيحة.");
        var branches = await Scope(actor, financial, branchId, ct);
        var ids = branches.Select(b => b.Id).ToList();
        var since = DateTime.UtcNow.AddDays(-days);
        var stock = (await db.StockBalances.AsNoTracking().Where(b => b.Quantity > 0 && b.InventoryLocation.BranchId != null && ids.Contains(b.InventoryLocation.BranchId!.Value))
                .Select(b => new { b.ProductId, BranchId = b.InventoryLocation.BranchId!.Value, b.Quantity, b.AverageUnitCostUsd }).ToListAsync(ct))
            .GroupBy(b => (b.ProductId, b.BranchId))
            .Select(g => new { g.Key.ProductId, g.Key.BranchId, Quantity = g.Sum(x => x.Quantity), Usd = g.All(x => x.AverageUnitCostUsd.HasValue) ? g.Sum(x => x.Quantity * x.AverageUnitCostUsd!.Value) : (decimal?)null }).ToList();
        var productIds = stock.Select(s => s.ProductId).Distinct().ToList();
        var lastSale = (await db.SalesInvoiceLines.AsNoTracking().Where(l => productIds.Contains(l.ProductId))
                .Select(l => new { l.ProductId, l.SalesInvoice.BranchId, l.SalesInvoice.SoldAtUtc, l.Quantity }).ToListAsync(ct));
        var last = lastSale.GroupBy(l => (l.ProductId, l.BranchId)).ToDictionary(g => g.Key, g => Utc(g.Max(x => x.SoldAtUtc)));
        var allNames = await db.Branches.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var seller = lastSale.Where(l => l.SoldAtUtc >= since).GroupBy(l => l.ProductId)
            .ToDictionary(g => g.Key, g => g.GroupBy(x => x.BranchId).Select(b => (Branch: b.Key, Qty: b.Sum(x => x.Quantity))).OrderByDescending(x => x.Qty).ToList());
        var products = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).Select(p => new { p.Id, p.Name, p.Sku }).ToDictionaryAsync(p => p.Id, ct);
        var now = DateTime.UtcNow;
        var rows = stock.Where(s => !last.TryGetValue((s.ProductId, s.BranchId), out var at) || at < since).Where(s => products.ContainsKey(s.ProductId)).Select(s =>
        {
            DateTime? at = last.TryGetValue((s.ProductId, s.BranchId), out var v) ? v : null;
            var hint = seller.TryGetValue(s.ProductId, out var list) ? list.Where(x => x.Branch != s.BranchId).Select(x => allNames.GetValueOrDefault(x.Branch)).FirstOrDefault() : null;
            var p = products[s.ProductId];
            return new DeadStockRow(s.ProductId, p.Name, p.Sku, s.BranchId, allNames[s.BranchId], s.Quantity, at, at is null ? null : (int)(now - at.Value).TotalDays, hint,
                financial ? (s.Usd is { } u ? Round(u) : null) : null);
        }).OrderByDescending(r => financial ? r.ValueUsd ?? 0 : r.Quantity).ThenBy(r => r.ProductName, StringComparer.Ordinal).ToList();
        return new(now, days, financial, rows.Skip((page - 1) * pageSize).Take(pageSize).ToList(), rows.Count, rows.Sum(r => r.Quantity),
            financial ? rows.Sum(r => r.ValueUsd ?? 0) : null);
    }

    public async Task<ItemCardChoicesDto> ItemCardChoicesAsync(Guid actor, bool allLocations, CancellationToken ct)
    {
        var mine = allLocations ? null : await db.UserBranchAssignments.Where(a => a.UserId == actor).Select(a => a.BranchId).ToListAsync(ct);
        var locations = await db.InventoryLocations.AsNoTracking().Where(l => l.IsActive && (mine == null || (l.BranchId != null && mine.Contains(l.BranchId.Value))))
            .OrderBy(l => l.BranchId != null).ThenBy(l => l.Name).Select(l => new ReportChoice(l.Id, l.Branch == null ? l.Name : l.Branch.Name + " · " + l.Name)).ToListAsync(ct);
        var products = await db.Products.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.Name).Select(p => new ReportProductChoice(p.Id, p.Name, p.Sku)).ToListAsync(ct);
        return new(locations, products);
    }

    // R-09. Balances are counted back from today's balance, so legacy movements without before/after quantities still add up.
    public async Task<ItemCardDto> ItemCardAsync(Guid actor, bool allLocations, Guid productId, Guid locationId, DateTime from, DateTime to, CancellationToken ct)
    {
        Period(from, to);
        var location = await db.InventoryLocations.AsNoTracking().Where(l => l.Id == locationId).Select(l => new { l.Id, l.Name, l.BranchId }).SingleOrDefaultAsync(ct)
            ?? throw new RequestException(404, "الموقع غير موجود.");
        if (!allLocations && (location.BranchId is null || !await db.UserBranchAssignments.AnyAsync(a => a.UserId == actor && a.BranchId == location.BranchId, ct)))
            throw new RequestException(403, "الموقع غير متاح لهذا الحساب.");
        var product = await db.Products.AsNoTracking().Where(p => p.Id == productId).Select(p => new { p.Name, p.Sku }).SingleOrDefaultAsync(ct)
            ?? throw new RequestException(404, "المنتج غير موجود.");
        var current = (await db.StockBalances.AsNoTracking().Where(b => b.ProductId == productId && b.InventoryLocationId == locationId).Select(b => b.Quantity).ToListAsync(ct)).Sum();
        var moves = await db.StockMovements.AsNoTracking().Where(m => m.ProductId == productId && m.InventoryLocationId == locationId && m.OccurredAtUtc >= from)
            .OrderBy(m => m.OccurredAtUtc).ThenBy(m => m.Id)
            .Select(m => new
            {
                m.OccurredAtUtc, m.MovementType, m.QuantityChange,
                Purchase = m.PurchaseInvoiceLine == null ? null : m.PurchaseInvoiceLine.PurchaseInvoice.Number,
                Transfer = m.StockTransferLine == null ? null : m.StockTransferLine.StockTransfer.Number,
                Sale = m.SalesInvoiceLine == null ? null : m.SalesInvoiceLine.SalesInvoice.Number,
                Return = m.SalesReturnLine == null ? null : m.SalesReturnLine.SalesReturn.Number,
                Adjustment = m.StockAdjustment == null ? null : m.StockAdjustment.Reason
            }).ToListAsync(ct);
        var opening = current - moves.Sum(m => m.QuantityChange);
        var inPeriod = moves.Where(m => m.OccurredAtUtc < to).ToList();
        var balance = opening; var rows = new List<ItemCardRow>();
        foreach (var m in inPeriod)
        {
            balance += m.QuantityChange;
            var kind = m.MovementType switch
            {
                StockMovementType.PurchaseReceipt => "استلام شراء", StockMovementType.TransferOut => "تحويل صادر", StockMovementType.TransferIn => "تحويل وارد",
                StockMovementType.TransferReturn => "إرجاع تحويل", StockMovementType.Sale => "بيع", StockMovementType.SalesReturn => "مرتجع بيع", _ => "تسوية"
            };
            rows.Add(new(Utc(m.OccurredAtUtc), kind, m.Purchase ?? m.Transfer ?? m.Sale ?? m.Return ?? m.Adjustment, decimal.Max(0, m.QuantityChange), decimal.Max(0, -m.QuantityChange), balance));
        }
        return new(productId, product.Name, product.Sku, location.Id, location.Name, from, to, opening, rows.Sum(r => r.In), rows.Sum(r => r.Out), balance, rows);
    }

    // R-10. Short and damaged quantities at receipt are the owner's loss (approved 2026-12-06), shown at baseline and, for finance, at cost.
    public async Task<TransferReportDto> TransfersAsync(Guid actor, bool financial, bool allLocations, Guid? branchId, string? status, DateTime from, DateTime to, CancellationToken ct)
    {
        Period(from, to);
        if (branchId == Guid.Empty) throw new RequestException(400, "معرّف الفرع غير صحيح.");
        StockTransferStatus? wanted = status switch { null or "" => null, "InTransit" => StockTransferStatus.InTransit, "Received" => StockTransferStatus.Received,
            "Draft" => StockTransferStatus.Draft, "Returned" => StockTransferStatus.Returned, "Cancelled" => StockTransferStatus.Cancelled,
            "ReturnRequested" => StockTransferStatus.ReturnRequested, _ => throw new RequestException(400, "حالة غير معروفة.") };
        List<Guid>? mine = allLocations ? null : await db.UserBranchAssignments.Where(a => a.UserId == actor).Select(a => a.BranchId).ToListAsync(ct);
        if (mine is not null && branchId is { } b && !mine.Contains(b)) throw new RequestException(403, "الفرع غير متاح لهذا الحساب.");
        var q = db.StockTransfers.AsNoTracking().Where(t => (t.CreatedAtUtc >= from && t.CreatedAtUtc < to) || t.Status == StockTransferStatus.InTransit);
        if (wanted is { } w) q = q.Where(t => t.Status == w);
        if (branchId is { } one) q = q.Where(t => t.SourceLocation.BranchId == one || t.DestinationLocation.BranchId == one);
        if (mine is not null) q = q.Where(t => (t.SourceLocation.BranchId != null && mine.Contains(t.SourceLocation.BranchId.Value)) || (t.DestinationLocation.BranchId != null && mine.Contains(t.DestinationLocation.BranchId.Value)));
        var list = await q.OrderByDescending(t => t.CreatedAtUtc).Take(2000)
            .Select(t => new { t.Id, t.Number, Source = t.SourceLocation.Name, Destination = t.DestinationLocation.Name, t.Status, t.CreatedAtUtc, t.ShippedAtUtc, t.ReceivedAtUtc,
                Lines = t.Lines.Select(l => new { l.Quantity, l.ShortQuantity, l.DamagedQuantity, l.BaselineUnitPrice, l.UnitCostUsdSnapshot }).ToList() }).ToListAsync(ct);
        var now = DateTime.UtcNow;
        static string Text(StockTransferStatus s) => s switch { StockTransferStatus.Draft => "مسودة", StockTransferStatus.InTransit => "في الطريق", StockTransferStatus.Received => "مستلم",
            StockTransferStatus.Cancelled => "ملغى", StockTransferStatus.ReturnRequested => "طلب إرجاع", _ => "مُرجع" };
        var rows = list.Select(t =>
        {
            var lost = t.Lines.Where(l => l.ShortQuantity + l.DamagedQuantity > 0).ToList();
            decimal? cost = financial ? (lost.All(l => l.UnitCostUsdSnapshot.HasValue) ? Round(lost.Sum(l => (l.ShortQuantity + l.DamagedQuantity) * l.UnitCostUsdSnapshot!.Value)) : null) : null;
            int? age = t.Status == StockTransferStatus.InTransit && t.ShippedAtUtc is { } s ? (int)(now - Utc(s)).TotalDays : null;
            return new TransferReportRow(t.Id, t.Number, t.Source, t.Destination, Text(t.Status), Utc(t.CreatedAtUtc), t.ShippedAtUtc is { } sh ? Utc(sh) : null,
                t.ReceivedAtUtc is { } r ? Utc(r) : null, age, t.Lines.Sum(l => l.Quantity), t.Lines.Sum(l => l.ShortQuantity), t.Lines.Sum(l => l.DamagedQuantity),
                Round(lost.Sum(l => (l.ShortQuantity + l.DamagedQuantity) * l.BaselineUnitPrice)), cost);
        }).ToList();
        return new(from, to, now, financial, rows.Count(r => r.Status == "في الطريق"), rows.Count(r => r.DaysInTransit > 3), rows.Sum(r => r.ShortQuantity), rows.Sum(r => r.DamagedQuantity),
            rows.Sum(r => r.LossBaselineSdg), financial ? rows.Sum(r => r.LossCostUsd ?? 0) : null, rows);
    }

    // R-11. What is owed counts received quantities only (BR-PUR-09), the same formula as the supplier balance.
    public async Task<PurchaseReportDto> PurchasesAsync(Guid? supplierId, DateTime from, DateTime to, CancellationToken ct)
    {
        Period(from, to);
        DateOnly Day(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, SaleReceiptNumber.BranchZone));
        DateOnly first = Day(from), last = Day(to.AddTicks(-1));
        var lines = await db.PurchaseInvoiceLines.AsNoTracking().Where(l => l.PurchaseInvoice.InvoiceDate >= first && l.PurchaseInvoice.InvoiceDate <= last
                && l.PurchaseInvoice.Status != PurchaseInvoiceStatus.Draft && (supplierId == null || l.PurchaseInvoice.SupplierId == supplierId))
            .Select(l => new { l.PurchaseInvoiceId, l.PurchaseInvoice.SupplierId, Supplier = l.PurchaseInvoice.Supplier.Name, l.PurchaseInvoice.Currency, l.PurchaseInvoice.Status,
                l.Quantity, l.ReceivedQuantity, l.ShortageClosedQuantity, l.UnitPrice, l.UnitCostUsd }).ToListAsync(ct);
        var suppliers = lines.Select(l => l.SupplierId).Distinct().ToList();
        var balances = new Dictionary<(Guid, string), decimal>();
        foreach (var s in suppliers)
        {
            // Supplier balance per currency today (all time), as the supplier accounts page shows it.
            var invoices = await db.PurchaseInvoiceLines.AsNoTracking().Where(l => l.PurchaseInvoice.SupplierId == s && l.ReceivedQuantity > 0 &&
                    (l.PurchaseInvoice.Status == PurchaseInvoiceStatus.Received || l.PurchaseInvoice.Status == PurchaseInvoiceStatus.PartiallyReceived))
                .Select(l => new { l.PurchaseInvoice.Currency, Amount = l.ReceivedQuantity * l.UnitPrice }).ToListAsync(ct);
            var corrections = await db.PurchaseCorrections.AsNoTracking().Where(c => c.PurchaseInvoice.SupplierId == s).Select(c => new { c.PurchaseInvoice.Currency, c.TotalChange }).ToListAsync(ct);
            var payments = await db.SupplierPayments.AsNoTracking().Where(p => p.SupplierId == s && p.VoidedAtUtc == null).Select(p => new { p.Currency, p.Amount }).ToListAsync(ct);
            foreach (var c in invoices.Select(x => x.Currency).Concat(corrections.Select(x => x.Currency)).Concat(payments.Select(x => x.Currency)).Distinct())
                balances[(s, c)] = invoices.Where(x => x.Currency == c).Sum(x => x.Amount) + corrections.Where(x => x.Currency == c).Sum(x => x.TotalChange) - payments.Where(x => x.Currency == c).Sum(x => x.Amount);
        }
        var rows = lines.GroupBy(l => (l.SupplierId, l.Supplier, l.Currency)).Select(g => new PurchaseSupplierRow(g.Key.SupplierId, g.Key.Supplier, g.Key.Currency,
                g.Select(x => x.PurchaseInvoiceId).Distinct().Count(), Round(g.Sum(x => x.Quantity * x.UnitPrice)), Round(g.Sum(x => x.ReceivedQuantity * x.UnitPrice)),
                Round(g.Sum(x => x.Quantity * x.UnitCostUsd)),
                g.Where(x => x.Status == PurchaseInvoiceStatus.PartiallyReceived).Sum(x => decimal.Max(0, x.Quantity - x.ReceivedQuantity - x.ShortageClosedQuantity)),
                Round(balances.GetValueOrDefault((g.Key.SupplierId, g.Key.Currency)))))
            .OrderByDescending(r => r.AmountUsd).ToList();
        return new(from, to, DateTime.UtcNow, rows, rows.Sum(r => r.AmountUsd));
    }

    // R-11 statement: invoices on their invoice date at the quantity received so far, corrections on their date, payments on the paid date.
    public async Task<SupplierStatementDto> SupplierStatementAsync(Guid supplierId, string currency, DateTime from, DateTime to, CancellationToken ct)
    {
        Period(from, to);
        var supplier = await db.Suppliers.AsNoTracking().Where(s => s.Id == supplierId).Select(s => s.Name).SingleOrDefaultAsync(ct) ?? throw new RequestException(404, "المورد غير موجود.");
        DateOnly Day(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(Utc(utc), SaleReceiptNumber.BranchZone));
        DateOnly first = Day(from), last = Day(to.AddTicks(-1));
        var entries = new List<(DateOnly Day, string Kind, string Doc, decimal Debit, decimal Credit)>();
        foreach (var g in (await db.PurchaseInvoiceLines.AsNoTracking().Where(l => l.PurchaseInvoice.SupplierId == supplierId && l.PurchaseInvoice.Currency == currency && l.ReceivedQuantity > 0 &&
                (l.PurchaseInvoice.Status == PurchaseInvoiceStatus.Received || l.PurchaseInvoice.Status == PurchaseInvoiceStatus.PartiallyReceived))
            .Select(l => new { l.PurchaseInvoice.Number, l.PurchaseInvoice.SupplierInvoiceNumber, l.PurchaseInvoice.InvoiceDate, Amount = l.ReceivedQuantity * l.UnitPrice }).ToListAsync(ct))
            .GroupBy(x => (x.Number, x.SupplierInvoiceNumber, x.InvoiceDate)))
            entries.Add((g.Key.InvoiceDate, "فاتورة شراء", g.Key.Number + (g.Key.SupplierInvoiceNumber is { Length: > 0 } s ? " / " + s : ""), g.Sum(x => x.Amount), 0));
        foreach (var c in await db.PurchaseCorrections.AsNoTracking().Where(c => c.PurchaseInvoice.SupplierId == supplierId && c.PurchaseInvoice.Currency == currency)
            .Select(c => new { c.Number, c.CreatedAtUtc, c.TotalChange }).ToListAsync(ct))
            entries.Add((Day(c.CreatedAtUtc), "تصحيح سعر", c.Number, decimal.Max(0, c.TotalChange), decimal.Max(0, -c.TotalChange)));
        foreach (var p in await db.SupplierPayments.AsNoTracking().Where(p => p.SupplierId == supplierId && p.Currency == currency && p.VoidedAtUtc == null)
            .Select(p => new { p.PaidOn, p.Amount, p.Reference, p.Note }).ToListAsync(ct))
            entries.Add((p.PaidOn, "دفعة", p.Reference is { Length: > 0 } r ? r : p.Note, 0, p.Amount));
        var ordered = entries.OrderBy(e => e.Day).ThenByDescending(e => e.Debit).ToList();
        var opening = ordered.Where(e => e.Day < first).Sum(e => e.Debit - e.Credit);
        var balance = opening; var rows = new List<SupplierStatementRow>();
        foreach (var e in ordered.Where(e => e.Day >= first && e.Day <= last)) { balance += e.Debit - e.Credit; rows.Add(new(e.Day, e.Kind, e.Doc, e.Debit, e.Credit, balance)); }
        return new(supplierId, supplier, currency, from, to, opening, rows.Sum(r => r.Debit), rows.Sum(r => r.Credit), balance, rows);
    }

    // R-12. A branch manager sees his branches' expenses without rent lines (approved 2026-12-05); finance also sees owner expenses.
    public async Task<ExpenseReportDto> ExpensesAsync(Guid actor, bool financial, Guid? branchId, DateTime from, DateTime to, CancellationToken ct)
    {
        Period(from, to);
        var branches = await Scope(actor, financial, branchId, ct);
        var ids = branches.Select(b => b.Id).ToList(); var names = branches.ToDictionary(b => b.Id, b => b.Name);
        var branch = await db.BranchExpenses.AsNoTracking().Where(e => ids.Contains(e.BranchId) && e.VoidedAtUtc == null && e.OccurredAtUtc >= from && e.OccurredAtUtc < to
                && (financial || e.Category != "Rent"))
            .Select(e => new { e.BranchId, e.Category, e.Amount, e.OccurredAtUtc, e.PaidFromDrawer }).ToListAsync(ct);
        var rows = branch.GroupBy(e => (Month(e.OccurredAtUtc), e.BranchId, e.Category, e.PaidFromDrawer))
            .Select(g => new ExpenseReportRow(g.Key.Item1, names[g.Key.BranchId], ExpenseCategory(g.Key.Category), g.Key.PaidFromDrawer ? "من درج الفرع" : "مصروف فرع", g.Count(), g.Sum(x => x.Amount))).ToList();
        decimal? owner = null;
        if (financial && branchId is null)
        {
            var own = await db.StakeholderExpenses.AsNoTracking().Where(e => e.VoidedAtUtc == null && e.OccurredAtUtc >= from && e.OccurredAtUtc < to)
                .Select(e => new { e.Category, e.Amount, e.OccurredAtUtc, Branch = e.Branch == null ? null : e.Branch.Name }).ToListAsync(ct);
            rows.AddRange(own.GroupBy(e => (Month(e.OccurredAtUtc), e.Branch, e.Category))
                .Select(g => new ExpenseReportRow(g.Key.Item1, g.Key.Branch, ExpenseCategory(g.Key.Category), "مصروف المالك", g.Count(), g.Sum(x => x.Amount))));
            owner = own.Sum(e => e.Amount);
        }
        return new(from, to, DateTime.UtcNow, financial, branch.Sum(e => e.Amount), owner,
            rows.OrderBy(r => r.Month).ThenBy(r => r.BranchName ?? "").ThenByDescending(r => r.AmountSdg).ToList());
    }

    // R-14. Who bears each loss follows the approved rules: branch damage and count shortage hit the branch net
    // (manager 1/3, owner 2/3); a defective customer return is charged to the manager; central damage and
    // transfer shortage/damage at receipt are the owner's.
    public async Task<LossReportDto> LossesAsync(Guid actor, bool financial, Guid? branchId, DateTime from, DateTime to, CancellationToken ct)
    {
        Period(from, to);
        var branches = await Scope(actor, financial, branchId, ct);
        var ids = branches.Select(b => b.Id).ToList(); var names = branches.ToDictionary(b => b.Id, b => b.Name);
        const string BranchNet = "صافي الفرع (المدير الثلث، المالك الثلثان)", Manager = "المدير", Owner = "المالك";
        var rows = new List<LossReportRow>();
        var requests = await db.BranchRequests.AsNoTracking().Where(r => r.Status == "Approved" && r.ReviewedAtUtc >= from && r.ReviewedAtUtc < to &&
                (r.Kind == "Damage" || (r.Kind == "Count" && r.Quantity < r.ExpectedStock)) &&
                ((r.BranchId != null && ids.Contains(r.BranchId.Value)) || (financial && branchId == null && r.BranchId == null)))
            .Select(r => new { r.BranchId, r.Kind, r.Quantity, r.ExpectedStock, r.Amount, r.UnitCostUsd, r.ReviewedAtUtc, r.Reason, Product = db.Products.Where(p => p.Id == r.ProductId).Select(p => p.Name).FirstOrDefault() })
            .ToListAsync(ct);
        foreach (var r in requests)
        {
            var qty = r.Kind == "Damage" ? r.Quantity : r.ExpectedStock - r.Quantity;
            var central = r.BranchId is null;
            rows.Add(new(Utc(r.ReviewedAtUtc!.Value), central ? "تالف المخزن المركزي" : r.Kind == "Damage" ? "تالف فرع" : "عجز جرد", central ? null : names[r.BranchId!.Value],
                r.Product ?? "", qty, central ? 0 : r.Amount, central ? Owner : BranchNet, r.Reason,
                financial ? (r.UnitCostUsd is { } c ? Round(qty * c) : null) : null));
        }
        var transfers = await db.StockTransferLines.AsNoTracking().Where(l => l.ShortQuantity + l.DamagedQuantity > 0 && l.StockTransfer.ReceivedAtUtc >= from && l.StockTransfer.ReceivedAtUtc < to &&
                (financial && branchId == null || (l.StockTransfer.DestinationLocation.BranchId != null && ids.Contains(l.StockTransfer.DestinationLocation.BranchId.Value))))
            .Select(l => new { l.StockTransfer.ReceivedAtUtc, l.StockTransfer.Number, l.StockTransfer.DestinationLocation.BranchId, Product = l.Product.Name, l.ShortQuantity, l.DamagedQuantity, l.BaselineUnitPrice, l.UnitCostUsdSnapshot })
            .ToListAsync(ct);
        foreach (var l in transfers)
        {
            foreach (var (qty, kind) in new[] { (l.ShortQuantity, "عجز تحويل"), (l.DamagedQuantity, "تالف تحويل") }.Where(x => x.Item1 > 0))
                rows.Add(new(Utc(l.ReceivedAtUtc!.Value), kind, l.BranchId is { } b ? names.GetValueOrDefault(b) : null, l.Product, qty, Round(qty * l.BaselineUnitPrice), Owner, l.Number,
                    financial ? (l.UnitCostUsdSnapshot is { } c ? Round(qty * c) : null) : null));
        }
        var defective = await db.SalesReturnLines.AsNoTracking().Where(r => !r.Restock && ids.Contains(r.SalesReturn.BranchId) && r.SalesReturn.CreatedAtUtc >= from && r.SalesReturn.CreatedAtUtc < to)
            .Select(r => new { r.SalesReturn.CreatedAtUtc, r.SalesReturn.Number, r.SalesReturn.BranchId, r.SalesInvoiceLine.ProductNameSnapshot, r.Quantity, r.SalesInvoiceLine.BaselineUnitPriceSnapshot, r.SalesInvoiceLine.UnitCostUsdSnapshot })
            .ToListAsync(ct);
        rows.AddRange(defective.Select(r => new LossReportRow(Utc(r.CreatedAtUtc), "مرتجع معيب", names[r.BranchId], r.ProductNameSnapshot, r.Quantity, Round(r.Quantity * r.BaselineUnitPriceSnapshot),
            Manager, r.Number, financial ? (r.UnitCostUsdSnapshot is { } c ? Round(r.Quantity * c) : null) : null)));
        var summary = rows.GroupBy(r => (r.Kind, r.BorneBy)).Select(g => new LossSummaryRow(g.Key.Kind, g.Key.BorneBy, g.Count(), g.Sum(x => x.Quantity), g.Sum(x => x.BaselineSdg),
            financial ? g.Sum(x => x.CostUsd ?? 0) : null)).OrderByDescending(s => s.BaselineSdg).ToList();
        return new(from, to, DateTime.UtcNow, financial, summary, rows.OrderByDescending(r => r.OccurredAtUtc).ToList());
    }
}
