using System.Security.Claims;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Users;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketApp.Api.Controllers;

[ApiController]
[Route("api")]
[ResponseCache(
    NoStore = true,
    Location = ResponseCacheLocation.None)]
public sealed class UserRolesController : ControllerBase
{
    private readonly IUserRoleService _userRoleService;

    public UserRolesController(IUserRoleService userRoleService)
    {
        _userRoleService = userRoleService;
    }

    [HttpPut("users/{id:guid}/operational-roles")]
    [Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.SystemAdmin)]
    [ProducesResponseType(
        typeof(UserDetailsDto),
        StatusCodes.Status200OK)]
    public async Task<IActionResult> SetStaffOperationalRoles(
        Guid id,
        [FromBody] UpdateOperationalRolesDto request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                out var actorId) ||
            actorId == Guid.Empty)
        {
            return Unauthorized();
        }

        var result =
            await _userRoleService.SetStaffOperationalRolesAsync(
                id,
                actorId,
                request,
                cancellationToken);

        return Ok(result);
    }

    [HttpPut("admin/stakeholders/{id:guid}/operational-roles")]
    [Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.SystemAdmin)]
    [ProducesResponseType(
        typeof(UserDetailsDto),
        StatusCodes.Status200OK)]
    public async Task<IActionResult> SetStakeholderOperationalRoles(
        Guid id,
        [FromBody] UpdateOperationalRolesDto request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                out var actorId) ||
            actorId == Guid.Empty)
        {
            return Unauthorized();
        }

        var result =
            await _userRoleService.SetStakeholderOperationalRolesAsync(
                id,
                actorId,
                request,
                cancellationToken);

        return Ok(result);
    }

    [HttpPut("admin/stakeholders/{id:guid}/system-admin")]
    [Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.SystemAdmin)]
    [ProducesResponseType(typeof(UserDetailsDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> SetStakeholderSystemAdmin(
        Guid id,
        [FromBody] SetSystemAdminDto request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) || actorId == Guid.Empty)
            return Unauthorized();
        return Ok(await _userRoleService.SetStakeholderSystemAdminAsync(id, actorId, request.Enabled, cancellationToken));
    }
}
