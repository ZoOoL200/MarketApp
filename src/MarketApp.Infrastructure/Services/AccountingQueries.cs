using MarketApp.Application.Common;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Application.Services;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Infrastructure.Services;
public sealed class AccountingQueries(AppDbContext db) : IAccountingQueries
{
    private static IQueryable<T> Page<T>(IQueryable<T> query, PageQuery page)
    {
        if (page.PageNumber < 1 || page.PageNumber > 1000000 || page.PageSize < 1 || page.PageSize > 100)
            throw new RequestException(400, "PageNumber must be 1–1000000 and PageSize 1–100.");
        return query.Skip((page.PageNumber - 1) * page.PageSize).Take(page.PageSize);
    }
    public async Task<PagedResult<StockCostDto>> CostsAsync(Guid? locationId, PageQuery page, CancellationToken ct)
    {
        var q = db.StockBalances.AsNoTracking().Where(b => locationId == null || b.InventoryLocationId == locationId);
        var count = await q.CountAsync(ct);
        var items = await Page(q.OrderBy(b => b.InventoryLocationId).ThenBy(b => b.ProductId), page)
            .Select(b => new StockCostDto(b.ProductId, b.InventoryLocationId, b.Quantity, b.AverageUnitCostUsd)).ToListAsync(ct);
        return new(items, count, page.PageNumber, page.PageSize);
    }
    public async Task<PagedResult<ExpenseDto>> ExpensesAsync(Guid branchId, PageQuery page, bool includeRent, CancellationToken ct)
    {
        var q = db.BranchExpenses.AsNoTracking().Where(e => e.BranchId == branchId && (includeRent || e.Category != "Rent"));
        var term = page.Search?.Trim();
        if (!string.IsNullOrEmpty(term)) { var upper = term.ToUpperInvariant(); q = q.Where(e => e.Number.Contains(upper) || e.Description.Contains(term)); }
        var count = await q.CountAsync(ct);
        var items = await Page(q.OrderByDescending(e => e.OccurredAtUtc).ThenBy(e => e.Id), page).ToListAsync(ct);
        return new(items.Select(AccountingService.ToDto).ToList(), count, page.PageNumber, page.PageSize);
    }
    public async Task<PagedResult<ExpenseRegisterRowDto>> ExpenseRegisterAsync(ExpenseRegisterQuery query, CancellationToken ct)
    {
        if (query.PageNumber < 1 || query.PageSize is < 1 or > 100) throw new RequestException(400, "ترقيم الصفحة غير صحيح.");
        var branch = db.BranchExpenses.AsNoTracking()
            .Where(e => query.ChargedTo != "Owner" && (query.BranchId == null || e.BranchId == query.BranchId)
                && (query.IncludeVoided || e.VoidedAtUtc == null)
                && (query.FromUtc == null || e.OccurredAtUtc >= query.FromUtc) && (query.ToUtc == null || e.OccurredAtUtc < query.ToUtc))
            .Select(e => new { e.Id, ChargedTo = "Branch", BranchId = (Guid?)e.BranchId, BranchName = (string?)e.Branch.Name, e.Category, e.Amount,
                e.OccurredAtUtc, e.Description, e.PaidFromDrawer, e.CreatedByUserId, e.CreatedAtUtc, e.VoidedAtUtc, e.VoidReason, e.ConvertedToWithdrawalId, e.Number });
        var owner = db.StakeholderExpenses.AsNoTracking()
            .Where(e => query.ChargedTo != "Branch" && (query.BranchId == null || e.BranchId == query.BranchId)
                && (query.IncludeVoided || e.VoidedAtUtc == null)
                && (query.FromUtc == null || e.OccurredAtUtc >= query.FromUtc) && (query.ToUtc == null || e.OccurredAtUtc < query.ToUtc))
            .Select(e => new { e.Id, ChargedTo = "Owner", e.BranchId, BranchName = e.Branch != null ? e.Branch.Name : null, e.Category, e.Amount,
                e.OccurredAtUtc, e.Description, PaidFromDrawer = false, e.CreatedByUserId, e.CreatedAtUtc, e.VoidedAtUtc, e.VoidReason, ConvertedToWithdrawalId = (Guid?)null, e.Number });
        var all = branch.Concat(owner);
        var term = query.Search?.Trim();
        if (!string.IsNullOrEmpty(term)) { var upper = term.ToUpperInvariant(); all = all.Where(e => e.Number.Contains(upper) || e.Description.Contains(term)); }
        var count = await all.CountAsync(ct);
        var rows = await all.OrderByDescending(e => e.OccurredAtUtc).ThenBy(e => e.Id)
            .Skip((query.PageNumber - 1) * query.PageSize).Take(query.PageSize).ToListAsync(ct);
        return new(rows.Select(e => new ExpenseRegisterRowDto(e.Id, e.ChargedTo, e.BranchId, e.BranchName, e.Category, e.Amount,
            e.OccurredAtUtc, e.Description, e.PaidFromDrawer, e.CreatedByUserId, e.CreatedAtUtc, e.VoidedAtUtc, e.VoidReason,
            e.ConvertedToWithdrawalId) { Number = e.Number }).ToList(), count, query.PageNumber, query.PageSize);
    }
    public async Task<IReadOnlyList<SaleAccountingLineDto>> SaleCostsAsync(Guid branchId, Guid saleId, CancellationToken ct)
    {
        await using var snapshot = await db.Database.BeginTransactionAsync(db.Database.IsNpgsql() ? System.Data.IsolationLevel.RepeatableRead : System.Data.IsolationLevel.Serializable, ct);
        var sale = await db.SalesInvoices.AsNoTracking().Include(s => s.Lines).SingleOrDefaultAsync(s => s.Id == saleId && s.BranchId == branchId, ct)
            ?? throw new RequestException(404, "Sale not found.");
        // Preserve accounting for legacy non-restocked returns; new returns always restock.
        var returns = await db.SalesReturnLines.AsNoTracking().Where(l => l.SalesReturn.SalesInvoiceId == saleId && l.Restock)
            .Select(l => new { l.SalesInvoiceLineId, l.Quantity }).ToListAsync(ct);
        return sale.Lines.OrderBy(l => l.LineNumber).Select(l => {
            var netStock = l.Quantity - returns.Where(x => x.SalesInvoiceLineId == l.Id).Sum(x => x.Quantity);
            var costSdg = CostSdg(l.UnitCostUsdSnapshot, l.SdgPerUsdSnapshot);
            return new SaleAccountingLineDto(l.Id, l.ProductId, l.Quantity, l.ReturnedQuantity, l.UnitCostUsdSnapshot,
                l.BaselineUnitPriceSnapshot, l.SellingUnitPrice, costSdg is decimal cost ? netStock * (l.BaselineUnitPriceSnapshot - cost) : null,
                (l.Quantity - l.ReturnedQuantity) * l.SellingUnitPrice - netStock * l.BaselineUnitPriceSnapshot,
                l.PurchaseCostRecordedByUserId, l.PurchaseCostRecordedAtUtc, l.PurchaseCostReason)
            {
                StakeholderProfitUsd = l.UnitCostUsdSnapshot is decimal usd && l.BaselineUsdSnapshot is decimal baseUsd
                    ? netStock * (baseUsd - usd) : null
            };
        }).ToList();
    }
    // Inventory cost is kept in USD (BR-FIN-01); SDG reports convert it at the sale's own rate (BR-FIN-04).
    internal static decimal? CostSdg(decimal? costUsd, decimal? sdgPerUsd) =>
        costUsd is decimal usd && sdgPerUsd is decimal rate ? decimal.Round(usd * rate, 4, MidpointRounding.AwayFromZero) : null;
    private sealed class Totals
    {
        public decimal Baseline, ReturnedBaseline, Cost, BaselineUsd, CostUsd;
        public int Missing, MissingUsd;
        public void Add(int sign, decimal quantity, decimal? baselineUsd, decimal? costUsd, decimal? rate)
        {
            if (CostSdg(costUsd, rate) is decimal cost) Cost += sign * quantity * cost; else Missing++;
            if (costUsd is decimal usd && baselineUsd is decimal b) { CostUsd += sign * quantity * usd; BaselineUsd += sign * quantity * b; }
            else MissingUsd++;
        }
    }
    public async Task<StakeholderProfitDto> StakeholderProfitAsync(Guid? branchId, DateTime fromUtc, DateTime toUtc, CancellationToken ct)
    {
        if (fromUtc.Kind != DateTimeKind.Utc || toUtc.Kind != DateTimeKind.Utc || fromUtc >= toUtc || toUtc - fromUtc > TimeSpan.FromDays(366))
            throw new RequestException(400, "Use UTC dates (Z), fromUtc < toUtc, and a range of at most 366 days. The end is exclusive.");
        await using var snapshot = await db.Database.BeginTransactionAsync(db.Database.IsNpgsql() ? System.Data.IsolationLevel.RepeatableRead : System.Data.IsolationLevel.Serializable, ct);
        var branches = await db.Branches.AsNoTracking().Where(b => branchId == null || b.Id == branchId).OrderBy(b => b.Name).ToListAsync(ct);
        if (branchId is not null && branches.Count == 0) throw new RequestException(404, "Branch not found.");
        var totals = branches.ToDictionary(b => b.Id, b => new Totals());
        await foreach (var l in db.SalesInvoiceLines.AsNoTracking().Where(l => (branchId == null || l.SalesInvoice.BranchId == branchId) &&
            l.SalesInvoice.SoldAtUtc >= fromUtc && l.SalesInvoice.SoldAtUtc < toUtc)
            .Select(l => new { l.SalesInvoice.BranchId, l.Quantity, l.BaselineUnitPriceSnapshot, l.BaselineUsdSnapshot, l.UnitCostUsdSnapshot, l.SdgPerUsdSnapshot })
            .AsAsyncEnumerable().WithCancellation(ct))
        {
            var t = totals[l.BranchId]; t.Baseline += l.Quantity * l.BaselineUnitPriceSnapshot;
            t.Add(1, l.Quantity, l.BaselineUsdSnapshot, l.UnitCostUsdSnapshot, l.SdgPerUsdSnapshot);
        }
        await foreach (var l in db.SalesReturnLines.AsNoTracking().Where(l => l.Restock && (branchId == null || l.SalesReturn.BranchId == branchId) &&
            l.SalesReturn.CreatedAtUtc >= fromUtc && l.SalesReturn.CreatedAtUtc < toUtc)
            .Select(l => new { l.SalesReturn.BranchId, l.Quantity, l.SalesInvoiceLine.BaselineUnitPriceSnapshot, l.SalesInvoiceLine.BaselineUsdSnapshot,
                l.SalesInvoiceLine.UnitCostUsdSnapshot, l.SalesInvoiceLine.SdgPerUsdSnapshot })
            .AsAsyncEnumerable().WithCancellation(ct))
        {
            var t = totals[l.BranchId]; t.ReturnedBaseline += l.Quantity * l.BaselineUnitPriceSnapshot;
            t.Add(-1, l.Quantity, l.BaselineUsdSnapshot, l.UnitCostUsdSnapshot, l.SdgPerUsdSnapshot);
        }
        // BR-PRF-05: the owner margin (B − C) also counts branch damage and count shortages, charged at B to the branch net.
        foreach (var r in await db.BranchRequests.AsNoTracking().Where(x => x.BranchId != null && (branchId == null || x.BranchId == branchId) &&
                x.Status == "Approved" && (x.Kind == "Damage" || x.Kind == "Count" && x.Quantity < x.ExpectedStock) && x.Amount > 0 &&
                x.ReviewedAtUtc >= fromUtc && x.ReviewedAtUtc < toUtc)
            .Select(x => new { BranchId = x.BranchId!.Value, x.Kind, x.Quantity, x.ExpectedStock, x.Amount, x.UnitBaselineUsd, x.UnitCostUsd, x.SdgPerUsd })
            .ToListAsync(ct))
        {
            if (!totals.TryGetValue(r.BranchId, out var t)) continue;
            var lost = r.Kind == "Damage" ? r.Quantity : r.ExpectedStock - r.Quantity;
            t.Baseline += r.Amount;
            t.Add(1, lost, r.UnitBaselineUsd, r.UnitCostUsd, r.SdgPerUsd);
        }
        var rows = branches.Select(b => { var t = totals[b.Id]; return new StakeholderBranchProfitDto(b.Id, b.Name,
            t.Baseline, t.ReturnedBaseline, t.Baseline - t.ReturnedBaseline, t.Missing == 0 ? t.Cost : null,
            t.Missing == 0 ? t.Baseline - t.ReturnedBaseline - t.Cost : null, t.Missing)
            { NetPurchaseCostUsd = t.MissingUsd == 0 ? t.CostUsd : null, GrossProfitUsd = t.MissingUsd == 0 ? t.BaselineUsd - t.CostUsd : null }; }).ToList();
        var missing = rows.Sum(x => x.MissingCostEntries);
        var damage = branchId.HasValue ? 0m : (await db.BranchRequests.AsNoTracking()
            .Where(x => x.BranchId == null && x.Kind == "Damage" && x.Status == "Approved" &&
                x.ReviewedAtUtc >= fromUtc && x.ReviewedAtUtc < toUtc)
            .Select(x => x.Amount).ToListAsync(ct)).Sum();
        var corrections = branchId.HasValue ? 0m : (await db.PurchaseCorrections.AsNoTracking()
            .Where(x => x.CreatedAtUtc >= fromUtc && x.CreatedAtUtc < toUtc).Select(x => x.OwnerAdjustmentUsd).ToListAsync(ct)).Sum();
        var losses = branchId.HasValue ? [] : await db.StockTransferLines.AsNoTracking()
            .Where(l => l.ShortQuantity + l.DamagedQuantity > 0 && l.StockTransfer.ReceivedAtUtc >= fromUtc && l.StockTransfer.ReceivedAtUtc < toUtc)
            .Select(l => new { Lost = l.ShortQuantity + l.DamagedQuantity, l.UnitCostUsdSnapshot }).ToListAsync(ct);
        return new(fromUtc, toUtc, branchId, rows.Sum(x => x.NetBaselineValue), missing == 0 ? rows.Sum(x => x.NetPurchaseCost) : null,
            missing == 0 ? rows.Sum(x => x.GrossProfit) : null, missing, rows) { CentralDamage = damage, PurchaseCorrectionsUsd = corrections,
            TransferLossUsd = losses.Where(x => x.UnitCostUsdSnapshot.HasValue).Sum(x => x.Lost * x.UnitCostUsdSnapshot!.Value),
            TransferLossMissingCost = losses.Count(x => x.UnitCostUsdSnapshot is null),
            NetPurchaseCostUsd = rows.All(x => x.NetPurchaseCostUsd.HasValue) ? rows.Sum(x => x.NetPurchaseCostUsd) : null,
            GrossProfitUsd = rows.All(x => x.GrossProfitUsd.HasValue) ? rows.Sum(x => x.GrossProfitUsd) : null };
    }
}
