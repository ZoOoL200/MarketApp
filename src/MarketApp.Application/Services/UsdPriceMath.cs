using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.Persistence.Contracts;
using MarketApp.Domain.Entity.Pricing;
using MarketApp.Domain.Enums;
namespace MarketApp.Application.Services;
public static class UsdPriceMath
{
    public const decimal MaximumLocalPrice = 1000000000m;
    public static decimal ToUsd(decimal sdg, decimal rate)
    {
        if(sdg<0||sdg>MaximumLocalPrice||rate<=0)throw new RequestException(409,"السعر أو سعر الصرف خارج النطاق المدعوم.");
        var usd=decimal.Round(sdg/rate,12,MidpointRounding.AwayFromZero);
        if(sdg>0&&usd==0)throw new RequestException(409,"السعر أصغر من دقة الدولار المدعومة.");
        return usd;
    }
    public static decimal ToSdg(decimal usd, decimal rate)
    {
        if(usd<0||rate<=0||usd>MaximumLocalPrice/rate)throw new RequestException(409,"تحويل السعر يتجاوز الحد المدعوم: مليار جنيه للوحدة.");
        var sdg=decimal.Round(usd*rate,4,MidpointRounding.AwayFromZero);
        if(usd>0&&sdg==0)throw new RequestException(409,"السعر أصغر من دقة الجنيه المدعومة.");
        return sdg;
    }
    public static async Task<ExchangeRate?> ActiveRateAsync(IUnitOfWork work,CancellationToken ct)
    {
        if(!await work.UsdPricingActivations.AnyAsync(x=>x.Id==1,ct))return null;
        var state=await work.ExchangeRateStates.FindAsync(x=>x.Id==1,cancellationToken:ct)
            ??throw new ConflictException("سجل سعر الصرف غير متاح.");
        return await work.ExchangeRates.FindAsync(x=>x.Id==state.CurrentRateId,cancellationToken:ct)
            ??throw new ConflictException("سعر الصرف المعتمد غير متاح.");
    }
    public static BranchProductPriceHistory Apply(BranchProductPrice p,decimal? baselineUsd,decimal? minimumUsd,
        ExchangeRate rate,Guid? actor,string reason,BranchPriceChangeType kind,DateTime now,bool baselineChanged)
    {
        if(p.Revision==int.MaxValue)throw new ConflictException("بلغ السعر الحد الأقصى للإصدارات.");
        if(baselineUsd.HasValue&&minimumUsd.HasValue&&minimumUsd<baselineUsd)throw new PriceFloorException(p.BranchId,p.ProductId);
        var baseline=baselineUsd.HasValue?ToSdg(baselineUsd.Value,rate.SdgPerUsd):(decimal?)null;
        var minimum=minimumUsd.HasValue?ToSdg(minimumUsd.Value,rate.SdgPerUsd):(decimal?)null;
        var h=new BranchProductPriceHistory{BranchProductPrice=p,BranchProductPriceId=p.Id,
            OldBaselineUnitPrice=p.BaselineUnitPrice,OldMinimumSellingPrice=p.MinimumSellingPrice,
            NewBaselineUnitPrice=baseline,NewMinimumSellingPrice=minimum,
            BaselineUsd=baselineUsd,MinimumSellingUsd=minimumUsd,ExchangeRateId=rate.Id,SdgPerUsd=rate.SdgPerUsd,
            ChangedByUserId=actor,Reason=reason,ChangeType=kind,ChangedAtUtc=now<p.UpdatedAtUtc?p.UpdatedAtUtc:now};
        p.BaselineUsd=baselineUsd;p.MinimumSellingUsd=minimumUsd;p.ExchangeRateId=rate.Id;p.SdgPerUsd=rate.SdgPerUsd;
        p.BaselineUnitPrice=baseline;p.MinimumSellingPrice=minimum;p.Revision++;
        // FX alone must not invalidate an in-transit USD baseline agreement.
        if(baselineChanged&&baseline.HasValue)p.BaselineRevision=p.Revision;
        p.UpdatedAtUtc=h.ChangedAtUtc;h.Revision=p.Revision;return h;
    }
}
