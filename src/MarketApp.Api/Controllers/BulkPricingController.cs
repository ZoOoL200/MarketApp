using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Pricing;
using MarketApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace MarketApp.Api.Controllers;
[ApiController, Route("api/finance/bulk-pricing")]
[Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.Stakeholder + "," + AppRoles.FinanceManager)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class BulkPricingController(BulkPricingService service) : ControllerBase
{
    [HttpGet("options")] public Task<BulkPriceOptions> Options(CancellationToken ct) => service.OptionsAsync(ct);
    [HttpPost("preview")] public Task<BulkPricePreview> Preview(BulkPriceSelection request, CancellationToken ct) => service.PreviewAsync(request, ct);
    [HttpPost("apply")] public Task<BulkPriceReceipt> Apply(ApplyBulkPricesDto request, CancellationToken ct) => service.ApplyAsync(Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), request, ct);
    [HttpGet("operations")] public Task<PagedResult<BulkPriceSummary>> List([FromQuery] int page = 1, CancellationToken ct = default) => service.ListAsync(page, ct);
    [HttpGet("operations/{id:guid}")] public Task<BulkPriceReceipt> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);
}
