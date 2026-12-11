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
public sealed class MonthClosesController(IUnitOfWork work, MarketApp.Infrastructure.Services.ManagerLedgerService ledger) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet, ProducesResponseType(typeof(MonthCloseStatusDto), 200)]
    public async Task<IActionResult> Status(CancellationToken ct) => Ok(await MonthLock.StatusAsync(work, DateTime.UtcNow, ct));

    [HttpPost, ProducesResponseType(typeof(MonthCloseDto), 200)]
    public async Task<IActionResult> Close(CloseMonthDto request, CancellationToken ct)
    {
        var closed = await MonthLock.CloseAsync(work, Actor, request, ct);
        // Approved 2026-12-11: the close fixes each branch's 1/3–2/3 split and settles the managers through the month end.
        // A retry of the same close only reads the stored split.
        return Ok(closed with { Shares = await ledger.CloseMonthSharesAsync(closed.Id, Actor, ct) });
    }

    [HttpGet("{id:guid}/shares"), ProducesResponseType(typeof(IReadOnlyList<MonthShareDto>), 200)]
    public async Task<IActionResult> Shares(Guid id, CancellationToken ct) => Ok(await ledger.MonthSharesAsync(id, ct));
}
