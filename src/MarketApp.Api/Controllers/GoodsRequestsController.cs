using System.Security.Claims;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.StockTransfers;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Domain.Entity.Inventory;
using MarketApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketApp.Api.Controllers;

// BR-TRF: branch goods requests, served to the web app and the cashier alike.
[ApiController]
[Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.BranchManager + "," + AppRoles.FinanceManager + "," + AppRoles.WarehouseOperator)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class GoodsRequestsController(GoodsRequestService service, IBranchAccessService branches) : ControllerBase
{
    private const string OwnerSide = AppRoles.FinanceManager + "," + AppRoles.WarehouseOperator;
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private bool IsOwnerSide => User.IsInRole(AppRoles.FinanceManager) || User.IsInRole(AppRoles.WarehouseOperator);
    private async Task<bool> ManagesAsync(Guid branchId, CancellationToken ct)
        => User.IsInRole(AppRoles.BranchManager) && await branches.CanAccessAsync(User, branchId, ct);

    [HttpPost("api/branches/{branchId:guid}/goods-requests"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.BranchManager)]
    [ProducesResponseType(typeof(GoodsRequestDto), 201), ProducesResponseType(typeof(GoodsRequestDto), 200)]
    public async Task<IActionResult> Create(Guid branchId, CreateGoodsRequestDto request, CancellationToken ct)
    {
        if (!await ManagesAsync(branchId, ct)) return Forbid();
        var (replayed, value) = await service.CreateAsync(branchId, Actor, request, ct);
        return replayed ? Ok(value) : StatusCode(201, value);
    }

    [HttpGet("api/branches/{branchId:guid}/goods-requests"), ProducesResponseType(typeof(IReadOnlyList<GoodsRequestDto>), 200)]
    public async Task<IActionResult> Branch(Guid branchId, [FromQuery] string? status, CancellationToken ct)
    {
        if (!IsOwnerSide && !await ManagesAsync(branchId, ct)) return Forbid();
        return Ok(await service.ListAsync(branchId, status, ct));
    }

    [HttpGet("api/goods-requests"), Authorize(Policy = "AuthenticatedUser", Roles = OwnerSide)]
    [ProducesResponseType(typeof(IReadOnlyList<GoodsRequestDto>), 200)]
    public async Task<IActionResult> All([FromQuery] string? status, CancellationToken ct) => Ok(await service.ListAsync(null, status, ct));

    [HttpPost("api/goods-requests/{id:guid}/cancel"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.BranchManager)]
    [ProducesResponseType(typeof(GoodsRequestDto), 200)]
    public async Task<IActionResult> Cancel(Guid id, CloseGoodsRequestDto request, CancellationToken ct)
    {
        if (await service.BranchOfAsync(id, ct) is not Guid branch || !await ManagesAsync(branch, ct)) return NotFound();
        return Ok(await service.CloseAsync(id, Actor, GoodsRequest.Cancelled, request.Reason, ct));
    }

    [HttpPost("api/goods-requests/{id:guid}/reject"), Authorize(Policy = "AuthenticatedUser", Roles = OwnerSide)]
    [ProducesResponseType(typeof(GoodsRequestDto), 200)]
    public async Task<IActionResult> Reject(Guid id, CloseGoodsRequestDto request, CancellationToken ct)
        => Ok(await service.CloseAsync(id, Actor, GoodsRequest.Rejected, request.Reason, ct));

    [HttpPost("api/goods-requests/{id:guid}/fulfil"), Authorize(Policy = "AuthenticatedUser", Roles = OwnerSide)]
    [ProducesResponseType(typeof(GoodsRequestDto), 200)]
    public async Task<IActionResult> Fulfil(Guid id, FulfilGoodsRequestDto request, CancellationToken ct)
        => Ok(await service.FulfilAsync(id, Actor, request.StockTransferId, ct));
}
