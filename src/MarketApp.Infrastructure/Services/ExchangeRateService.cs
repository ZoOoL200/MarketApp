using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.DTOs.Pricing;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Domain.Entity.Pricing;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Infrastructure.Services;
public sealed class ExchangeRateService(AppDbContext db)
{
    public async Task<CurrentExchangeRateDto> CurrentAsync(CancellationToken ct)
    {
        // One query keeps the pointer and version consistent.
        var state=await db.ExchangeRateStates.AsNoTracking().Where(s=>s.Id==1)
            .Select(s=>new { s.Version, Rate=db.ExchangeRates.FirstOrDefault(r=>r.Id==s.CurrentRateId) }).SingleAsync(ct);
        return new(state.Version,state.Rate is null?null:ToDto(state.Rate),await db.UsdPricingActivations.AnyAsync(ct));
    }

    public async Task<ExchangeRateDto> ApproveAsync(Guid actor,ApproveExchangeRateDto request,CancellationToken ct)
    {
        if(actor==Guid.Empty||request.ClientOperationId==Guid.Empty||request.ExpectedVersion<0||request.SdgPerUsd<=0||request.SdgPerUsd>1000000000m||decimal.Round(request.SdgPerUsd,6)!=request.SdgPerUsd)
            throw new RequestException(400,"أدخل معرّف عملية وسعر صرف موجباً حتى ست منازل عشرية، بقيمة لا تتجاوز مليار جنيه لكل دولار.");
        if(string.IsNullOrWhiteSpace(request.Reason)||request.Reason.Trim().Length is <3 or >1000)
            throw new RequestException(400,"أدخل سبب الاعتماد من 3 إلى 1000 حرف.");

        var hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { actor,request })));
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var previous=await db.ExchangeRates.AsNoTracking().SingleOrDefaultAsync(r=>r.ClientOperationId==request.ClientOperationId,ct);
        if(previous is not null)
        {
            if(previous.RequestHash!=hash)throw new RequestException(409,"معرّف العملية استُخدم لبيانات مختلفة.");
            return ToDto(previous);
        }
        var state=await db.ExchangeRateStates.SingleAsync(x=>x.Id==1,ct);
        if(state.Version!=request.ExpectedVersion)throw new RequestException(409,"اعتمد مستخدم آخر سعراً جديداً. حدّث السعر وراجعه قبل إعادة الاعتماد.");
        if(state.Version==int.MaxValue)throw new RequestException(409,"بلغ السجل الحد الأقصى للإصدارات.");
        var actorName=await db.Users.Where(x=>x.Id==actor&&x.IsActive).Select(x=>x.FullName).SingleOrDefaultAsync(ct)
            ?? throw new RequestException(409,"حساب المعتمد غير متاح.");
        var rate=new ExchangeRate
        {
            ClientOperationId=request.ClientOperationId,RequestHash=hash,Version=state.Version+1,
            SdgPerUsd=request.SdgPerUsd,ApprovedByUserId=actor,ApprovedByName=actorName,ApprovedAtUtc=DateTime.UtcNow,Reason=request.Reason.Trim()
        };
        db.ExchangeRates.Add(rate);
        await new UsdPricingService(db).RepriceAsync(rate,actor,ct);
        state.CurrentRateId=rate.Id;
        state.Version=rate.Version;
        // Approval, pointer, audit and outbox commit atomically.
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ToDto(rate);
    }

    public async Task<ExchangeRateOperationDto> OperationAsync(Guid operationId,CancellationToken ct)
    {
        var rate=await db.ExchangeRates.AsNoTracking().SingleOrDefaultAsync(x=>x.ClientOperationId==operationId,ct);
        return new(rate is null?null:ToDto(rate));
    }

    public async Task<PagedResult<ExchangeRateDto>> HistoryAsync(PageQuery page,CancellationToken ct)
    {
        if(page.PageNumber is <1 or >1000000||page.PageSize is <1 or >100)throw new RequestException(400,"رقم الصفحة أو حجمها غير صحيح.");
        var q=db.ExchangeRates.AsNoTracking();
        var count=await q.CountAsync(ct);
        var items=await q.OrderByDescending(x=>x.Version).Skip((page.PageNumber-1)*page.PageSize).Take(page.PageSize).ToListAsync(ct);
        return new(items.Select(ToDto).ToList(),count,page.PageNumber,page.PageSize);
    }
    private static ExchangeRateDto ToDto(ExchangeRate r)=>new(r.Id,r.ClientOperationId,r.Version,r.SdgPerUsd,r.ApprovedAtUtc,r.ApprovedByUserId,r.ApprovedByName,r.Reason);
}
