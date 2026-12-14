using MarketApp.Application.Common.Results;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Users;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MarketApp.Infrastructure.Persistence;

namespace MarketApp.Api.Controllers;

[ApiController]
[Route("api/users")]
[Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.SystemAdmin)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class UsersController : ControllerBase
{
    private readonly IUserManagementService _userManagementService;

    public UsersController(
        IUserManagementService userManagementService)
    {
        _userManagementService = userManagementService;
    }

    // Minimal assignment picker; system administrators need no access to business branch pages.
    [HttpGet("assignment-branches")]
    public async Task<IActionResult> AssignmentBranches(
        [FromQuery] MarketApp.Application.DTOs.Sales.PageQuery query,
        [FromServices] AppDbContext db, CancellationToken ct)
    {
        var branches = db.Branches.AsNoTracking().OrderBy(b => b.Name).ThenBy(b => b.Id);
        var count = await branches.CountAsync(ct);
        var items = await branches.Skip((query.PageNumber-1)*query.PageSize).Take(query.PageSize)
            .Select(b => new { b.Id, b.Name, b.IsActive }).ToListAsync(ct);
        return Ok(new { items, totalCount=count, query.PageNumber, query.PageSize });
    }

    [HttpGet]
    [ProducesResponseType(typeof(MarketApp.Application.Common.PagedResult<MarketApp.Application.DTOs.Users.UserDetailsDto>), 200)]
    public async Task<IActionResult> List([FromQuery] MarketApp.Application.DTOs.Sales.PageQuery page, [FromServices] IPortalQueries queries, CancellationToken ct)
        => Ok(await queries.UsersAsync(page, false, ct));

    [HttpPut("{id:guid}/access")]
    [ProducesResponseType(typeof(MarketApp.Application.DTOs.Users.UserDetailsDto), 200)]
    public async Task<IActionResult> UpdateAccess(Guid id, UpdateUserAccessDto request, CancellationToken ct)
        => Ok(await _userManagementService.UpdateAccessAsync(id,
            Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value), request, ct));

    // Ahmed 2026-12-14: no e-mail. The admin issues a one-time code and hands it over outside the app (WhatsApp, in person).
    [HttpPost("{id:guid}/reset-code")]
    [ProducesResponseType(typeof(MarketApp.Application.DTOs.Authentication.ResetCodeDto), 200)]
    public async Task<IActionResult> ResetCode(Guid id, [FromServices] IPasswordRecoveryService recovery, CancellationToken ct)
        => Ok(await recovery.IssueCodeAsync(id,
            Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value), ct));

    [HttpPost]
    [ProducesResponseType(typeof(MarketApp.Application.DTOs.Users.UserDetailsDto), 201)]
    public async Task<IActionResult> Create(
        [FromBody] CreateUserRequestDto request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var actorId)) return Unauthorized();
        var result = await _userManagementService.CreateAsync(
            request, actorId,
            cancellationToken);

        return result.Status switch
        {
            UserManagementResultStatus.Success
                when result.User is not null
                => CreatedAtAction(
                    nameof(GetById),
                    new { id = result.User.Id },
                    result.User),

            UserManagementResultStatus.InvalidRequest
                => Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Invalid user details",
                    detail: result.Error),

            UserManagementResultStatus.Conflict
                => Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Account creation conflict",
                    detail: result.Error),

            _ => Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "Unable to create the account")
        };
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(MarketApp.Application.DTOs.Users.UserDetailsDto), 200)]
    public async Task<IActionResult> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var user = await _userManagementService.GetByIdAsync(
            id,
            cancellationToken);

        if (user is null)
        {
            return NotFound();
        }

        return Ok(user);
    }
}