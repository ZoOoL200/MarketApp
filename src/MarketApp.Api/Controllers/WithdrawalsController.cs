using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketApp.Api.Controllers;

// BR-EXP-05/06: the branch manager asks (web or cashier app); the owner (finance) decides each request.
[ApiController]
[Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager + "," + AppRoles.BranchManager)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WithdrawalsController(WithdrawalService service, ISalesQueries sales, IBranchAccessService access) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private bool IsFinance => User.IsInRole(AppRoles.FinanceManager);
    private async Task<bool> IsBranchManagerAsync(Guid branchId, CancellationToken ct)
        => User.IsInRole(AppRoles.BranchManager) && await sales.IsAssignedUserAsync(branchId, Actor, AppRoles.BranchManager, ct)
           && await access.CanAccessAsync(User, branchId, ct);

    [HttpPost("api/branches/{branchId:guid}/withdrawals"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.BranchManager)]
    [ProducesResponseType(typeof(WithdrawalDto), 201), ProducesResponseType(typeof(WithdrawalDto), 200)]
    public async Task<IActionResult> Request(Guid branchId, CreateWithdrawalDto request, CancellationToken ct)
    {
        if (!await IsBranchManagerAsync(branchId, ct)) return Forbid();
        var (replayed, value) = await service.RequestAsync(branchId, Actor, request, ct);
        return replayed ? Ok(value) : StatusCode(201, value);
    }

    [HttpGet("api/branches/{branchId:guid}/withdrawals"), ProducesResponseType(typeof(PagedResult<WithdrawalDto>), 200)]
    public async Task<IActionResult> ListForBranch(Guid branchId, [FromQuery] WithdrawalQuery query, CancellationToken ct)
    {
        if (!IsFinance && !await IsBranchManagerAsync(branchId, ct)) return Forbid();
        return Ok(await service.ListAsync(branchId, query, ct));
    }

    [HttpPost("api/branches/{branchId:guid}/withdrawals/{id:guid}/cancel"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.BranchManager)]
    [ProducesResponseType(typeof(WithdrawalDto), 200)]
    public async Task<IActionResult> Cancel(Guid branchId, Guid id, CancellationToken ct)
    {
        if (!await IsBranchManagerAsync(branchId, ct)) return Forbid();
        return Ok(await service.CancelAsync(branchId, id, Actor, ct));
    }

    [HttpGet("api/withdrawals"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
    [ProducesResponseType(typeof(PagedResult<WithdrawalDto>), 200)]
    public async Task<IActionResult> List([FromQuery] WithdrawalQuery query, CancellationToken ct) => Ok(await service.ListAsync(null, query, ct));

    [HttpGet("api/withdrawals/{id:guid}"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
    [ProducesResponseType(typeof(WithdrawalDto), 200)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
        => await service.GetAsync(id, ct) is { } value ? Ok(value) : NotFound();

    [HttpPost("api/withdrawals/{id:guid}/approve"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
    [ProducesResponseType(typeof(WithdrawalDto), 200)]
    public async Task<IActionResult> Approve(Guid id, DecideWithdrawalDto request, CancellationToken ct) => Ok(await service.ApproveAsync(id, Actor, request, ct));

    [HttpPost("api/withdrawals/{id:guid}/reject"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
    [ProducesResponseType(typeof(WithdrawalDto), 200)]
    public async Task<IActionResult> Reject(Guid id, DecideWithdrawalDto request, CancellationToken ct) => Ok(await service.RejectAsync(id, Actor, request, ct));
}
