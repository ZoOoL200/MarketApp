using System.Security.Claims;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Application.Persistence.Contracts;
using MarketApp.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace MarketApp.Api.Controllers;

// BR-PRF-11: finance closes each month, in order, at least one day after it ends.
[ApiController, Route("api/month-closes")]
[Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MonthClosesController(IUnitOfWork work) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet, ProducesResponseType(typeof(MonthCloseStatusDto), 200)]
    public async Task<IActionResult> Status(CancellationToken ct) => Ok(await MonthLock.StatusAsync(work, DateTime.UtcNow, ct));

    [HttpPost, ProducesResponseType(typeof(MonthCloseDto), 200)]
    public async Task<IActionResult> Close(CloseMonthDto request, CancellationToken ct) => Ok(await MonthLock.CloseAsync(work, Actor, request, ct));
}
