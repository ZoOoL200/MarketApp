using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketApp.Api.Controllers;

// BR-CLS: the branch manager closes the drawer (web or cashier app); the owner (finance) confirms receipt.
[ApiController]
[Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager + "," + AppRoles.BranchManager)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class DailyClosingsController(IDailyClosingService service, ISalesQueries sales, IBranchAccessService access) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private bool IsFinance => User.IsInRole(AppRoles.FinanceManager);
    private Task<bool> IsBranchManagerAsync(Guid branchId, CancellationToken ct)
        => User.IsInRole(AppRoles.BranchManager) ? sales.IsAssignedUserAsync(branchId, Actor, AppRoles.BranchManager, ct) : Task.FromResult(false);
    private async Task<bool> CanReadAsync(Guid branchId, CancellationToken ct)
        => IsFinance || await IsBranchManagerAsync(branchId, ct) && await access.CanAccessAsync(User, branchId, ct);

    [HttpGet("api/branches/{branchId:guid}/daily-closings/preview"), ProducesResponseType(typeof(DailyClosingPreviewDto), 200)]
    public async Task<IActionResult> Preview(Guid branchId, CancellationToken ct)
    {
        if (!await CanReadAsync(branchId, ct)) return Forbid();
        return Ok(await service.PreviewAsync(branchId, ct));
    }

    [HttpPost("api/branches/{branchId:guid}/daily-closings"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.BranchManager)]
    [ProducesResponseType(typeof(DailyClosingDto), 201), ProducesResponseType(typeof(DailyClosingDto), 200)]
    public async Task<IActionResult> Submit(Guid branchId, SubmitDailyClosingDto request, CancellationToken ct)
    {
        // BR-CLS-01: only the manager of this branch hands over its money.
        if (!await IsBranchManagerAsync(branchId, ct) || !await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        var (replayed, closing) = await service.SubmitAsync(branchId, Actor, request, ct);
        return replayed ? Ok(closing) : StatusCode(201, closing);
    }

    [HttpGet("api/branches/{branchId:guid}/daily-closings"), ProducesResponseType(typeof(PagedResult<DailyClosingDto>), 200)]
    public async Task<IActionResult> ListForBranch(Guid branchId, [FromQuery] DailyClosingQuery query, CancellationToken ct)
    {
        if (!await CanReadAsync(branchId, ct)) return Forbid();
        return Ok(await service.ListAsync(branchId, query, ct));
    }

    [HttpGet("api/daily-closings"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
    [ProducesResponseType(typeof(PagedResult<DailyClosingDto>), 200)]
    public async Task<IActionResult> List([FromQuery] DailyClosingQuery query, CancellationToken ct)
        => Ok(await service.ListAsync(null, query, ct));

    [HttpGet("api/daily-closings/{closingId:guid}"), ProducesResponseType(typeof(DailyClosingDto), 200)]
    public async Task<IActionResult> Get(Guid closingId, CancellationToken ct)
    {
        var closing = await service.GetAsync(closingId, ct);
        if (closing is null) return NotFound();
        if (!await CanReadAsync(closing.BranchId, ct)) return Forbid();
        return Ok(closing);
    }

    // BR-CLS-06: the owner confirms that the money arrived.
    [HttpPost("api/daily-closings/{closingId:guid}/confirm"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
    [ProducesResponseType(typeof(DailyClosingDto), 200)]
    public async Task<IActionResult> Confirm(Guid closingId, ConfirmDailyClosingDto request, CancellationToken ct)
        => Ok(await service.ConfirmAsync(closingId, Actor, request, ct));

    // Ahmed 2026-12-07: the owner may send a closing back with a reason; there is no partial acceptance.
    [HttpPost("api/daily-closings/{closingId:guid}/return"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
    [ProducesResponseType(typeof(DailyClosingDto), 200)]
    public async Task<IActionResult> Return(Guid closingId, ReturnDailyClosingDto request, CancellationToken ct)
        => Ok(await service.ReturnAsync(closingId, Actor, request, ct));

    // Held cash (أمانة): confirmed surpluses kept in the drawer.
    [HttpGet("api/branches/{branchId:guid}/held-cash"), ProducesResponseType(typeof(PagedResult<HeldCashMovementDto>), 200)]
    public async Task<IActionResult> HeldCash(Guid branchId, [FromQuery] PageQuery page, CancellationToken ct)
    {
        if (!await CanReadAsync(branchId, ct)) return Forbid();
        return Ok(await service.HeldCashAsync(branchId, page, ct));
    }

    [HttpPost("api/branches/{branchId:guid}/held-cash/release"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
    [ProducesResponseType(typeof(HeldCashMovementDto), 200)]
    public async Task<IActionResult> ReleaseHeldCash(Guid branchId, ReleaseHeldCashDto request, CancellationToken ct)
        => Ok(await service.ReleaseHeldCashAsync(branchId, Actor, request, ct));

    // BR-CLS-09: the fixed drawer float of a branch; finance sets it, 0 means none.
    [HttpPut("api/branches/{branchId:guid}/cash-float"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
    [ProducesResponseType(typeof(decimal), 200)]
    public async Task<IActionResult> SetCashFloat(Guid branchId, SetCashFloatDto request, CancellationToken ct)
        => Ok(await service.SetCashFloatAsync(branchId, request, ct));
}
