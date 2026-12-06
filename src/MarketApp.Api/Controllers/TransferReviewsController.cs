using System.Data;
using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.StockTransfers;
using MarketApp.Application.Services;
using MarketApp.Domain.Entity.Inventory;
using MarketApp.Domain.Enums;
using MarketApp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Api.Controllers;

[ApiController, Route("api/transfer-reviews")]
[Authorize(Policy="AuthenticatedUser", Roles=AppRoles.FinanceManager+","+AppRoles.WarehouseOperator)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class TransferReviewsController(AppDbContext db) : ControllerBase
{
    [HttpGet("{stage}")]
    public async Task<IActionResult> Pending(string stage, [FromQuery] int page=1, CancellationToken ct=default)
    {
        if (stage is not ("finance" or "central") || page is <1 or >1000000) return BadRequest();
        bool finance=stage=="finance";
        if (!User.IsInRole(finance?AppRoles.FinanceManager:AppRoles.WarehouseOperator)) return Forbid();
        var q=db.StockTransfers.AsNoTracking().Where(t=>t.Status==StockTransferStatus.Draft &&
            (t.SourceLocation.BranchId==null && t.DestinationLocation.BranchId!=null ||
             t.SourceLocation.BranchId!=null && t.DestinationLocation.BranchId==null && t.FinalLocationId!=null));
        q=finance?q.Where(t=>t.FinanceReviewerId==null):q.Where(t=>t.FinanceReviewerId!=null &&
            t.DestinationLocation.BranchId==null && t.CentralReviewerId==null);
        var count=await q.CountAsync(ct);
        var batch=await q.Include(t=>t.SourceLocation).Include(t=>t.DestinationLocation).Include(t=>t.Lines).ThenInclude(l=>l.Product)
            .OrderBy(t=>t.CreatedAtUtc).ThenBy(t=>t.Id).Skip((page-1)*10).Take(10).ToListAsync(ct);
        var ids=batch.Where(t=>t.FinalLocationId.HasValue).Select(t=>t.FinalLocationId!.Value).ToArray();
        var names=await db.InventoryLocations.Where(l=>ids.Contains(l.Id)).ToDictionaryAsync(l=>l.Id,l=>l.Name,ct);
        var productIds = batch.SelectMany(t => t.Lines).Select(l => l.ProductId).Distinct().ToList();
        var costs = new Dictionary<Guid, decimal?>();
        if (finance)
        {
            costs = await db.PurchaseInvoiceLines.AsNoTracking()
                .Where(l => productIds.Contains(l.ProductId) && l.PurchaseInvoice.ReceivedAtUtc != null)
                .GroupBy(l => l.ProductId)
                .Select(g => new { Id = g.Key, Price = g.OrderByDescending(l => l.PurchaseInvoice.ReceivedAtUtc)
                    .ThenByDescending(l => l.PurchaseInvoiceId).ThenByDescending(l => l.LineNumber)
                    .Select(l => (decimal?)l.UnitCostUsd).First() })
                .ToDictionaryAsync(l => l.Id, l => l.Price, ct);
        }
        var items=batch.Select(t=>new TransferReviewRow(t.Id,t.Number,t.SourceLocation.Name,t.DestinationLocation.Name,
            t.FinalLocationId is Guid f?names.GetValueOrDefault(f):null,t.DestinationLocation.BranchId!=null || t.FinalLocationId!=null,
            t.Lines.GroupBy(l=>l.ProductId).Select(g=>new TransferReviewLine(g.Key,g.First().Product.Name,g.Sum(l=>l.Quantity), costs.GetValueOrDefault(g.Key))).ToList())).ToList();
        return Ok(new PagedResult<TransferReviewRow>(items,count,page,10));
    }

    [HttpPost("{id:guid}/finance"), Authorize(Policy="AuthenticatedUser",Roles=AppRoles.FinanceManager)]
    public async Task<IActionResult> Finance(Guid id, List<TransferReviewPrice> prices,CancellationToken ct)
    {
        if(!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out var actor))return Unauthorized();
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var t=await db.StockTransfers.Include(x=>x.SourceLocation).Include(x=>x.DestinationLocation).Include(x=>x.Lines).SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(t is null)return NotFound();
        if(t.Status!=StockTransferStatus.Draft || t.SourceLocation.BranchId==t.DestinationLocation.BranchId || t.FinanceReviewerId.HasValue)
            return Conflict();
        Guid? target=t.DestinationLocation.BranchId;
        if(t.FinalLocationId is Guid final)
        {
            target=await db.InventoryLocations.Where(l=>l.Id==final && l.IsActive && l.Branch!=null && l.Branch.IsActive).Select(l=>l.BranchId).SingleOrDefaultAsync(ct);
            if(target is null || target==t.SourceLocation.BranchId)return Conflict();
        }
        var products=t.Lines.Select(l=>l.ProductId).Distinct().ToHashSet();
        if(prices.Count>200 || prices.Any(p=>p is null) || prices.Select(p=>p.ProductId).Distinct().Count()!=prices.Count ||
            (target.HasValue?!products.SetEquals(prices.Select(p=>p.ProductId)):prices.Count!=0) ||
            prices.Any(p=>p.BaseUsd<=0 || p.MinimumUsd<p.BaseUsd || p.SuggestedUsd<p.MinimumUsd ||
                p.SuggestedUsd>1000000000m || new[]{p.BaseUsd,p.MinimumUsd,p.SuggestedUsd}.Any(v=>decimal.Round(v,12)!=v)))
            return Problem(statusCode:400,detail:"أدخل أسعار جميع المنتجات بالدولار: الأساس موجب، ثم الحد الأدنى، ثم المقترح.");
        if(target.HasValue)
        {
            var prior=await db.BranchProductPrices.Where(p=>p.BranchId==target && products.Contains(p.ProductId)).ToDictionaryAsync(p=>p.ProductId,ct);
            var rate=await (from s in db.ExchangeRateStates join r in db.ExchangeRates on s.CurrentRateId equals r.Id where s.Id==1 select r).SingleOrDefaultAsync(ct);
            var byProduct=prices.ToDictionary(p=>p.ProductId);
            foreach(var l in t.Lines)
            {
                var p=byProduct[l.ProductId];var old=prior.GetValueOrDefault(l.ProductId);
                l.BaselineUsd=p.BaseUsd;l.MinimumUsd=p.MinimumUsd;l.SuggestedUsd=p.SuggestedUsd;
                l.BaselineRevisionAtCreation=old?.BaselineRevision??0;l.ReviewedPriceRevision=old?.Revision??0;
                l.ExchangeRateId=rate?.Id;l.BaselineUnitPrice=rate is null?0m:UsdPriceMath.ToSdg(p.BaseUsd,rate.SdgPerUsd);
                if(rate is not null) _=UsdPriceMath.ToSdg(p.SuggestedUsd,rate.SdgPerUsd);
            }
        }
        t.FinanceReviewerId=actor;t.UpdatedAtUtc=DateTime.UtcNow;
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return Ok(new {approved=true});
    }

    [HttpPost("{id:guid}/central"), Authorize(Policy="AuthenticatedUser",Roles=AppRoles.WarehouseOperator)]
    public async Task<IActionResult> Central(Guid id,CancellationToken ct)
    {
        if(!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out var actor))return Unauthorized();
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var t=await db.StockTransfers.Include(t=>t.SourceLocation).Include(t=>t.DestinationLocation).SingleOrDefaultAsync(t=>t.Id==id,ct);
        if(t is null || t.DestinationLocation.BranchId!=null || t.SourceLocation.BranchId==null)return NotFound();
        if(t.Status!=StockTransferStatus.Draft || t.FinanceReviewerId==null || t.CentralReviewerId!=null)return Conflict();
        t.CentralReviewerId=actor;t.UpdatedAtUtc=DateTime.UtcNow;
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return Ok(new {approved=true});
    }
}
