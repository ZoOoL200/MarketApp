using System.Security.Claims;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace MarketApp.Api.Controllers;
[ApiController, Route("api/stock-adjustments"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.Stakeholder + "," + AppRoles.WarehouseOperator + "," + AppRoles.BranchManager)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StockAdjustmentsController(IInventoryOperationsService service, IInventoryOperationsQueries queries, IStockTransferAccessService access) : ControllerBase
{
    [HttpPost, Authorize(Policy="AuthenticatedUser",Roles=AppRoles.BranchManager+","+AppRoles.WarehouseOperator)]
    [ProducesResponseType(typeof(AdjustmentDto), 200)]
    public async Task<IActionResult> Create(CreateAdjustmentDto request, CancellationToken ct)
    {
        if (!await access.CanOperateLocationAsync(User, request.InventoryLocationId, ct)) return NotFound();
        return Ok(await service.AdjustAsync(Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), request, ct));
    }
    [HttpGet]
    [ProducesResponseType(typeof(MarketApp.Application.Common.PagedResult<AdjustmentDto>), 200)]
    public async Task<IActionResult> List([FromQuery] PageQuery page, CancellationToken ct)
        => Ok(await queries.AdjustmentsAsync(User, page, ct));
}
