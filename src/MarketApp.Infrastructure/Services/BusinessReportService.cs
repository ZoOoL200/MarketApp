using System.Data;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Application.Services;
using MarketApp.Domain.Entity.Main;
using MarketApp.Domain.Enums;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Infrastructure.Services;

// Reports catalog (approved 2026-12-11): R-02 owner net, R-03 branch performance, R-06 stock value, R-07 stock cover,
// R-13 closings, the R-01 comparison and the seller's shift summary. Branch nets use the manager-ledger formula
// (BR-PRF-03): Σ(S − B) of sales − Σ(S − B) of returns − branch expenses. Branch damage and count shortages are
// branch expenses at baseline (BranchRequestsController), so they are inside the net.
public sealed partial class BusinessReportService(AppDbContext db, IAccountingQueries accounting)
{
    // Earliest instant the manager ledger accepts; used when a branch has no settlement yet.
    public static readonly DateTime LedgerOrigin = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public static decimal Share(decimal net) => decimal.Floor(decimal.Max(0, net) * 10000m / 3m) / 10000m;
    private static decimal Round(decimal value) => decimal.Round(value, 4, MidpointRounding.AwayFromZero);

    private static void Period(DateTime from, DateTime to)
    {
        if (from.Kind != DateTimeKind.Utc || to.Kind != DateTimeKind.Utc || from >= to || to - from > TimeSpan.FromDays(367) || from.Year < 2000 || to.Year > 2100)
            throw new RequestException(400, "اختر فترة صحيحة حتى سنة واحدة.");
    }
    private IQueryable<Branch> Branches(Guid actor, bool financial) => db.Branches.AsNoTracking()
        .Where(b => financial || db.UserBranchAssignments.Any(a => a.UserId == actor && a.BranchId == b.Id));
    private async Task<List<Branch>> Scope(Guid actor, bool financial, Guid? branch, CancellationToken ct)
    {
        if (branch == Guid.Empty) throw new RequestException(400, "معرّف الفرع غير صحيح.");
        var list = await Branches(actor, financial).Where(b => branch == null || b.Id == branch).OrderBy(b => b.Name).ToListAsync(ct);
        if (branch.HasValue && list.Count == 0) throw new RequestException(financial ? 404 : 403, "الفرع غير متاح لهذا الحساب.");
        return list;
    }

    private sealed class Net { public int Count; public decimal Sales, Refunds, SalesMargin, ReturnMargin, Expenses, VisibleExpenses; public decimal Value => SalesMargin - ReturnMargin - Expenses; }

    // One pass per source over [from, to) for the given branches.
    private async Task<Dictionary<Guid, Net>> NetsAsync(IReadOnlyCollection<Guid> branches, DateTime from, DateTime to, bool includeRentInVisible, CancellationToken ct)
    {
        var map = branches.ToDictionary(x => x, _ => new Net());
        // Decimals are added up here, not in SQL (SQLite cannot aggregate them).
        foreach (var g in (await db.SalesInvoiceLines.AsNoTracking().Where(x => branches.Contains(x.SalesInvoice.BranchId) && x.SalesInvoice.SoldAtUtc >= from && x.SalesInvoice.SoldAtUtc < to)
            .Select(x => new { x.SalesInvoiceId, x.SalesInvoice.BranchId, x.Quantity, x.SellingUnitPrice, x.BaselineUnitPriceSnapshot }).ToListAsync(ct)).GroupBy(x => x.BranchId))
        {
            var n = map[g.Key]; n.Count += g.Select(x => x.SalesInvoiceId).Distinct().Count();
            n.Sales += g.Sum(x => x.Quantity * x.SellingUnitPrice); n.SalesMargin += g.Sum(x => x.Quantity * (x.SellingUnitPrice - x.BaselineUnitPriceSnapshot));
        }
        foreach (var r in await db.SalesReturnLines.AsNoTracking().Where(x => branches.Contains(x.SalesReturn.BranchId) && x.SalesReturn.CreatedAtUtc >= from && x.SalesReturn.CreatedAtUtc < to)
            .Select(x => new { x.SalesReturn.BranchId, x.Quantity, x.SalesInvoiceLine.SellingUnitPrice, x.SalesInvoiceLine.BaselineUnitPriceSnapshot }).ToListAsync(ct))
        { var n = map[r.BranchId]; n.Refunds += r.Quantity * r.SellingUnitPrice; n.ReturnMargin += r.Quantity * (r.SellingUnitPrice - r.BaselineUnitPriceSnapshot); }
        foreach (var e in await db.BranchExpenses.AsNoTracking().Where(x => branches.Contains(x.BranchId) && x.VoidedAtUtc == null && x.OccurredAtUtc >= from && x.OccurredAtUtc < to)
            .Select(x => new { x.BranchId, x.Amount, x.Category }).ToListAsync(ct))
        { var n = map[e.BranchId]; n.Expenses += e.Amount; if (includeRentInVisible || e.Category != "Rent") n.VisibleExpenses += e.Amount; }
        return map;
    }

