using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace MarketApp.Api.Controllers;
[ApiController, Route("api/product-reports")]
[Authorize(Policy="AuthenticatedUser", Roles=AppRoles.Stakeholder+","+AppRoles.FinanceManager+","+AppRoles.BranchManager)]
[ResponseCache(NoStore=true, Location=ResponseCacheLocation.None)]
public sealed class ProductReportsController(ProductReportService service) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private bool Financial => User.IsInRole(AppRoles.Stakeholder) || User.IsInRole(AppRoles.FinanceManager);
    [HttpGet("options")] public Task<ProductReportOptions> Options(CancellationToken ct) => service.OptionsAsync(Actor, Financial, ct);
    [HttpGet("products")] public Task<PagedResult<ReportProductChoice>> Products([FromQuery] Guid? branchId, [FromQuery] Guid? categoryId,
        [FromQuery] PageQuery page, CancellationToken ct) => service.ProductsAsync(Actor, Financial, branchId, categoryId, page, ct);
    [HttpGet] public Task<ProductReportDto> Report([FromQuery] ProductReportQuery query, CancellationToken ct) => service.ReportAsync(Actor, Financial, query, ct);
}
