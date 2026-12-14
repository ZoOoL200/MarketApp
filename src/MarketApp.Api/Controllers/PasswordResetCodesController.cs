using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Authentication;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketApp.Api.Controllers;

// Ahmed 2026-12-14: no e-mail. The owner (for staff) and the system admin (for anyone) issue a one-time reset
// code and pass it on outside the app (WhatsApp, in person).
[ApiController, Route("api")]
[Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.Stakeholder + "," + AppRoles.SystemAdmin)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PasswordResetCodesController(IPasswordRecoveryService recovery) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet("reset-code-targets")]
    [ProducesResponseType(typeof(PagedResult<ResetTargetDto>), 200)]
    public async Task<IActionResult> Targets([FromQuery] PageQuery page, CancellationToken ct)
        => Ok(await recovery.TargetsAsync(Actor, page, ct));

    [HttpPost("users/{id:guid}/reset-code")]
    [ProducesResponseType(typeof(ResetCodeDto), 200)]
    public async Task<IActionResult> ResetCode(Guid id, CancellationToken ct)
        => Ok(await recovery.IssueCodeAsync(id, Actor, ct));
}
