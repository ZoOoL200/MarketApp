using System.Security.Claims;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Pricing;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace MarketApp.Api.Controllers;
[ApiController,Route("api/finance/exchange-rates")]
[Authorize(Policy="AuthenticatedUser",Roles=AppRoles.Stakeholder+","+AppRoles.FinanceManager)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class ExchangeRatesController(ExchangeRateService rates):ControllerBase
{
    [HttpGet("current")]
    public async Task<IActionResult> Current(CancellationToken ct)=>Ok(await rates.CurrentAsync(ct));
    [HttpGet]
    public async Task<IActionResult> History([FromQuery]PageQuery page,CancellationToken ct)=>Ok(await rates.HistoryAsync(page,ct));
    [HttpGet("operations/{operationId:guid}")]
    public async Task<IActionResult> Operation(Guid operationId,CancellationToken ct)=>Ok(await rates.OperationAsync(operationId,ct));
    [HttpPost]
    public async Task<IActionResult> Approve(ApproveExchangeRateDto request,CancellationToken ct)=>Ok(await rates.ApproveAsync(Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!),request,ct));
}
