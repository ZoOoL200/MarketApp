using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Stock;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace MarketApp.Api.Controllers;
[ApiController,Route("api/stock")]
[Authorize(Policy="AuthenticatedUser",Roles=AppRoles.Stakeholder+","+AppRoles.WarehouseOperator+","+AppRoles.BranchManager)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class StockController(IPortalQueries queries):ControllerBase
{
    [HttpGet("purchase-invoices/{invoiceId:guid}/balances")]
    [Authorize(Policy="AuthenticatedUser",Roles=AppRoles.Stakeholder+","+AppRoles.WarehouseOperator)]
    public async Task<IActionResult> GetPurchaseStock(Guid invoiceId, CancellationToken ct)
    {
        var rows = await queries.PurchaseStockAsync(User, invoiceId, ct);
        return rows is null ? NotFound() : Ok(rows);
    }
    [HttpGet("balances")]
    public async Task<ActionResult<PagedResult<StockBalanceDto>>> GetBalances([FromQuery]StockQueryDto query,CancellationToken ct)=>Ok(await queries.StockAsync(User,query,ct));
    [HttpGet("matrix")]
    public async Task<ActionResult<StockMatrixDto>> GetMatrix([FromQuery]StockMatrixQuery query,CancellationToken ct)=>Ok(await queries.StockMatrixAsync(User,query,ct));
    [HttpGet("movements")]
    public async Task<ActionResult<PagedResult<StockMovementDto>>> GetMovements([FromQuery]StockQueryDto query,CancellationToken ct)=>Ok(await queries.MovementsAsync(User,query,ct));
}
