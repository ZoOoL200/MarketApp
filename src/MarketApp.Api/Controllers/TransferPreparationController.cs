using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using MarketApp.Application.Common.Security;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.DTOs.StockTransfers;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace MarketApp.Api.Controllers;
[ApiController, Route("api/transfer-preparation")]
[Authorize(Policy="AuthenticatedUser", Roles=AppRoles.WarehouseOperator+","+AppRoles.BranchManager)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class TransferPreparationController(IBranchProductPriceService prices,IStockTransferAccessService access,IBranchAccessService branches):ControllerBase
{
    [HttpGet("onward-destinations"), Authorize(Policy="AuthenticatedUser",Roles=AppRoles.BranchManager)]
    public async Task<IActionResult> Onward([FromServices] AppDbContext db,CancellationToken ct)
    {
        if(!Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,out var actor) ||
            !await db.UserBranchAssignments.AnyAsync(a=>a.UserId==actor && a.Branch.IsActive,ct))return Forbid();
        return Ok(await db.InventoryLocations.AsNoTracking().Where(l=>l.IsActive && l.Branch!=null && l.Branch.IsActive)
            .OrderBy(l=>l.Branch!.Name).ThenBy(l=>l.Name)
            .Select(l=>new TransferLocationDto(l.Id,l.Name,l.BranchId,l.Branch!.Name,false)).ToListAsync(ct));
    }
    [HttpGet("locations"), ProducesResponseType(typeof(IReadOnlyList<TransferLocationDto>),200)]
    public async Task<IActionResult> Locations(CancellationToken ct)=>Ok(await access.LocationsAsync(User,ct));
    [HttpGet("branches/{branchId:guid}/products/{productId:guid}"),ProducesResponseType(typeof(TransferBaselineResponse),200)]
    public async Task<IActionResult> Baseline(Guid branchId,Guid productId,CancellationToken ct)
    {
        if(!User.IsInRole(AppRoles.BranchManager) || !await branches.CanAccessAsync(User,branchId,ct)) return NotFound();
        var p=await prices.GetManagementPriceAsync(branchId,productId,ct);
        return p is null?NotFound():Ok(new TransferBaselineResponse(p.BranchId,p.ProductId,p.BaselineUnitPrice));
    }
    [HttpGet("source-costs")]
    public IActionResult Costs() => NotFound();

}
public sealed record TransferBaselineResponse(Guid BranchId,Guid ProductId,decimal? BaselineUnitPrice);
