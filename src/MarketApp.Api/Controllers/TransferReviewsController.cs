using System.Data;
using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.StockTransfers;
using MarketApp.Application.Services;
using MarketApp.Domain.Entity.Inventory;
using MarketApp.Domain.Enums;
using MarketApp.Infrastructure.Persistence;
using MarketApp.Infrastructure.Services;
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
             t.SourceLocation.BranchId!=null && t.DestinationLocation.BranchId!=null && t.SourceLocation.BranchId!=t.DestinationLocation.BranchId ||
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
        // The destination branch's current prices prefill the review, so finance does not type them twice.
        var finalBranches=await db.InventoryLocations.Where(l=>ids.Contains(l.Id)).ToDictionaryAsync(l=>l.Id,l=>l.BranchId,ct);
        Guid? Target(Domain.Entity.Inventory.StockTransfer t)=>t.FinalLocationId is Guid f?finalBranches.GetValueOrDefault(f):t.DestinationLocation.BranchId;
        var targets=batch.Select(Target).Where(b=>b.HasValue).Select(b=>b!.Value).Distinct().ToList();
        var current=(await db.BranchProductPrices.AsNoTracking().Where(p=>targets.Contains(p.BranchId)&&productIds.Contains(p.ProductId))
            .Select(p=>new{p.BranchId,p.ProductId,p.BaselineUsd,p.MinimumSellingUsd}).ToListAsync(ct))
            .ToDictionary(p=>(p.BranchId,p.ProductId));
        var items=batch.Select(t=>new TransferReviewRow(t.Id,t.Number,t.SourceLocation.Name,t.DestinationLocation.Name,
            t.FinalLocationId is Guid f?names.GetValueOrDefault(f):null,t.DestinationLocation.BranchId!=null || t.FinalLocationId!=null,
            t.Lines.GroupBy(l=>l.ProductId).Select(g=>new TransferReviewLine(g.Key,g.First().Product.Name,g.Sum(l=>l.Quantity), costs.GetValueOrDefault(g.Key),
                Target(t) is Guid b && current.TryGetValue((b,g.Key),out var cp)?cp.BaselineUsd:null,
                Target(t) is Guid b2 && current.TryGetValue((b2,g.Key),out var cp2)?cp2.MinimumSellingUsd:null)).ToList())).ToList();
        return Ok(new PagedResult<TransferReviewRow>(items,count,page,10));
    }

    [HttpPost("{id:guid}/finance"), Authorize(Policy="AuthenticatedUser",Roles=AppRoles.FinanceManager)]
    public async Task<IActionResult> Finance(Guid id, List<TransferReviewPrice> prices, [FromServices] TransferApprovalService approvals, CancellationToken ct)
    {
        if(!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out var actor))return Unauthorized();
        var (status,detail)=await approvals.ApproveAsync(id,actor,prices,ct);
        return status switch { 200=>Ok(new {approved=true}), 404=>NotFound(), 409=>Conflict(), _=>Problem(statusCode:status,detail:detail) };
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