    private async Task<Dictionary<Guid, DateTime>> AccountStartsAsync(IReadOnlyCollection<Guid> branches, CancellationToken ct) =>
        await db.BranchFinanceAccounts.AsNoTracking().Where(a => branches.Contains(a.BranchId) && a.HasSettlement)
            .ToDictionaryAsync(a => a.BranchId, a => DateTime.SpecifyKind(a.StartUtc, DateTimeKind.Utc), ct);

    // Manager share of [from, to) = Share(cumulative net at to) − Share(cumulative net at from), counted from the account start.
    private async Task<Dictionary<Guid, decimal>> ManagerSharesAsync(IReadOnlyCollection<Guid> branches, DateTime from, IReadOnlyDictionary<Guid, Net> period, CancellationToken ct)
    {
        var starts = await AccountStartsAsync(branches, ct);
        var result = new Dictionary<Guid, decimal>();
        foreach (var group in branches.GroupBy(b => starts.TryGetValue(b, out var s) && s < from ? s : LedgerOrigin))
        {
            var ids = group.ToList();
            var before = group.Key < from ? await NetsAsync(ids, group.Key, from, true, ct) : ids.ToDictionary(x => x, _ => new Net());
            foreach (var id in ids)
            {
                var start = Round(before[id].Value);
                result[id] = Share(Round(start + period[id].Value)) - Share(start);
            }
        }
        return result;
    }

    public async Task<DateTime?> ClosedThroughAsync(CancellationToken ct) =>
        await db.MonthCloses.AsNoTracking().OrderByDescending(m => m.PeriodEndUtc).Select(m => (DateTime?)m.PeriodEndUtc).FirstOrDefaultAsync(ct) is DateTime d ? DateTime.SpecifyKind(d, DateTimeKind.Utc) : null;

    // R-02
    public async Task<OwnerNetDto> OwnerNetAsync(DateTime from, DateTime to, CancellationToken ct)
    {
        Period(from, to);
        var margin = await accounting.StakeholderProfitAsync(null, from, to, ct);
        var branches = await db.Branches.AsNoTracking().OrderBy(b => b.Name).Select(b => new { b.Id, b.Name }).ToListAsync(ct);
        var ids = branches.Select(b => b.Id).ToList();
        var nets = await NetsAsync(ids, from, to, true, ct);
        var shares = await ManagerSharesAsync(ids, from, nets, ct);
        var ownerExpenses = (await db.StakeholderExpenses.AsNoTracking().Where(x => x.VoidedAtUtc == null && x.OccurredAtUtc >= from && x.OccurredAtUtc < to)
            .Select(x => x.Amount).ToListAsync(ct)).Sum();
        var rows = branches.Select(b =>
        {
            var m = margin.Branches.FirstOrDefault(x => x.BranchId == b.Id);
            var net = Round(nets[b.Id].Value);
            return new OwnerNetBranchDto(b.Id, b.Name, m?.GrossProfit ?? 0, m?.GrossProfitUsd, net, shares[b.Id], net - shares[b.Id]);
        }).Where(r => r.OwnerMarginSdg != 0 || r.BranchNetSdg != 0 || r.ManagerShareSdg != 0).ToList();
        var ownerMargin = margin.GrossProfit ?? rows.Sum(r => r.OwnerMarginSdg);
        var ownerShare = rows.Sum(r => r.OwnerShareSdg);
        var closed = await ClosedThroughAsync(ct);
        return new(from, to, DateTime.UtcNow, ownerMargin, margin.GrossProfitUsd, margin.CentralDamage, rows.Sum(r => r.BranchNetSdg),
            rows.Sum(r => r.ManagerShareSdg), ownerShare, ownerExpenses, ownerMargin - margin.CentralDamage + ownerShare - ownerExpenses,
            margin.PurchaseCorrectionsUsd, margin.TransferLossUsd, margin.MissingCostEntries, closed.HasValue && to <= closed.Value, closed, rows);
    }

