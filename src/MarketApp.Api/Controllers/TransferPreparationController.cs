using MarketApp.Application.Common.Security;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace MarketApp.Api.Controllers;
[ApiController,Route("api/transfer-preparation")]
[Authorize(Policy="AuthenticatedUser",Roles=AppRoles.WarehouseOperator)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class TransferPreparationController(IBranchProductPriceService prices,IAccountingQueries accounting):ControllerBase
{
    [HttpGet("branches/{branchId:guid}/products/{productId:guid}")]
    [ProducesResponseType(typeof(TransferBaselineResponse), 200)]
    public async Task<IActionResult> Baseline(Guid branchId,Guid productId,CancellationToken ct){var p=await prices.GetManagementPriceAsync(branchId,productId,ct);return p is null?NotFound():Ok(new TransferBaselineResponse(p.BranchId,p.ProductId,p.BaselineUnitPrice));}
    [HttpGet("source-costs")]
    [ProducesResponseType(typeof(PagedResult<StockCostDto>), 200)]
    public async Task<IActionResult> Costs([FromQuery]Guid locationId,[FromQuery]PageQuery page,CancellationToken ct)=>Ok(await accounting.CostsAsync(locationId,page,ct));
}

public sealed record TransferBaselineResponse(Guid BranchId, Guid ProductId, decimal? BaselineUnitPrice);
