using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketApp.Api.Controllers;

[ApiController, Route("api/owner/profit-summary")]
[Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.Stakeholder)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class OwnerSummaryController(IAccountingQueries accounting) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<OwnerSummaryDto>> Get([FromQuery] Guid? branchId,
        [FromQuery] DateTime fromUtc, [FromQuery] DateTime toUtc, CancellationToken ct)
    {
        var report = await accounting.StakeholderProfitAsync(branchId, fromUtc, toUtc, ct);
        var complete = report.MissingCostEntries == 0;
        return Ok(new OwnerSummaryDto(complete ? report.AfterDamage : null, complete));
    }
}
