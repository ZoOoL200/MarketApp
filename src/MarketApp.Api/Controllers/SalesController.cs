using MarketApp.Application.Common;
using System.Security.Claims;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Infrastructure.Services;
using MarketApp.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketApp.Api.Controllers;

[ApiController]
[Route("api/branches/{branchId:guid}")]
[Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager + "," + AppRoles.Stakeholder + "," + AppRoles.BranchManager + "," + AppRoles.Seller)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SalesController(ISalesService service, ISalesQueries queries, IBranchAccessService access) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private Guid? SellerFilter => User.IsInRole(AppRoles.FinanceManager) || User.IsInRole(AppRoles.Stakeholder) || User.IsInRole(AppRoles.BranchManager) ? null : Actor;
    [HttpGet("catalog"), Authorize(Policy="AuthenticatedUser", Roles=AppRoles.Seller+","+AppRoles.BranchManager)]
    [ProducesResponseType(typeof(PagedResult<CatalogProductDto>), 200)]
    public async Task<IActionResult> Catalog(Guid branchId, [FromQuery] PageQuery page, CancellationToken ct)
    {
        if (!await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        return Ok(await queries.CatalogAsync(branchId, page, ct));
    }
    [HttpGet("catalog/locations"), Authorize(Policy="AuthenticatedUser", Roles=AppRoles.Seller+","+AppRoles.BranchManager)]
    [ProducesResponseType(typeof(PagedResult<CatalogLocationDto>), 200)]
    public async Task<IActionResult> Locations(Guid branchId, [FromQuery] PageQuery page, CancellationToken ct)
    {
        if (!await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        return Ok(await queries.LocationsAsync(branchId, page, ct));
    }
    [HttpGet("catalog/stock"), Authorize(Policy="AuthenticatedUser", Roles=AppRoles.Seller+","+AppRoles.BranchManager)]
    [ProducesResponseType(typeof(PagedResult<CatalogStockDto>), 200)]
    public async Task<IActionResult> Stock(Guid branchId, [FromQuery] Guid? locationId, [FromQuery] PageQuery page, CancellationToken ct)
    {
        if (!await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        return Ok(await queries.StockAsync(branchId, locationId, page, ct));
    }
    // Sellers see what is on its way to their branch (quantities only, no prices) in the cashier stock screen.
    [HttpGet("catalog/incoming"), Authorize(Policy="AuthenticatedUser", Roles=AppRoles.Seller+","+AppRoles.BranchManager)]
    [ProducesResponseType(typeof(IReadOnlyList<CatalogIncomingDto>), 200)]
    public async Task<IActionResult> Incoming(Guid branchId, [FromQuery] Guid? locationId, CancellationToken ct)
    {
        if (!await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        return Ok(await queries.IncomingAsync(branchId, locationId, ct));
    }
    [HttpPost("sales"), Authorize(Policy="AuthenticatedUser", Roles=AppRoles.Seller+","+AppRoles.BranchManager)]
    [ProducesResponseType(typeof(SaleDto), 201)]
    [ProducesResponseType(typeof(SaleDto), 200)]
    public async Task<IActionResult> Sell(Guid branchId, [FromBody] CreateSaleDto request, CancellationToken ct)
    {
        if (!await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        var result = await service.SellAsync(branchId, Actor, request, ct);
        return result.AlreadyProcessed ? Ok(result.Sale) : CreatedAtAction(nameof(Get), new { branchId, saleId = result.Sale.Id }, result.Sale);
    }
    [HttpPost("sales/sync"), Authorize(Policy="AuthenticatedUser", Roles=AppRoles.Seller+","+AppRoles.BranchManager)]
    [ProducesResponseType(typeof(SaleDto), 201), ProducesResponseType(typeof(SaleDto), 200)]
    [ProducesResponseType(typeof(PendingOfflineSaleDto), 202)]
    public async Task<IActionResult> Sync(Guid branchId, SyncSaleDto submission, [FromServices] PendingSaleService pending, CancellationToken ct)
    {
        if (!await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        // BR-SAL-13: a sale already held stays held until finance or the manager resolves it, so it is never counted twice.
        if (submission?.Sale is not null && await pending.FindAsync(branchId, submission.Sale.ClientSaleId, ct) is { Status: "Pending" } held)
            return Accepted(held);
        try
        {
            var result = await service.SyncAsync(branchId, Actor, submission!, ct);
            return result.AlreadyProcessed ? Ok(result.Sale) : CreatedAtAction(nameof(Get), new { branchId, saleId = result.Sale.Id }, result.Sale);
        }
        catch (Exception ex) when (ex is ConflictException or PriceFloorException && !ex.Message.Contains("client identifier"))
        {
            // The customer already paid: hold the sale instead of losing it (stock or price changed while offline).
            var (_, value) = await pending.HoldAsync(branchId, Actor, submission!, ex.Message, ct);
            return Accepted(value);
        }
    }

    [HttpGet("pending-sales"), ProducesResponseType(typeof(IReadOnlyList<PendingOfflineSaleDto>), 200)]
    public async Task<IActionResult> PendingSales(Guid branchId, [FromQuery] string? status, [FromServices] PendingSaleService pending, CancellationToken ct)
    {
        if (!User.IsInRole(AppRoles.FinanceManager) && !(User.IsInRole(AppRoles.BranchManager) && await access.CanAccessAsync(User, branchId, ct))) return Forbid();
        return Ok(await pending.ListAsync(branchId, status, ct));
    }

    [HttpPost("pending-sales/{id:guid}/post"), Authorize(Policy="AuthenticatedUser", Roles=AppRoles.FinanceManager+","+AppRoles.BranchManager)]
    [ProducesResponseType(typeof(PendingOfflineSaleDto), 200)]
    public async Task<IActionResult> PostPending(Guid branchId, Guid id, [FromServices] PendingSaleService pending, CancellationToken ct)
    {
        var finance = User.IsInRole(AppRoles.FinanceManager);
        if (await pending.BranchOfAsync(id, ct) != branchId || (!finance && !await access.CanAccessAsync(User, branchId, ct))) return NotFound();
        return Ok(await pending.PostAsync(id, Actor, finance, ct));
    }

    [HttpPost("pending-sales/{id:guid}/void"), Authorize(Policy="AuthenticatedUser", Roles=AppRoles.FinanceManager)]
    [ProducesResponseType(typeof(PendingOfflineSaleDto), 200)]
    public async Task<IActionResult> VoidPending(Guid branchId, Guid id, VoidPendingSaleDto request, [FromServices] PendingSaleService pending, CancellationToken ct)
    {
        if (await pending.BranchOfAsync(id, ct) != branchId) return NotFound();
        return Ok(await pending.VoidAsync(id, Actor, request.Reason, ct));
    }

    [HttpPost("registers/heartbeat"), Authorize(Policy="AuthenticatedUser", Roles=AppRoles.Seller+","+AppRoles.BranchManager)]
    [ProducesResponseType(typeof(RegisterHeartbeatResultDto), 200)]
    public async Task<IActionResult> Heartbeat(Guid branchId, RegisterHeartbeatDto request, [FromServices] CashierRegisterService registers, CancellationToken ct)
    {
        if (!await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        return Ok(await registers.HeartbeatAsync(branchId, Actor, request, ct));
    }

    [HttpGet("registers"), ProducesResponseType(typeof(IReadOnlyList<CashierRegisterDto>), 200)]
    public async Task<IActionResult> Registers(Guid branchId, [FromServices] CashierRegisterService registers, CancellationToken ct)
    {
        if (!User.IsInRole(AppRoles.FinanceManager) && !(User.IsInRole(AppRoles.BranchManager) && await access.CanAccessAsync(User, branchId, ct))) return Forbid();
        return Ok(await registers.ListAsync(branchId, ct));
    }
    [HttpPost("sales/reconcile"), Authorize(Policy="AuthenticatedUser",Roles=AppRoles.FinanceManager)]
    [ProducesResponseType(typeof(SaleDto), 201), ProducesResponseType(typeof(SaleDto), 200)]
    public async Task<IActionResult> Reconcile(Guid branchId, ReconcileSaleDto request, [FromServices] PendingSaleService pending, CancellationToken ct)
    {
        if (!User.IsInRole(AppRoles.FinanceManager) && !await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        if (!await queries.IsAssignedUserAsync(branchId, request.OriginalSellerUserId, AppRoles.Seller, ct) &&
            !await queries.IsAssignedUserAsync(branchId, request.OriginalSellerUserId, AppRoles.BranchManager, ct))
            return BadRequest(new ProblemDetails { Status = 400, Title = "Choose an active seller or manager assigned to this branch." });
        var result = await service.SyncAsync(branchId, request.OriginalSellerUserId, request.Submission, ct, Actor);
        await pending.MarkPostedAsync(branchId, request.Submission.Sale.ClientSaleId, result.Sale.Id, Actor, ct);
        return result.AlreadyProcessed ? Ok(result.Sale) : CreatedAtAction(nameof(Get), new { branchId, saleId = result.Sale.Id }, result.Sale);
    }
    private static object Observer(SaleDto s)=>new{s.Id,s.Number,s.ClientSaleId,s.BranchId,s.InventoryLocationId,s.SoldByUserId,s.SoldAtUtc,s.CreatedAtUtc,s.Notes,s.IsOffline,s.ReconciledAtUtc,lines=s.Lines.Select(l=>new{l.Id,l.ProductId,l.ProductName,l.Sku,l.Quantity,l.ReturnedQuantity,l.SourceLocationId,l.SourceLocationName})};
    [HttpGet("sales/register-today"), Authorize(Policy="AuthenticatedUser", Roles=AppRoles.Seller+","+AppRoles.BranchManager)]
    public async Task<IActionResult> RegisterToday(Guid branchId, [FromQuery] PageQuery page, [FromQuery] DateOnly? day, CancellationToken ct)
    {
        if (!await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        return Ok(await queries.RegisterDayAsync(branchId, Actor, day, page, ct));
    }
    [HttpGet("sales/register-receipt"), Authorize(Roles = AppRoles.Seller + "," + AppRoles.BranchManager)]
    [ProducesResponseType(typeof(SaleDto), 200)]
    public async Task<IActionResult> RegisterReceipt(Guid branchId, [FromQuery] string number, CancellationToken ct)
    {
        if (!await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        if (string.IsNullOrWhiteSpace(number) || number.Length > 100) return BadRequest();
        var sale = await queries.RegisterReceiptAsync(branchId, Actor, number.Trim(), ct);
        return sale is null ? NotFound() : Ok(sale);
    }

    [HttpGet("sales")]
    [ProducesResponseType(typeof(PagedResult<SaleDto>), 200)]
    public async Task<IActionResult> List(Guid branchId, [FromQuery] PageQuery page, [FromQuery] PaymentMethod? payment, CancellationToken ct)
    {
        if (!User.IsInRole(AppRoles.FinanceManager) && !await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        var p=await queries.SalesAsync(branchId,SellerFilter,page,ct,payment);
        return User.IsInRole(AppRoles.Stakeholder)?Ok(new {items=p.Items.Select(Observer),p.TotalCount,p.PageNumber,p.PageSize,p.TotalPages,p.HasNextPage,p.HasPreviousPage}):Ok(p);
    }
    [HttpGet("sales/{saleId:guid}")]
    [ProducesResponseType(typeof(SaleDto), 200)]
    public async Task<IActionResult> Get(Guid branchId, Guid saleId, CancellationToken ct)
    {
        if (!User.IsInRole(AppRoles.FinanceManager) && !await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        var result = await queries.SaleAsync(branchId, saleId, SellerFilter, ct);
        return result is null ? NotFound() : User.IsInRole(AppRoles.Stakeholder)?Ok(Observer(result)):Ok(result);
    }
}
