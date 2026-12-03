using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Pricing;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketApp.Api.Controllers;

[ApiController]
[Route("api/branches/{branchId:guid}/product-prices")]
[Authorize(
    Policy = "AuthenticatedUser",
    Roles = AppRoles.FinanceManager + "," + AppRoles.BranchManager)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class BranchProductPricesController : ControllerBase
{
    private readonly IBranchProductPriceService _priceService;
    private readonly IBranchAccessService _branchAccessService;

    public BranchProductPricesController(
        IBranchProductPriceService priceService,
        IBranchAccessService branchAccessService)
    {
        _priceService = priceService;
        _branchAccessService = branchAccessService;
    }

    [HttpGet("{productId:guid}")]
    [ProducesResponseType(typeof(MarketApp.Application.DTOs.Pricing.BranchProductPriceDto), 200)]
    public async Task<IActionResult> Get(
        Guid branchId,
        Guid productId,
        CancellationToken cancellationToken)
    {
        if (!User.IsInRole(AppRoles.FinanceManager) && !await _branchAccessService.CanAccessAsync(
                User, branchId, cancellationToken))
        {
            return Forbid();
        }

        var price = await _priceService.GetManagementPriceAsync(
            branchId,
            productId,
            cancellationToken);

        if (price is null)
        {
            return NotFound();
        }

        return Ok(price);
    }

    [Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
    [HttpPut("{productId:guid}/baseline")]
    [HttpPut("{productId:guid}/minimum-selling-price")]
    public IActionResult RetiredLocalPrice() => Problem(
        statusCode: StatusCodes.Status410Gone,
        title: "تم نقل إدخال الأسعار إلى الدولار",
        detail: "حدّث التطبيق وافتح صفحة الأسعار بالدولار لإدخال سعر الأساس والحد الأدنى.");

    [HttpGet("{productId:guid}/history")]
    [ProducesResponseType(typeof(MarketApp.Application.Common.PagedResult<MarketApp.Application.DTOs.Pricing.BranchProductPriceHistoryDto>), 200)]
    public async Task<IActionResult> GetHistory(
        Guid branchId,
        Guid productId,
        [FromQuery] PriceHistoryQueryDto query,
        CancellationToken cancellationToken)
    {
        if (!User.IsInRole(AppRoles.FinanceManager) && !await _branchAccessService.CanAccessAsync(
                User, branchId, cancellationToken))
        {
            return Forbid();
        }

        var history = await _priceService.GetHistoryAsync(
            branchId,
            productId,
            query.PageNumber,
            query.PageSize,
            cancellationToken);

        if (history is null)
        {
            return NotFound();
        }

        return Ok(history);
    }
}
