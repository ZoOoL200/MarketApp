using MarketApp.Application.Common.Security;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Controllers;
[ApiController,Route("api/finance"),Authorize(Policy="AuthenticatedUser",Roles=AppRoles.Stakeholder+","+AppRoles.FinanceManager)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class FinanceReportsController(AppDbContext db,IAccountingQueries accounting):ControllerBase
{
 [HttpGet("branches")]public async Task<IActionResult> Branches(CancellationToken ct)=>Ok(await db.Branches.AsNoTracking().OrderBy(x=>x.Name).Select(x=>new{x.Id,x.Name}).ToListAsync(ct));
 [HttpGet("stakeholder-profit")]public async Task<IActionResult> Owner([FromQuery]Guid? branchId,[FromQuery]DateTime fromUtc,[FromQuery]DateTime toUtc,CancellationToken ct)=>Ok(await accounting.StakeholderProfitAsync(branchId,fromUtc,toUtc,ct));
}
