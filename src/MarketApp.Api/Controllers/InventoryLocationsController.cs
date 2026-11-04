using MarketApp.Application.Common;
using MarketApp.Application.Common.Results;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.InventoryLocations;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketApp.Api.Controllers;

[ApiController]
[Route("api/inventory-locations")]
[Authorize(
    Policy = "AuthenticatedUser",
    Roles = AppRoles.Stakeholder + "," + AppRoles.PurchasingManager + "," + AppRoles.WarehouseOperator + "," + AppRoles.BranchManager + "," + AppRoles.Seller)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class InventoryLocationsController : ControllerBase
{
    private readonly IInventoryLocationService _locationService;
    private readonly IPortalQueries _queries;
    private readonly IStockTransferAccessService _access;

    public InventoryLocationsController(
        IInventoryLocationService locationService,IPortalQueries queries, IStockTransferAccessService access)
    {
        _locationService = locationService;
        _queries=queries; _access=access;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<InventoryLocationDto>>> GetPage(
        [FromQuery] InventoryLocationQueryDto query,
        CancellationToken cancellationToken)
    {
        var page = await _queries.LocationsAsync(
            User,query,
            cancellationToken);

        return Ok(page);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<InventoryLocationDto>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var location = await _queries.LocationAsync(
            User,id,
            cancellationToken);

        if (location is null)
        {
            return NotFound();
        }

        return Ok(location);
    }

    [HttpPost]
    [Authorize(
        Policy = "AuthenticatedUser",
        Roles = AppRoles.Stakeholder + "," + AppRoles.BranchManager + "," + AppRoles.WarehouseOperator)]
    public async Task<ActionResult<InventoryLocationDto>> Create(
        [FromBody] CreateInventoryLocationDto request,
        CancellationToken cancellationToken)
    {
        if (!User.IsInRole(AppRoles.Stakeholder))
        {
            if (request.BranchId.HasValue)
            {
                if (!User.IsInRole(AppRoles.BranchManager) || await _queries.BranchAsync(User, request.BranchId.Value, cancellationToken) is null) return Forbid();
            }
            else if (!User.IsInRole(AppRoles.WarehouseOperator)) return Forbid();
        }
        var result = await _locationService.CreateAsync(
            request,
            cancellationToken);

        if (result.Status != InventoryLocationSaveStatus.Success)
        {
            return SaveFailure(result.Status);
        }

        var location = result.Location!;

        return CreatedAtAction(
            nameof(GetById),
            new { id = location.Id },
            location);
    }

    [HttpPut("{id:guid}")]
    [Authorize(
        Policy = "AuthenticatedUser",
        Roles = AppRoles.Stakeholder + "," + AppRoles.BranchManager + "," + AppRoles.WarehouseOperator)]
    public async Task<ActionResult<InventoryLocationDto>> Update(
        Guid id,
        [FromBody] SaveInventoryLocationDto request,
        CancellationToken cancellationToken)
    {
        if (!User.IsInRole(AppRoles.Stakeholder) && !await _access.CanOperateLocationAsync(User, id, cancellationToken)) return NotFound();
        var result = await _locationService.UpdateAsync(
            id,
            request,
            cancellationToken);

        if (result.Status != InventoryLocationSaveStatus.Success)
        {
            return SaveFailure(result.Status);
        }

        return Ok(result.Location);
    }

    private ObjectResult SaveFailure(
        InventoryLocationSaveStatus status)
    {
        return status switch
        {
            InventoryLocationSaveStatus.NotFound => Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Inventory location not found."),

            InventoryLocationSaveStatus.DuplicateCode => Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Location code already exists.",
                detail: "Another inventory location uses this code."),

            InventoryLocationSaveStatus.BranchNotFound => Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid branch.",
                detail: "Choose an existing branch, or use null "
                    + "for a central location."),

            InventoryLocationSaveStatus.BranchInactive => Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Branch is inactive.",
                detail: "Activate the branch before creating a "
                    + "location or saving an active location."),

            _ => throw new InvalidOperationException(
                "Unexpected inventory location save result.")
        };
    }
}