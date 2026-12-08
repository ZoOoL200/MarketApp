using System.Security.Claims;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Pricing;
using MarketApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace MarketApp.Api.Controllers;
[ApiController,Route("api/finance/usd-pricing")]
[Authorize(Policy="AuthenticatedUser",Roles=AppRoles.FinanceManager)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class UsdPricingController(UsdPricingService service):ControllerBase
{
    private Guid Actor=>Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    [HttpGet("status")]public Task<UsdActivationStatus> Status(CancellationToken ct)=>service.StatusAsync(ct);
    [HttpGet("board/{branchId:guid}")]public Task<IReadOnlyList<PriceBoardRow>> Board(Guid branchId,[FromQuery]string? search,CancellationToken ct)=>service.BoardAsync(branchId,search,ct);
    [HttpGet("preview")]public Task<UsdActivationPreview> Preview(CancellationToken ct)=>service.PreviewAsync(ct);
    [HttpPost("activate")]public Task<UsdActivationDto> Activate(ActivateUsdPricingDto request,CancellationToken ct)=>service.ActivateAsync(Actor,request,ct);
    [HttpPost("branches/{branchId:guid}/products/{productId:guid}")]
    public Task<UsdPriceRow> Create(Guid branchId, Guid productId, EditUsdPriceDto request, CancellationToken ct) =>
        service.CreateAsync(branchId, productId, Actor, request, ct);
    [HttpPut("prices/{id:guid}")]public Task<UsdPriceRow> Edit(Guid id,EditUsdPriceDto request,CancellationToken ct)=>service.EditAsync(id,Actor,request,ct);
}