    // R-03
    public async Task<BranchPerformanceDto> BranchPerformanceAsync(Guid actor, bool financial, DateTime from, DateTime to, bool compare, CancellationToken ct)
    {
        Period(from, to);
        var branches = await Scope(actor, financial, null, ct);
        var ids = branches.Select(b => b.Id).ToList();
        var nets = await NetsAsync(ids, from, to, financial, ct);
        var shares = await ManagerSharesAsync(ids, from, nets, ct);
        var previousFrom = from - (to - from);
        var previous = compare ? await NetsAsync(ids, previousFrom, from, financial, ct) : null;
        Dictionary<Guid, decimal?>? margins = null;
        if (financial)
        {
            var m = await accounting.StakeholderProfitAsync(null, from, to, ct);
            margins = m.Branches.ToDictionary(x => x.BranchId, x => x.GrossProfit);
        }
        BranchPerformanceRow Row(Guid id, string name, Net n, decimal share, Net? p, decimal? ownerMargin)
        {
            var net = Round(n.Value);
            return new(id, name, n.Count, n.Sales, n.Refunds, n.Sales - n.Refunds, Round(n.SalesMargin - n.ReturnMargin), n.VisibleExpenses, net, share, net - share,
                p is null ? null : p.Sales - p.Refunds, p is null ? null : Round(p.Value), ownerMargin);
        }
        var rows = branches.Select(b => Row(b.Id, b.Name, nets[b.Id], shares[b.Id], previous?[b.Id], margins is null ? null : margins.GetValueOrDefault(b.Id) ?? 0))
            .OrderByDescending(r => r.BranchNetSdg).ToList();
        var total = new BranchPerformanceRow(Guid.Empty, "الإجمالي", rows.Sum(r => r.SalesCount), rows.Sum(r => r.SalesSdg), rows.Sum(r => r.RefundsSdg), rows.Sum(r => r.NetSalesSdg),
            rows.Sum(r => r.BranchMarginSdg), rows.Sum(r => r.VisibleExpensesSdg), rows.Sum(r => r.BranchNetSdg), rows.Sum(r => r.ManagerShareSdg), rows.Sum(r => r.OwnerShareSdg),
            compare ? rows.Sum(r => r.PreviousNetSalesSdg ?? 0) : null, compare ? rows.Sum(r => r.PreviousBranchNetSdg ?? 0) : null,
            financial ? rows.Sum(r => r.OwnerMarginSdg ?? 0) : null);
        return new(from, to, compare ? previousFrom : null, DateTime.UtcNow, financial, rows, total);
    }

    // R-06
    public async Task<StockValueDto> StockValueAsync(CancellationToken ct)
    {
        var rate = await (from s in db.ExchangeRateStates join r in db.ExchangeRates on s.CurrentRateId equals r.Id where s.Id == 1 select (decimal?)r.SdgPerUsd).SingleOrDefaultAsync(ct);
        var balances = await db.StockBalances.AsNoTracking().Where(b => b.Quantity != 0)
            .Select(b => new { b.InventoryLocationId, Location = b.InventoryLocation.Name, b.InventoryLocation.BranchId, Branch = b.InventoryLocation.Branch == null ? null : b.InventoryLocation.Branch.Name, b.Quantity, b.AverageUnitCostUsd })
            .ToListAsync(ct);
        var rows = balances.GroupBy(b => new { b.InventoryLocationId, b.Location, b.BranchId, b.Branch }).Select(g =>
        {
            var usd = g.Where(x => x.AverageUnitCostUsd.HasValue).Sum(x => x.Quantity * x.AverageUnitCostUsd!.Value);
            return new StockValueRow(g.Key.InventoryLocationId, g.Key.Location, g.Key.BranchId, g.Key.Branch, g.Sum(x => x.Quantity), Round(usd),
                rate.HasValue ? Round(usd * rate.Value) : null, g.Count(x => !x.AverageUnitCostUsd.HasValue));
        }).OrderBy(r => r.BranchId.HasValue).ThenByDescending(r => r.ValueUsd).ToList();
        var total = rows.Sum(r => r.ValueUsd);
        return new(DateTime.UtcNow, rate, rows, rows.Sum(r => r.Quantity), total, rate.HasValue ? Round(total * rate.Value) : null, rows.Sum(r => r.MissingCost));
    }

