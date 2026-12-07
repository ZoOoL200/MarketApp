using System.Data;
using MarketApp.Application.DTOs.StockTransfers;
using MarketApp.Application.Services;
using MarketApp.Domain.Enums;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Infrastructure.Services;

// Finance approval of a transfer that changes owner (central → branch, branch → branch): sets the destination prices.
public sealed class TransferApprovalService(AppDbContext db)
{
    public const string PriceMessage = "أدخل أسعار جميع المنتجات بالدولار: الأساس موجب، ثم الحد الأدنى، ثم المقترح.";

    public static bool ValidPrices(IReadOnlyCollection<TransferReviewPrice> prices)
        => prices.Count <= 200 && !prices.Any(p => p is null) && prices.Select(p => p.ProductId).Distinct().Count() == prices.Count &&
           !prices.Any(p => p.BaseUsd <= 0 || p.MinimumUsd < p.BaseUsd || p.SuggestedUsd < p.MinimumUsd ||
               p.SuggestedUsd > 1000000000m || new[] { p.BaseUsd, p.MinimumUsd, p.SuggestedUsd }.Any(v => decimal.Round(v, 12) != v));

    public async Task<(int Status, string? Detail)> ApproveAsync(Guid id, Guid actor, List<TransferReviewPrice> prices, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var t = await db.StockTransfers.Include(x => x.SourceLocation).Include(x => x.DestinationLocation).Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (t is null) return (404, null);
        if (t.Status != StockTransferStatus.Draft || t.SourceLocation.BranchId == t.DestinationLocation.BranchId || t.FinanceReviewerId.HasValue)
            return (409, null);
        Guid? target = t.DestinationLocation.BranchId;
        if (t.FinalLocationId is Guid final)
        {
            target = await db.InventoryLocations.Where(l => l.Id == final && l.IsActive && l.Branch != null && l.Branch.IsActive).Select(l => l.BranchId).SingleOrDefaultAsync(ct);
            if (target is null || target == t.SourceLocation.BranchId) return (409, null);
        }
        var products = t.Lines.Select(l => l.ProductId).Distinct().ToHashSet();
        if (!ValidPrices(prices) || (target.HasValue ? !products.SetEquals(prices.Select(p => p.ProductId)) : prices.Count != 0))
            return (400, PriceMessage);
        if (target.HasValue)
        {
            var prior = await db.BranchProductPrices.Where(p => p.BranchId == target && products.Contains(p.ProductId)).ToDictionaryAsync(p => p.ProductId, ct);
            var rate = await (from s in db.ExchangeRateStates join r in db.ExchangeRates on s.CurrentRateId equals r.Id where s.Id == 1 select r).SingleOrDefaultAsync(ct);
            var byProduct = prices.ToDictionary(p => p.ProductId);
            foreach (var l in t.Lines)
            {
                var p = byProduct[l.ProductId]; var old = prior.GetValueOrDefault(l.ProductId);
                l.BaselineUsd = p.BaseUsd; l.MinimumUsd = p.MinimumUsd; l.SuggestedUsd = p.SuggestedUsd;
                l.BaselineRevisionAtCreation = old?.BaselineRevision ?? 0; l.ReviewedPriceRevision = old?.Revision ?? 0;
                l.ExchangeRateId = rate?.Id; l.BaselineUnitPrice = rate is null ? 0m : UsdPriceMath.ToSdg(p.BaseUsd, rate.SdgPerUsd);
                if (rate is not null) _ = UsdPriceMath.ToSdg(p.SuggestedUsd, rate.SdgPerUsd);
            }
        }
        t.FinanceReviewerId = actor; t.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return (200, null);
    }
}
