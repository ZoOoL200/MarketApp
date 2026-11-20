using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.DTOs.Pricing;
using MarketApp.Application.Services;
using MarketApp.Domain.Entity.Pricing;
using MarketApp.Domain.Enums;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Infrastructure.Services;
public sealed class BulkPricingService(AppDbContext db)
{
    private const int MaximumRows = 5000;
    private static string Hash(object value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    private static BulkPriceReceipt Receipt(BulkPriceChange change) => JsonSerializer.Deserialize<BulkPriceReceipt>(change.ResultJson)!;
    private static void Validate(BulkPriceSelection selection)
    {
        if (selection.CategoryId == Guid.Empty || selection.BranchId == Guid.Empty || selection.Mode is not ("Percentage" or "FixedUsd"))
            throw new RequestException(400, "حدد نطاقاً صحيحاً وطريقة Percentage أو FixedUsd.");
        if (selection.Mode == "Percentage" && (selection.Value <= -100 || selection.Value > 10000 || selection.Value == 0 || decimal.Round(selection.Value, 4) != selection.Value))
            throw new RequestException(400, "النسبة أكبر من -100 وحتى 10000، غير صفرية وبحد أقصى 4 منازل عشرية.");
        if (selection.Mode == "FixedUsd" && (selection.Value < 0 || selection.Value > 1000000000000000m || decimal.Round(selection.Value, 12) != selection.Value))
            throw new RequestException(400, "أدخل سعراً بالدولار غير سالب بحد أقصى 12 منزلة عشرية.");
    }
    public async Task<BulkPriceOptions> OptionsAsync(CancellationToken ct)
    {
        var q = db.BranchProductPrices.AsNoTracking().Where(p => p.Branch.IsActive && p.Product.IsActive);
        var categories = await q.Select(p => new { Id = p.Product.CategoryId, p.Product.Category.Name }).Distinct().OrderBy(x => x.Name).ToListAsync(ct);
        var branches = await q.Select(p => new { Id = p.BranchId, p.Branch.Name }).Distinct().OrderBy(x => x.Name).ToListAsync(ct);
        return new(categories.Select(x => new BulkPriceOption(x.Id, x.Name)).ToList(), branches.Select(x => new BulkPriceOption(x.Id, x.Name)).ToList());
    }
    private async Task<ExchangeRate> RateAsync(CancellationToken ct)
    {
        if (!await db.UsdPricingActivations.AnyAsync(ct)) throw new RequestException(409, "فعّل التسعير بالدولار أولاً.");
        return await (from s in db.ExchangeRateStates.AsNoTracking() join r in db.ExchangeRates.AsNoTracking()
            on s.CurrentRateId equals r.Id where s.Id == 1 select r).SingleOrDefaultAsync(ct)
            ?? throw new RequestException(409, "لا يوجد سعر صرف معتمد.");
    }
    private async Task<List<BranchProductPrice>> PricesAsync(BulkPriceSelection selection, bool tracking, CancellationToken ct)
    {
        var q = db.BranchProductPrices.Include(p => p.Branch).Include(p => p.Product).ThenInclude(p => p.Category)
            .Where(p => p.Branch.IsActive && p.Product.IsActive);
        if (selection.CategoryId.HasValue) q = q.Where(p => p.Product.CategoryId == selection.CategoryId);
        if (selection.BranchId.HasValue) q = q.Where(p => p.BranchId == selection.BranchId);
        if (!tracking) q = q.AsNoTracking();
        var prices = await q.OrderBy(p => p.Id).Take(MaximumRows + 1).ToListAsync(ct);
        if (prices.Count > MaximumRows) throw new RequestException(409, "يتجاوز النطاق 5000 سعر فرع. اختر تصنيفاً أو فرعاً أصغر؛ لم يُعدّل أي سعر.");
        return prices;
    }
    private static BulkPriceRow Row(BranchProductPrice p, BulkPriceSelection selection, ExchangeRate rate)
    {
        decimal? next = null, local = null; string? issue = null;
        try
        {
            if (!p.BaselineUsd.HasValue) issue = "سعر الأساس بالدولار غير محدد؛ أكمله قبل التعديل الجماعي.";
            if (selection.Mode == "FixedUsd") next = selection.Value;
            else if (p.MinimumSellingUsd.HasValue) next = decimal.Round(p.MinimumSellingUsd.Value * (1 + selection.Value / 100m), 12, MidpointRounding.AwayFromZero);
            else issue = "سعر البيع الحالي غير محدد؛ استخدم سعراً موحداً أو أكمله أولاً.";
            if (next.HasValue)
            {
                if (selection.Mode == "Percentage" && p.MinimumSellingUsd > 0 && next == 0) issue = "السعر أصغر من دقة الدولار المدعومة.";
                local = UsdPriceMath.ToSdg(next.Value, rate.SdgPerUsd);
                if (p.BaselineUsd.HasValue && next < p.BaselineUsd) issue = "سعر البيع المقترح أقل من سعر الأساس.";
            }
            if (next != p.MinimumSellingUsd && p.Revision == int.MaxValue) issue = "وصل السعر إلى الحد الأقصى للإصدارات.";
        }
        catch (RequestException ex) { issue = ex.Message; }
        catch (OverflowException) { issue = "السعر المقترح يتجاوز النطاق المدعوم."; }
        return new(p.Id, p.ProductId, p.Product.Name, p.Product.CategoryId, p.Product.Category.Name, p.BranchId,
            p.Branch.Name, p.Revision, p.BaselineUsd, p.MinimumSellingUsd, p.MinimumSellingPrice,
            next, local, next.HasValue && next != p.MinimumSellingUsd, issue);
    }
    private static BulkPricePreview Preview(BulkPriceSelection selection, ExchangeRate rate, List<BranchProductPrice> prices)
    {
        var rows = prices.Select(p => Row(p, selection, rate)).ToList(); var changed = rows.Count(r => r.Changed);
        return new(rate.Id, rate.SdgPerUsd, Hash(new { selection, rate.Id, rate.Version, rate.SdgPerUsd, rows }),
            rows, changed, changed > 0 && rows.All(r => r.Issue is null));
    }
    public async Task<BulkPricePreview> PreviewAsync(BulkPriceSelection selection, CancellationToken ct)
    {
        Validate(selection);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        return Preview(selection, await RateAsync(ct), await PricesAsync(selection, false, ct));
    }
    public async Task<BulkPriceReceipt> ApplyAsync(Guid actor, ApplyBulkPricesDto request, CancellationToken ct)
    {
        Validate(request.Selection);
        if (actor == Guid.Empty || request.ClientOperationId == Guid.Empty || request.ExchangeRateId == Guid.Empty || request.PreviewHash?.Length != 64 || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length is < 3 or > 400)
            throw new RequestException(400, "المعاينة ومعرّف العملية وسبب واضح للتعديل مطلوبة.");
        var hash = Hash(new { actor, request });
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var existing = await db.BulkPriceChanges.AsNoTracking().SingleOrDefaultAsync(x => x.Id == request.ClientOperationId, ct);
        if (existing is not null)
        {
            if (existing.RequestHash == hash) return Receipt(existing);
            throw new RequestException(409, "معرّف العملية مستخدم لطلب آخر. لا تغيّر بيانات الطلب عند إعادة إرساله.");
        }
        if (!await db.Users.AnyAsync(u => u.Id == actor && u.IsActive, ct)) throw new RequestException(403, "الحساب غير متاح.");
        var rate = await RateAsync(ct); var prices = await PricesAsync(request.Selection, true, ct);
        var preview = Preview(request.Selection, rate, prices);
        if (rate.Id != request.ExchangeRateId || preview.PreviewHash != request.PreviewHash)
            throw new RequestException(409, "تغيّر سعر الصرف أو الأسعار أو نطاق المنتجات. أعد المعاينة قبل التأكيد.");
        var belowFloor = preview.Rows.FirstOrDefault(r => r.NewMinimumUsd.HasValue && r.BaselineUsd.HasValue && r.NewMinimumUsd < r.BaselineUsd);
        if (belowFloor is not null) throw new PriceFloorException(belowFloor.BranchId, belowFloor.ProductId);
        if (!preview.CanApply) throw new RequestException(409, "لا يوجد تعديل قابل للاعتماد أو توجد أسعار تحتاج مراجعة. لم يُعدّل أي سعر.");
        var now = DateTime.UtcNow; var rows = preview.Rows.Where(r => r.Changed).ToDictionary(r => r.PriceId);
        foreach (var price in prices.Where(p => rows.ContainsKey(p.Id)))
            db.BranchProductPriceHistories.Add(UsdPriceMath.Apply(price, price.BaselineUsd, rows[price.Id].NewMinimumUsd,
                rate, actor, $"Bulk {request.ClientOperationId}: {request.Reason.Trim()}", BranchPriceChangeType.UsdManual, now, false));
        var receipt = new BulkPriceReceipt(request.ClientOperationId, now, actor, rate.Id, rate.SdgPerUsd, request.Selection, request.Reason.Trim(), preview.ChangedCount, preview.Rows);
        db.BulkPriceChanges.Add(new() { Id = request.ClientOperationId, AppliedByUserId = actor, AppliedAtUtc = now, ExchangeRateId = rate.Id,
            RequestHash = hash, PreviewHash = request.PreviewHash, MatchedCount = preview.Rows.Count, ChangedCount = preview.ChangedCount,
            Reason = request.Reason.Trim(), ResultJson = JsonSerializer.Serialize(receipt) });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return receipt;
    }
    public async Task<BulkPriceReceipt> GetAsync(Guid id, CancellationToken ct) => Receipt(
        await db.BulkPriceChanges.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)
        ?? throw new RequestException(404, "لم تُسجل عملية بهذا المعرّف. قد تكون العملية قيد التنفيذ؛ أعد التحقق أو أرسل الطلب نفسه."));
    public async Task<PagedResult<BulkPriceSummary>> ListAsync(int page, CancellationToken ct)
    {
        if (page < 1 || page > 1000000) throw new RequestException(400, "رقم الصفحة غير صحيح.");
        var q = db.BulkPriceChanges.AsNoTracking(); var count = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(x => x.AppliedAtUtc).ThenByDescending(x => x.Id).Skip((page - 1) * 25).Take(25)
            .Select(x => new BulkPriceSummary(x.Id, x.AppliedAtUtc, x.AppliedByUserId, x.MatchedCount, x.ChangedCount, x.Reason)).ToListAsync(ct);
        return new(rows, count, page, 25);
    }
}
