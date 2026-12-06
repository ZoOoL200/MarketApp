using MarketApp.Application.Common.Security;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Controllers;
[ApiController,Route("api/finance"),Authorize(Policy="AuthenticatedUser",Roles=AppRoles.FinanceManager)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class FinanceReportsController(AppDbContext db,IAccountingQueries accounting):ControllerBase
{
 [HttpGet("branch-choices")]public async Task<IActionResult> BranchChoices([FromQuery]MarketApp.Application.DTOs.Branches.BranchQueryDto q,CancellationToken ct){
 var rows=db.Branches.AsNoTracking();
 if(q.IsActive is bool active) rows=rows.Where(b=>b.IsActive==active);
 return Ok(new MarketApp.Application.Common.PagedResult<MarketApp.Application.DTOs.Branches.BranchDto>(await rows.OrderBy(b=>b.Name).ThenBy(b=>b.Id).Skip((int)Math.Min(int.MaxValue,(long)(q.PageNumber-1)*q.PageSize)).Take(q.PageSize).Select(b=>new MarketApp.Application.DTOs.Branches.BranchDto(b.Id,b.Name,b.Code,null,null,b.IsActive)).ToListAsync(ct),await rows.CountAsync(ct),q.PageNumber,q.PageSize));}
 [HttpGet("location-choices")]public async Task<IActionResult> Locations([FromQuery]MarketApp.Application.DTOs.Sales.PageQuery q,CancellationToken ct){
 var rows=db.InventoryLocations.AsNoTracking();
 return Ok(new MarketApp.Application.Common.PagedResult<MarketApp.Application.DTOs.InventoryLocations.InventoryLocationDto>(await rows.OrderBy(l=>l.Name).ThenBy(l=>l.Id).Skip((q.PageNumber-1)*q.PageSize).Take(q.PageSize).Select(l=>new MarketApp.Application.DTOs.InventoryLocations.InventoryLocationDto(l.Id,l.Name,l.Code,l.BranchId,l.Branch==null?null:l.Branch.Name,l.IsActive)).ToListAsync(ct),await rows.CountAsync(ct),q.PageNumber,q.PageSize));}
 [HttpGet("branches")]public async Task<IActionResult> Branches(CancellationToken ct)=>Ok(await db.Branches.AsNoTracking().OrderBy(x=>x.Name).Select(x=>new{x.Id,x.Name}).ToListAsync(ct));
 [HttpGet("stakeholder-profit")]public async Task<IActionResult> Owner([FromQuery]Guid? branchId,[FromQuery]DateTime fromUtc,[FromQuery]DateTime toUtc,CancellationToken ct)=>Ok(await accounting.StakeholderProfitAsync(branchId,fromUtc,toUtc,ct));
}
