using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.DTOs.Purchases;
using MarketApp.Application.Services;
using MarketApp.Domain.Entity.Purchasing;
using MarketApp.Domain.Enums;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Infrastructure.Services;
public sealed class PurchaseCurrencyService(AppDbContext db)
{
    private IQueryable<PurchaseInvoice> Query() => db.PurchaseInvoices.AsNoTracking()
        .Include(x=>x.Supplier).Include(x=>x.Lines).ThenInclude(x=>x.Product)
        .Include(x=>x.CurrencySnapshot).ThenInclude(x=>x!.Lines);
    private static string Status(PurchaseInvoice x) => !x.RequiresCurrencySnapshot ? "LegacySdg" : x.CurrencySnapshot is null ? "PendingApproval" : "Captured";
    private static PurchaseCostSummary Summary(PurchaseInvoice x) => new(x.Id,x.Number,x.Supplier.Name,x.InvoiceDate,
        x.Status.ToString(),Status(x),x.CurrencySnapshot is null && x.Lines.Any(l=>l.EnteredUsd.HasValue) ? null : x.Lines.Sum(l=>l.Quantity*l.UnitCost),x.CurrencySnapshot?.Lines.Sum(l=>l.Quantity*l.UnitCostUsd) ?? (x.Lines.All(l=>l.EnteredUsd.HasValue) ? x.Lines.Sum(l=>l.Quantity*l.EnteredUsd!.Value) : (decimal?)null));
    private static PurchaseCostDetails Details(PurchaseInvoice invoice)
    {
        var snapshot=invoice.CurrencySnapshot;var costs=snapshot?.Lines.ToDictionary(x=>x.PurchaseInvoiceLineId);
        return new(Summary(invoice),snapshot?.SdgPerUsd,snapshot?.Source.ToString(),snapshot?.ExchangeRateId,
            snapshot?.CapturedAtUtc,snapshot?.ApprovedByUserId,snapshot?.Reason,snapshot?.ClientOperationId,
            invoice.Lines.OrderBy(x=>x.LineNumber).Select(x=>new PurchaseCostLine(x.Id,x.LineNumber,x.ProductId,
                x.Product.Name,x.Quantity,snapshot is null && x.EnteredUsd.HasValue ? null : x.UnitCost,costs is not null&&costs.TryGetValue(x.Id,out var cost)?cost.UnitCostUsd:x.EnteredUsd)).ToList());
    }
    public async Task<PagedResult<PurchaseCostSummary>> ListAsync(PurchaseCostQuery request,CancellationToken ct)
    {
        if(request.PageNumber is <1 or >1000000||request.PageSize is <1 or >100||request.Search?.Length>100||request.From>request.To)
            throw new RequestException(400,"راجع فترة البحث ورقم الصفحة وحجمها.");
        var q=Query();
        if(request.From.HasValue)q=q.Where(x=>x.InvoiceDate>=request.From.Value);
        if(request.To.HasValue)q=q.Where(x=>x.InvoiceDate<=request.To.Value);
        if(request.PendingOnly)q=q.Where(x=>x.RequiresCurrencySnapshot&&x.CurrencySnapshot==null);
        if(!string.IsNullOrWhiteSpace(request.Search)){var search=request.Search.Trim().ToLowerInvariant();q=q.Where(x=>x.Number.ToLower().Contains(search)||x.Supplier.Name.ToLower().Contains(search));}
        var total=await q.CountAsync(ct);
        var rows=await q.OrderByDescending(x=>x.CreatedAtUtc).ThenBy(x=>x.Id).Skip((request.PageNumber-1)*request.PageSize).Take(request.PageSize).ToListAsync(ct);
        return new(rows.Select(Summary).ToList(),total,request.PageNumber,request.PageSize);
    }
    public async Task<PurchaseCostDetails> GetAsync(Guid id,CancellationToken ct) => Details(await Query().SingleOrDefaultAsync(x=>x.Id==id,ct)??throw new RequestException(404,"الفاتورة غير موجودة."));
    public async Task<PurchaseCostDetails> ApproveAsync(Guid id,Guid actor,ApprovePurchaseCurrencyDto request,CancellationToken ct)
    {
        if(actor==Guid.Empty||request.ClientOperationId==Guid.Empty||request.SdgPerUsd<=0||request.SdgPerUsd>1000000000m||decimal.Round(request.SdgPerUsd,6)!=request.SdgPerUsd||string.IsNullOrWhiteSpace(request.Reason)||request.Reason.Trim().Length is <3 or >1000)
            throw new RequestException(400,"أدخل سعر الصرف الفعلي الموجب حتى 6 منازل وسبب الاعتماد (3–1000 حرف).");
        var hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{id,actor,request})));
        await using var transaction=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var invoice=await db.PurchaseInvoices.Include(x=>x.Supplier).Include(x=>x.Lines).ThenInclude(x=>x.Product)
            .Include(x=>x.CurrencySnapshot).ThenInclude(x=>x!.Lines).SingleOrDefaultAsync(x=>x.Id==id,ct)??throw new RequestException(404,"الفاتورة غير موجودة.");
        if(invoice.CurrencySnapshot is {} previous){if(previous.ClientOperationId==request.ClientOperationId&&previous.RequestHash==hash)return Details(invoice);throw new RequestException(409,"سعر الفاتورة محفوظ بالفعل؛ لا يمكن استبداله بسعر آخر.");}
        if(!invoice.RequiresCurrencySnapshot||invoice.Status!=PurchaseInvoiceStatus.Draft)throw new RequestException(409,"هذه الفاتورة ليست مسودة تنتظر اعتماد العملة. لا نحول فواتير ما قبل التفعيل.");
        if(!await db.Users.AnyAsync(x=>x.Id==actor&&x.IsActive,ct))throw new RequestException(409,"حساب المعتمد غير متاح.");
        foreach (var line in invoice.Lines.Where(l => l.EnteredUsd.HasValue))
            line.UnitCost = UsdPriceMath.ToSdg(line.EnteredUsd!.Value, request.SdgPerUsd);
        invoice.CurrencySnapshot=PurchaseCurrencyCapture.Create(invoice,request.SdgPerUsd,PurchaseRateSource.HistoricalManual,DateTime.UtcNow,
            approvedBy:actor,reason:request.Reason.Trim(),operationId:request.ClientOperationId,requestHash:hash);
        // Explicitly add the new graph; immutable child GUIDs must never be attached as updates.
        db.PurchaseCurrencySnapshots.Add(invoice.CurrencySnapshot);
        await db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);return Details(invoice);
    }
}
