using System.Security.Claims;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace MarketApp.Api.Controllers;
[ApiController, Route("api/branches/{branchId:guid}")]
[Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager + "," + AppRoles.Stakeholder + "," + AppRoles.BranchManager)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class BranchOperationsController(IInventoryOperationsService service, IInventoryOperationsQueries queries, IBranchAccessService access) : ControllerBase
{
    [HttpPost("sales/{saleId:guid}/returns"),Authorize(Policy="AuthenticatedUser",Roles=AppRoles.BranchManager)]
    [ProducesResponseType(typeof(ReturnDto), 200)]
    public async Task<IActionResult> Return(Guid branchId, Guid saleId, CreateReturnDto request, CancellationToken ct)
    {
        if (!await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        return Ok(await service.ReturnAsync(branchId, saleId, Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), request, ct));
    }
    [HttpGet("sales-returns")]
    [ProducesResponseType(typeof(MarketApp.Application.Common.PagedResult<ReturnDto>), 200)]
    public async Task<IActionResult> Returns(Guid branchId, [FromQuery] PageQuery page, CancellationToken ct)
    {
        if (!User.IsInRole(AppRoles.FinanceManager) && !await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        var p=await queries.ReturnsAsync(branchId,page,ct);
        return User.IsInRole(AppRoles.Stakeholder)?Ok(new {items=p.Items.Select(r=>new {r.Id,r.Number,r.SalesInvoiceId,r.CreatedAtUtc,r.Reason,lines=r.Lines.Select(l=>new{l.Quantity})}),p.TotalCount,p.PageNumber,p.PageSize,p.TotalPages,p.HasNextPage,p.HasPreviousPage}):Ok(p);
    }
    [HttpGet("reports/profit"),Authorize(Policy="AuthenticatedUser",Roles=AppRoles.FinanceManager+","+AppRoles.BranchManager)]
    [ProducesResponseType(typeof(BranchReportDto), 200)]
    public async Task<IActionResult> Profit(Guid branchId, [FromQuery] DateTime fromUtc, [FromQuery] DateTime toUtc, CancellationToken ct)
    {
        if (!User.IsInRole(AppRoles.FinanceManager) && !await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        return Ok(await queries.ReportAsync(branchId, fromUtc, toUtc, ct));
    }
}
