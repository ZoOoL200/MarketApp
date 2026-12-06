using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Results;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.DTOs.StockTransfers;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketApp.Api.Controllers;

[ApiController]
[Route("api/stock-transfers")]
[Authorize(
    Policy = "AuthenticatedUser",
    Roles = AppRoles.Stakeholder + ","
        + AppRoles.WarehouseOperator + ","
        + AppRoles.BranchManager)]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
public class StockTransfersController : ControllerBase
{
    private readonly IStockTransferService _transferService;
    private readonly IStockTransferAccessService _accessService;

    public StockTransfersController(
        IStockTransferService transferService,
        IStockTransferAccessService accessService)
    {
        _transferService = transferService;
        _accessService = accessService;
    }

    [HttpGet]
    [ProducesResponseType(
        typeof(PagedResult<StockTransferDto>),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<StockTransferDto>>> List(
        [FromQuery] PageQuery page,
        CancellationToken cancellationToken)
    {
        var result = await _accessService.GetPageAsync(
            User,
            page,
            cancellationToken);

        return HidePrices?Ok(new {items=result.Items.Select(Observer),result.TotalCount,result.PageNumber,result.PageSize,result.TotalPages,result.HasNextPage,result.HasPreviousPage}):Ok(result);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<StockTransferDto>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var transfer = await _accessService.GetByIdAsync(
            User,
            id,
            cancellationToken);

        // The same response is used for missing and inaccessible records.
        if (transfer is null)
        {
            return NotFound();
        }

        return HidePrices?Ok(Observer(transfer)):Ok(transfer);
    }

    private bool HidePrices => User.IsInRole(AppRoles.Stakeholder) || User.IsInRole(AppRoles.WarehouseOperator);
    private object Present(StockTransferDto t) => HidePrices ? Observer(t) : t;
    private static object Observer(StockTransferDto t)=>new {t.Id,t.Number,t.Status,t.WaitingFor,t.SourceLocationId,t.DestinationLocationId,t.SourceLocationName,t.DestinationLocationName,t.Notes,t.CreatedAtUtc,t.ShippedAtUtc,t.ReceivedAtUtc,t.ReturnReason,t.ReturnRequestedAtUtc,t.ReturnedAtUtc,lines=t.Lines.Select(l=>new {l.Id,l.LineNumber,l.ProductId,l.Quantity})};
    [HttpPost]
    [Authorize(
        Policy = "AuthenticatedUser",
        Roles = AppRoles.WarehouseOperator + "," + AppRoles.BranchManager)]
    public async Task<ActionResult<StockTransferDto>> Create(
        [FromBody] CreateStockTransferDto request,
        CancellationToken cancellationToken)
    {
        if (!await _accessService.CanCreateAsync(User, request.SourceLocationId, request.DestinationLocationId, cancellationToken)) return Forbid();
        var result = await _transferService.CreateAsync(
            request,
            cancellationToken);

        if (result.Status != StockTransferResultStatus.Success)
        {
            return Failure(result);
        }

        var transfer = result.Transfer!;

        return CreatedAtAction(
            nameof(GetById),
            new { id = transfer.Id },
            Present(await _accessService.GetByIdAsync(User,transfer.Id,cancellationToken) ?? transfer));
    }

    [HttpPost("{id:guid}/ship")]
    [Authorize(
        Policy = "AuthenticatedUser",
        Roles = AppRoles.WarehouseOperator + "," + AppRoles.BranchManager)]
    public async Task<ActionResult<StockTransferDto>> Ship(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!await _accessService.CanManageSourceAsync(User, id, cancellationToken)) return NotFound();
        return ToActionResult(
            await _transferService.ShipAsync(
                id,
                cancellationToken));
    }

    [HttpPost("{id:guid}/receive")]
    [Authorize(
        Policy = "AuthenticatedUser",
        Roles = AppRoles.BranchManager + "," + AppRoles.WarehouseOperator)]
    public async Task<ActionResult<StockTransferDto>> Receive(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                out var actorUserId)
            || actorUserId == Guid.Empty)
        {
            return Unauthorized();
        }

        if (!await _accessService.CanManageDestinationAsync(
                User,
                id,
                cancellationToken))
        {
            return NotFound();
        }

        return ToActionResult(
            await _transferService.ReceiveAsync(
                id,
                actorUserId,
                cancellationToken));
    }

    [HttpPost("{id:guid}/cancel")]
    [Authorize(
        Policy = "AuthenticatedUser",
        Roles = AppRoles.WarehouseOperator + "," + AppRoles.BranchManager)]
    public async Task<ActionResult<StockTransferDto>> Cancel(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!await _accessService.CanManageSourceAsync(User, id, cancellationToken)) return NotFound();
        return ToActionResult(
            await _transferService.CancelAsync(
                id,
                cancellationToken));
    }

    [HttpPost("{id:guid}/request-return")]
    [Authorize(
        Policy = "AuthenticatedUser",
        Roles = AppRoles.WarehouseOperator + ","
            + AppRoles.BranchManager)]
    public async Task<ActionResult<StockTransferDto>> RequestReturn(
        Guid id,
        [FromBody] RequestStockTransferReturnDto request,
        CancellationToken cancellationToken)
    {
        // Either responsible endpoint operator may request a physical return.
        if (!await _accessService.CanManageSourceAsync(User, id, cancellationToken)
            && !await _accessService.CanManageDestinationAsync(
                User,
                id,
                cancellationToken))
        {
            return NotFound();
        }

        return ToActionResult(
            await _transferService.RequestReturnAsync(
                id,
                request,
                cancellationToken));
    }

    [HttpPost("{id:guid}/confirm-return")]
    [Authorize(
        Policy = "AuthenticatedUser",
        Roles = AppRoles.WarehouseOperator + "," + AppRoles.BranchManager)]
    public async Task<ActionResult<StockTransferDto>> ConfirmReturn(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!await _accessService.CanManageSourceAsync(User, id, cancellationToken)) return NotFound();
        return ToActionResult(
            await _transferService.ConfirmReturnAsync(
                id,
                cancellationToken));
    }

    private ActionResult<StockTransferDto> ToActionResult(
        StockTransferResult result)
    {
        if (result.Status != StockTransferResultStatus.Success)
        {
            return Failure(result);
        }

        return Ok(Present(result.Transfer!));
    }

    private ObjectResult Failure(StockTransferResult result)
    {
        var statusCode = result.Status switch
        {
            StockTransferResultStatus.NotFound =>
                StatusCodes.Status404NotFound,

            StockTransferResultStatus.InvalidRequest =>
                StatusCodes.Status400BadRequest,

            StockTransferResultStatus.Conflict =>
                StatusCodes.Status409Conflict,

            _ => throw new InvalidOperationException(
                "Unexpected stock transfer result.")
        };

        return Problem(
            statusCode: statusCode,
            title: "Transfer operation could not be completed.",
            detail: result.Error);
    }
}