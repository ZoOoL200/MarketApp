using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.DTOs.Pricing;
using MarketApp.Application.Services;
using MarketApp.Domain.Entity.Pricing;
using MarketApp.Domain.Enums;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Infrastructure.Services;
public sealed class UsdPricingService(AppDbContext db)
{
    private const int MaximumRows=5000;
    private static string Hash(object value)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    private static UsdActivationDto ToDto(UsdPricingActivation a)=>new(a.ClientOperationId,a.ExchangeRateId,a.ConvertedPrices,a.ActivatedAtUtc);
    public async Task<UsdActivationStatus> StatusAsync(CancellationToken ct)
    {
        var a=await db.UsdPricingActivations.AsNoTracking().SingleOrDefaultAsync(ct);
        return new(a is not null,a is null?null:ToDto(a));
    }
    private async Task<ExchangeRate> RateAsync(CancellationToken ct)
    {
        var rate=await(from s in db.ExchangeRateStates.AsNoTracking() join r in db.ExchangeRates.AsNoTracking()
            on s.CurrentRateId equals r.Id where s.Id==1 select r).SingleOrDefaultAsync(ct);
        return rate??throw new RequestException(409,"اعتمد سعر صرف أولاً من صفحة سعر الصرف.");
    }
    private async Task<List<BranchProductPrice>> PricesAsync(bool tracking,CancellationToken ct)
    {
        var q=db.BranchProductPrices.Include(x=>x.Branch).Include(x=>x.Product).ThenInclude(x=>x.Category).AsQueryable();
        if(!tracking)q=q.AsNoTracking();
        var list=await q.OrderBy(x=>x.Id).Take(MaximumRows+1).ToListAsync(ct);
        if(list.Count>MaximumRows)throw new RequestException(409,"عدد أسعار الفروع يتجاوز 5000. يلزم ترحيل مخصص؛ لم تُعدّل أسعار.");
        return list;
    }
    private static UsdPriceRow Row(BranchProductPrice p,ExchangeRate r,bool active)
    {
        decimal? baseline=null,minimum=null,localBase=null,localMin=null;string? issue=null;
        try
        {
            baseline=active || p.BaselineUsd.HasValue?p.BaselineUsd:p.BaselineUnitPrice.HasValue?UsdPriceMath.ToUsd(p.BaselineUnitPrice.Value,r.SdgPerUsd):null;
            minimum=active || p.MinimumSellingUsd.HasValue?p.MinimumSellingUsd:p.MinimumSellingPrice.HasValue?UsdPriceMath.ToUsd(p.MinimumSellingPrice.Value,r.SdgPerUsd):null;
            localBase=baseline.HasValue?UsdPriceMath.ToSdg(baseline.Value,r.SdgPerUsd):null;
            localMin=minimum.HasValue?UsdPriceMath.ToSdg(minimum.Value,r.SdgPerUsd):null;
            if(baseline.HasValue&&minimum.HasValue&&minimum<baseline)issue="الحد الأدنى للبيع أقل من الأساس؛ صحّح السعر قبل التفعيل.";
            if(p.Revision==int.MaxValue)issue="وصل السعر إلى الحد الأقصى للإصدارات.";
        }
        catch(RequestException ex){issue=ex.Message;}
        return new(p.Id,p.BranchId,p.Branch.Name,p.ProductId,p.Product.Name,p.Product.CategoryId,p.Product.Category.Name,
            p.Revision,p.BaselineUnitPrice,p.MinimumSellingPrice,baseline,minimum,localBase,localMin,issue);
    }
    private static UsdActivationPreview Preview(ExchangeRate rate,List<BranchProductPrice> prices,bool active)
    {
        var rows=prices.Select(p=>Row(p,rate,active)).ToList();
        var hash=Hash(new{rate.Id,rate.Version,rate.SdgPerUsd,active,rows});
        return new(active,rate.Id,rate.SdgPerUsd,hash,rows,!active&&rows.All(x=>x.Issue is null));
    }
    public async Task<UsdActivationPreview> PreviewAsync(CancellationToken ct)
    {
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        return Preview(await RateAsync(ct),await PricesAsync(false,ct),await db.UsdPricingActivations.AnyAsync(ct));
    }
    public async Task<UsdActivationDto> ActivateAsync(Guid actor,ActivateUsdPricingDto request,CancellationToken ct)
    {
        if(actor==Guid.Empty||request.ClientOperationId==Guid.Empty||request.ExchangeRateId==Guid.Empty||request.PreviewHash?.Length!=64)
            throw new RequestException(400,"معرّف العملية ومعاينة الأسعار مطلوبان.");
        var hash=Hash(new{actor,request});
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var old=await db.UsdPricingActivations.AsNoTracking().SingleOrDefaultAsync(ct);
        if(old is not null)
        {
            if(old.ClientOperationId==request.ClientOperationId&&old.RequestHash==hash)return ToDto(old);
            throw new RequestException(409,"تم التفعيل مسبقاً؛ لا يمكن تحويل الأسعار مرة ثانية.");
        }
        var rate=await RateAsync(ct);var prices=await PricesAsync(true,ct);var preview=Preview(rate,prices,false);
        if(rate.Id!=request.ExchangeRateId||preview.PreviewHash!=request.PreviewHash)
            throw new RequestException(409,"تغيّرت الأسعار أو سعر الصرف منذ المعاينة. راجع معاينة جديدة.");
        if(!preview.CanActivate)throw new RequestException(409,"توجد أسعار تحتاج تصحيحاً. لم يُفعّل التحويل.");
        var now=DateTime.UtcNow;var rows=preview.Rows.ToDictionary(x=>x.Id);
        foreach(var p in prices)
        {
            var row=rows[p.Id];
            db.BranchProductPriceHistories.Add(UsdPriceMath.Apply(p,row.BaselineUsd,row.MinimumUsd,rate,actor,
                "One-time USD pricing activation; existing invoices retained.",BranchPriceChangeType.UsdActivation,now,true));
        }
        var activation=new UsdPricingActivation{ClientOperationId=request.ClientOperationId,RequestHash=hash,PreviewHash=request.PreviewHash,
            ExchangeRateId=rate.Id,ConvertedPrices=prices.Count,ActivatedAtUtc=now,ActivatedByUserId=actor};
        db.UsdPricingActivations.Add(activation);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return ToDto(activation);
    }
    private static void ValidateInput(EditUsdPriceDto request)
    {
        if (request.BaselineUsd is null && request.MinimumUsd is null ||
            string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length is < 3 or > 500 ||
            new[] { request.BaselineUsd, request.MinimumUsd }.Any(x =>
                x.HasValue && (x.Value < 0 || decimal.Round(x.Value, 12) != x.Value)))
            throw new RequestException(400, "أدخل السعر بالدولار حتى 12 منزلة عشرية وسبب التعديل.");
    }

