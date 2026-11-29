using System.Data;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.DTOs.Purchases;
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
    private static string Status(PurchaseInvoice x) => x.CurrencySnapshot is not null ? "Captured" : x.Lines.Any(l=>l.EnteredUsd.HasValue) ? "UsdOnly" : "LegacySdg";
    private static PurchaseCostSummary Summary(PurchaseInvoice x) => new(x.Id,x.Number,x.Supplier.Name,x.InvoiceDate,
        x.Status.ToString(),Status(x),x.CurrencySnapshot is null && x.Lines.Any(l=>l.EnteredUsd.HasValue) ? null : x.Lines.Sum(l=>l.Quantity*l.UnitCost),x.CurrencySnapshot?.Lines.Sum(l=>l.Quantity*l.UnitCostUsd) ?? (x.Lines.All(l=>l.EnteredUsd.HasValue) ? x.Lines.Sum(l=>l.Quantity*l.EnteredUsd!.Value) : (decimal?)null)) { FinanceApproved=x.FinanceApproved, FinanceReviewReason=x.FinanceReviewReason };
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
        if(request.PendingOnly)q=q.Where(x=>x.Status==PurchaseInvoiceStatus.Draft && x.FinanceApproved==null);
        if(!string.IsNullOrWhiteSpace(request.Search)){var search=request.Search.Trim().ToLowerInvariant();q=q.Where(x=>x.Number.ToLower().Contains(search)||x.Supplier.Name.ToLower().Contains(search));}
        var total=await q.CountAsync(ct);
        var rows=await q.OrderByDescending(x=>x.CreatedAtUtc).ThenBy(x=>x.Id).Skip((request.PageNumber-1)*request.PageSize).Take(request.PageSize).ToListAsync(ct);
        return new(rows.Select(Summary).ToList(),total,request.PageNumber,request.PageSize);
    }
    public async Task<PurchaseCostDetails> GetAsync(Guid id,CancellationToken ct) => Details(await Query().SingleOrDefaultAsync(x=>x.Id==id,ct)??throw new RequestException(404,"الفاتورة غير موجودة."));
    public async Task<PurchaseCostDetails> ReviewAsync(Guid id, Guid actor, ReviewPurchaseDto request, CancellationToken ct)
    {
        var reason=request.Reason?.Trim();
        if (request.Approve is not bool approve || (!approve && string.IsNullOrEmpty(reason)) || reason?.Length > 1000)
            throw new RequestException(400,"حدد القرار واكتب سبب إعادة الفاتورة.");
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var invoice=await db.PurchaseInvoices.SingleOrDefaultAsync(x=>x.Id==id,ct)
            ?? throw new RequestException(404,"الفاتورة غير موجودة.");
        if(invoice.FinanceApproved.HasValue)
        {
            if(invoice.FinanceApproved==approve && invoice.FinanceReviewerId==actor && invoice.FinanceReviewReason==reason)
                return await GetAsync(id,ct);
            throw new RequestException(409,"اتُخذ قرار بشأن هذه الفاتورة بالفعل.");
        }
        if(invoice.Status!=PurchaseInvoiceStatus.Draft)
            throw new RequestException(409,"يمكن مراجعة مسودة فقط.");
        invoice.FinanceApproved=approve;
        invoice.FinanceReviewerId=actor;
        invoice.FinanceReviewReason=reason;
        invoice.FinanceReviewedAtUtc=invoice.UpdatedAtUtc=DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        var result=await GetAsync(id,ct);
        await tx.CommitAsync(ct);
        return result;
    }
}