    // R-07: days of cover from real sales; no per-product minimum levels to maintain.
    public async Task<StockCoverDto> StockCoverAsync(Guid actor, bool financial, Guid? branchId, int windowDays, int targetDays, bool all, int page, int pageSize, CancellationToken ct)
    {
        if (windowDays is < 7 or > 180 || targetDays is < 1 or > 120 || page < 1 || pageSize is < 1 or > 200)
            throw new RequestException(400, "خيارات التقرير غير صحيحة.");
        var branches = await Scope(actor, financial, branchId, ct);
        var ids = branches.Select(b => b.Id).ToList();
        var since = DateTime.UtcNow.AddDays(-windowDays);
        var stock = await db.StockBalances.AsNoTracking()
            .Select(b => new { b.ProductId, b.InventoryLocation.BranchId, b.Quantity }).ToListAsync(ct);
        var sold = (await db.SalesInvoiceLines.AsNoTracking().Where(l => ids.Contains(l.SalesInvoice.BranchId) && l.SalesInvoice.SoldAtUtc >= since)
            .Select(l => new { l.ProductId, l.SalesInvoice.BranchId, l.Quantity }).ToListAsync(ct))
            .GroupBy(l => new { l.ProductId, l.BranchId }).Select(g => new { g.Key.ProductId, g.Key.BranchId, Quantity = g.Sum(x => x.Quantity) }).ToList();
        var products = await db.Products.AsNoTracking().Where(p => p.IsActive).Select(p => new { p.Id, p.Name, p.Sku }).ToDictionaryAsync(p => p.Id, ct);
        var here = stock.Where(s => s.BranchId.HasValue && ids.Contains(s.BranchId.Value)).GroupBy(s => (s.ProductId, s.BranchId!.Value)).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
        var totalByProduct = stock.GroupBy(s => s.ProductId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
        var soldMap = sold.ToDictionary(s => (s.ProductId, s.BranchId), s => s.Quantity);
        var keys = here.Keys.Union(soldMap.Keys).Where(k => products.ContainsKey(k.Item1)).ToList();
        var names = branches.ToDictionary(b => b.Id, b => b.Name);
        static int Rank(string s) => s switch { "نفد" => 0, "حرج" => 1, "منخفض" => 2, _ => 3 };
        var rows = new List<StockCoverRow>();
        foreach (var (product, branch) in keys)
        {
            var qty = here.GetValueOrDefault((product, branch));
            var s = soldMap.GetValueOrDefault((product, branch));
            var perDay = Round(s / windowDays);
            decimal? cover = perDay > 0 ? decimal.Round(qty / perDay, 1) : null;
            var status = qty <= 0 && s > 0 ? "نفد" : cover.HasValue && cover < Math.Min(7, targetDays) ? "حرج" : cover.HasValue && cover < targetDays ? "منخفض" : qty is > 0 and <= 5 && s == 0 ? "منخفض" : "كافٍ";
            if (!all && status == "كافٍ") continue;
            var suggested = perDay > 0 ? decimal.Max(0, decimal.Ceiling(perDay * targetDays - qty)) : 0;
            var p = products[product];
            rows.Add(new(product, p.Name, p.Sku, branch, names[branch], qty, s, perDay, cover, suggested, totalByProduct.GetValueOrDefault(product) - qty, status));
        }
        var ordered = rows.OrderBy(r => Rank(r.Status)).ThenBy(r => r.DaysOfCover ?? decimal.MaxValue).ThenBy(r => r.ProductName, StringComparer.Ordinal).ToList();
        return new(DateTime.UtcNow, windowDays, targetDays, ordered.Skip((page - 1) * pageSize).Take(pageSize).ToList(), ordered.Count);
    }

    // R-13
    public async Task<ClosingReportDto> ClosingsAsync(Guid actor, bool financial, Guid? branchId, DateTime from, DateTime to, CancellationToken ct)
    {
        Period(from, to);
        var branches = await Scope(actor, financial, branchId, ct);
        var ids = branches.Select(b => b.Id).ToList();
        var rows = await db.DailyClosings.AsNoTracking().Where(c => ids.Contains(c.BranchId) && c.SubmittedAtUtc >= from && c.SubmittedAtUtc < to)
            .OrderByDescending(c => c.SubmittedAtUtc)
            .Select(c => new { c.Id, c.Number, c.BranchId, Branch = c.Branch.Name, c.SubmittedAtUtc, c.Status, c.CashSalesSdg, c.BankakSalesSdg,
                c.CashRefundsSdg, c.BankakRefundsSdg, c.DrawerExpensesSdg, c.BankakExpensesSdg, c.DrawerWithdrawalsSdg,
                c.ExpectedCashSdg, c.CountedCashSdg, c.CashDifferenceSdg, c.HeldCashSdg }).ToListAsync(ct);
        var list = rows.Select(c => new ClosingReportRow(c.Id, c.Number, c.BranchId, c.Branch, DateTime.SpecifyKind(c.SubmittedAtUtc, DateTimeKind.Utc), c.Status switch
            { DailyClosingStatus.Confirmed => "مؤكد", DailyClosingStatus.Returned => "أعيد للعد", _ => "بانتظار التأكيد" },
            c.CashSalesSdg, c.BankakSalesSdg, c.CashRefundsSdg + c.BankakRefundsSdg, c.DrawerExpensesSdg + c.BankakExpensesSdg, c.DrawerWithdrawalsSdg, c.ExpectedCashSdg, c.CountedCashSdg, c.CashDifferenceSdg, c.HeldCashSdg)).ToList();
        var todayStart = MonthLockDayStart(DateTime.UtcNow);
        var open = await db.SalesInvoices.AsNoTracking().Where(s => ids.Contains(s.BranchId) && s.DailyClosingId == null && s.SoldAtUtc < todayStart)
            .Select(s => s.BranchId).Distinct().ToListAsync(ct);
        var last = (await db.DailyClosings.AsNoTracking().Where(c => ids.Contains(c.BranchId)).Select(c => new { c.BranchId, c.SubmittedAtUtc }).ToListAsync(ct))
            .GroupBy(c => c.BranchId).ToDictionary(g => g.Key, g => (DateTime?)DateTime.SpecifyKind(g.Max(x => x.SubmittedAtUtc), DateTimeKind.Utc));
        var counted = list.Where(r => r.Status != "أعيد للعد").ToList();
        var summary = branches.Select(b =>
        {
            var mine = counted.Where(r => r.BranchId == b.Id).ToList();
            return new ClosingBranchSummary(b.Id, b.Name, mine.Count, mine.Sum(r => r.CashSalesSdg), mine.Sum(r => r.BankakSalesSdg),
                -mine.Where(r => r.CashDifferenceSdg < 0).Sum(r => r.CashDifferenceSdg), mine.Where(r => r.CashDifferenceSdg > 0).Sum(r => r.CashDifferenceSdg),
                last.GetValueOrDefault(b.Id), open.Contains(b.Id));
        }).ToList();
        return new(from, to, DateTime.UtcNow, summary, list);
    }

    public static DateTime MonthLockDayStart(DateTime utc)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(utc, SaleReceiptNumber.BranchZone).Date;
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), SaleReceiptNumber.BranchZone);
    }

    // R-01: today so far against the same weekday last week up to the same clock time.
    public async Task<TodayCompareDto> TodayAsync(Guid actor, bool financial, CancellationToken ct)
    {
        var now = DateTime.UtcNow; var start = MonthLockDayStart(now);
        var branches = await Scope(actor, financial, null, ct);
        var ids = branches.Select(b => b.Id).ToList();
        var today = await NetsAsync(ids, start, now.AddSeconds(1), false, ct);
        var lastWeek = await NetsAsync(ids, start.AddDays(-7), now.AddDays(-7), false, ct);
        return new(SaleReceiptNumber.BusinessDay(now), branches.Select(b => new TodayCompareRow(b.Id, b.Name,
            today[b.Id].Sales - today[b.Id].Refunds, lastWeek[b.Id].Sales - lastWeek[b.Id].Refunds)).ToList());
    }

    // Seller shift summary: the caller's own invoices for today (Sudan), any branch.
    public async Task<SellerDaySummaryDto> SellerDayAsync(Guid actor, Guid branchId, CancellationToken ct)
    {
        var now = DateTime.UtcNow; var start = MonthLockDayStart(now);
        var sales = await db.SalesInvoices.AsNoTracking().Where(s => s.BranchId == branchId && s.SoldByUserId == actor && s.SoldAtUtc >= start)
            .Select(s => new { s.CashAmountSdg, s.BankakAmountSdg, Lines = s.Lines.Select(l => new { l.Quantity, l.SellingUnitPrice }).ToList() }).ToListAsync(ct);
        var returns = await db.SalesReturnLines.AsNoTracking().Where(l => l.SalesReturn.BranchId == branchId && l.SalesReturn.CreatedByUserId == actor && l.SalesReturn.CreatedAtUtc >= start)
            .Select(l => new { l.SalesReturnId, l.Quantity, l.SalesInvoiceLine.SellingUnitPrice }).ToListAsync(ct);
        return new(SaleReceiptNumber.BusinessDay(now), sales.Count, sales.Sum(s => s.Lines.Sum(l => l.Quantity * l.SellingUnitPrice)), sales.Sum(s => s.CashAmountSdg), sales.Sum(s => s.BankakAmountSdg),
            returns.Select(r => r.SalesReturnId).Distinct().Count(), returns.Sum(r => r.Quantity * r.SellingUnitPrice));
    }
}
