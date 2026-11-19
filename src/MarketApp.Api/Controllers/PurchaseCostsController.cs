using System.Security.Claims;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Purchases;
using MarketApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace MarketApp.Api.Controllers;
[ApiController,Route("api/finance/purchase-costs")]
[Authorize(Policy="AuthenticatedUser",Roles=AppRoles.Stakeholder+","+AppRoles.FinanceManager)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class PurchaseCostsController(PurchaseCurrencyService service):ControllerBase
{
    [HttpGet]public async Task<IActionResult> List([FromQuery]PurchaseCostQuery query,CancellationToken ct)=>Ok(await service.ListAsync(query,ct));
    [HttpGet("{id:guid}")]public async Task<IActionResult> Get(Guid id,CancellationToken ct)=>Ok(await service.GetAsync(id,ct));
    [HttpPost("{id:guid}/approve-currency")]public async Task<IActionResult> Approve(Guid id,ApprovePurchaseCurrencyDto request,CancellationToken ct)
    {
        if(!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out var actor))return Unauthorized();
        return Ok(await service.ApproveAsync(id,actor,request,ct));
    }
}