    private async Task ApplyManualAsync(BranchProductPrice price, EditUsdPriceDto request,
        ExchangeRate rate, Guid actor, CancellationToken ct)
    {
        if (price.Revision != request.ExpectedRevision || rate.Id != request.ExchangeRateId)
            throw new RequestException(409, "تغيّر السعر أو سعر الصرف. حدّث المعاينة.");
        if ((price.BaselineUsd.HasValue || price.BaselineUnitPrice.HasValue) && request.BaselineUsd is null ||
            (price.MinimumSellingUsd.HasValue || price.MinimumSellingPrice.HasValue) && request.MinimumUsd is null)
            throw new RequestException(400, "لا يمكن إزالة سعر سبق اعتماده.");
        if (price.BaselineUsd == request.BaselineUsd && price.MinimumSellingUsd == request.MinimumUsd) return;
        var history = UsdPriceMath.Apply(price, request.BaselineUsd, request.MinimumUsd, rate, actor,
            request.Reason.Trim(), BranchPriceChangeType.UsdManual, DateTime.UtcNow, price.BaselineUsd != request.BaselineUsd);
        db.BranchProductPriceHistories.Add(history);
        await db.SaveChangesAsync(ct);
    }

    // Quantity-weighted average of the USD costs of the locations that hold the product.
    private static decimal? WeightedCost(IEnumerable<(decimal Quantity, decimal? Cost)> rows)
    {
        var held = rows.Where(r => r.Quantity > 0 && r.Cost is not null).ToList();
        var qty = held.Sum(r => r.Quantity);
        return qty == 0 ? null : held.Sum(r => r.Quantity * r.Cost!.Value) / qty;
    }

    public async Task<IReadOnlyList<PriceBoardRow>> BoardAsync(Guid branchId, string? search, CancellationToken ct)
    {
        if (!await db.Branches.AnyAsync(b => b.Id == branchId && b.IsActive, ct)) throw new RequestException(404, "الفرع غير موجود.");
        var products = db.Products.AsNoTracking().Where(p => p.IsActive);
        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term)) products = products.Where(p => p.Name.Contains(term) || p.Sku.Contains(term));
        var list = await products.OrderBy(p => p.Name).ThenBy(p => p.Id).Select(p => new { p.Id, p.Name, p.Sku }).ToListAsync(ct);
        var ids = list.Select(p => p.Id).ToArray();
        var prices = await db.BranchProductPrices.AsNoTracking().Where(x => x.BranchId == branchId && ids.Contains(x.ProductId)).ToDictionaryAsync(x => x.ProductId, ct);
        var balances = await db.StockBalances.AsNoTracking().Where(b => ids.Contains(b.ProductId) && b.InventoryLocation.IsActive)
            .Select(b => new { b.ProductId, b.InventoryLocation.BranchId, b.Quantity, b.AverageUnitCostUsd }).ToListAsync(ct);
        return list.Select(p =>
        {
            prices.TryGetValue(p.Id, out var price);
            var mine = balances.Where(b => b.ProductId == p.Id && b.BranchId == branchId).ToList();
            var central = balances.Where(b => b.ProductId == p.Id && b.BranchId == null).ToList();
            var own = WeightedCost(mine.Select(b => (b.Quantity, b.AverageUnitCostUsd)));
            var cost = own ?? WeightedCost(central.Select(b => (b.Quantity, b.AverageUnitCostUsd)));
            return new PriceBoardRow(p.Id, p.Name, p.Sku, price?.Id, price?.Revision ?? 0, price?.BaselineUnitPrice, price?.MinimumSellingPrice,
                price?.BaselineUsd, price?.MinimumSellingUsd, price?.UpdatedAtUtc, cost, own is null && cost is not null,
                mine.Sum(b => b.Quantity), balances.Where(b => b.ProductId == p.Id).Sum(b => b.Quantity));
        }).ToList();
    }

    public async Task<UsdPriceRow> EditAsync(Guid id, Guid actor, EditUsdPriceDto request, CancellationToken ct)
    {
        ValidateInput(request);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var rate = await RateAsync(ct);
        var price = await db.BranchProductPrices.Include(x => x.Branch).Include(x => x.Product).ThenInclude(x => x.Category)
            .SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new RequestException(404, "السعر غير موجود.");
        var active = await db.UsdPricingActivations.AnyAsync(ct);
        // A legacy price that blocks activation must be repairable using USD as well.
        if (!active && Row(price, rate, false).Issue is null)
            throw new RequestException(409, "فعّل التسعير بالدولار أولاً.");
        if (active && (!price.Branch.IsActive || !price.Product.IsActive))
            throw new RequestException(409, "المنتج أو الفرع غير نشط.");
        await ApplyManualAsync(price, request, rate, actor, ct);
        await tx.CommitAsync(ct);
        return Row(price, rate, active);
    }

    public async Task<UsdPriceRow> CreateAsync(Guid branchId, Guid productId, Guid actor,
        EditUsdPriceDto request, CancellationToken ct)
    {
        ValidateInput(request);
        if (request.BaselineUsd is null || request.MinimumUsd is null || request.ExpectedRevision != 0)
            throw new RequestException(400, "أدخل سعر الأساس والحد الأدنى معًا لأول تسعير في الفرع.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await db.UsdPricingActivations.AnyAsync(ct)) throw new RequestException(409, "فعّل التسعير بالدولار أولاً.");
        var rate = await RateAsync(ct);
        var branch = await db.Branches.SingleOrDefaultAsync(x => x.Id == branchId && x.IsActive, ct)
            ?? throw new RequestException(404, "الفرع غير موجود أو غير نشط.");
        var product = await db.Products.Include(x => x.Category).SingleOrDefaultAsync(x => x.Id == productId && x.IsActive, ct)
            ?? throw new RequestException(404, "المنتج غير موجود أو غير نشط.");
        if (await db.BranchProductPrices.AnyAsync(x => x.BranchId == branchId && x.ProductId == productId, ct))
            throw new RequestException(409, "سبق تسعير هذا المنتج في الفرع. حدّث المعاينة لتعديل السعر الموجود.");
        if (await db.BranchProductPrices.CountAsync(ct) >= MaximumRows)
            throw new RequestException(409, "بلغ دليل أسعار الفروع حد المعاينة المدعوم.");
        var price = new BranchProductPrice { Revision = 0, BranchId = branchId, ProductId = productId,
            Branch = branch, Product = product };
        db.BranchProductPrices.Add(price);
        await ApplyManualAsync(price, request, rate, actor, ct);
        await tx.CommitAsync(ct);
        return Row(price, rate, true);
    }

    // Shares the exchange-rate approval transaction; no partially repriced catalog.
    public async Task RepriceAsync(ExchangeRate rate,Guid actor,CancellationToken ct)
    {
        if(!await db.UsdPricingActivations.AnyAsync(ct))return;
        foreach(var p in await PricesAsync(true,ct))
            db.BranchProductPriceHistories.Add(UsdPriceMath.Apply(p,p.BaselineUsd,p.MinimumSellingUsd,rate,actor,
                "Approved exchange-rate change.",BranchPriceChangeType.ExchangeRateChange,rate.ApprovedAtUtc,false));
    }
}
