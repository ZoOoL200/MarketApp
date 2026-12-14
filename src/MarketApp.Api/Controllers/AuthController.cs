using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Authentication;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;

namespace MarketApp.Api.Controllers;

[ApiController]
[Route("api/auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AuthController : ControllerBase
{
    private readonly IIdentityService _identityService;
    private readonly IAuthSessionService _authSessionService;
    private readonly IPasswordRecoveryService _passwordRecoveryService;

    public AuthController(
        IIdentityService identityService,
        IAuthSessionService authSessionService,
        IPasswordRecoveryService passwordRecoveryService)
    {
        _identityService = identityService;
        _authSessionService = authSessionService;
        _passwordRecoveryService = passwordRecoveryService;
    }

    [Authorize(Policy="AuthenticatedUser"),HttpGet("profile")]
    [ProducesResponseType(typeof(MarketApp.Application.DTOs.Users.UserDetailsDto), 200)]
    public async Task<IActionResult> Profile([FromServices]IUserManagementService users,CancellationToken ct)
    {
        if(!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out var id))return Unauthorized();
        var profile = await users.GetByIdAsync(id,ct);
        return Ok(profile is not null && User.IsInRole(AppRoles.Stakeholder) &&
            profile.Roles.Any(role => role != AppRoles.Stakeholder && !OwnerAccess.OperationalRoles.Contains(role))
            ? profile with { Roles = [AppRoles.Stakeholder], BranchIds = [] } : profile);
    }

    // A signed-in user replaces their own password; every session ends and they sign in again.
    [Authorize(Policy="AuthenticatedUser"),EnableRateLimiting("Authentication"),HttpPost("change-password")]
    [ProducesResponseType(204)]
    public async Task<IActionResult> ChangePassword([FromBody] MarketApp.Application.DTOs.Users.ChangePasswordDto request,[FromServices]IUserManagementService users,CancellationToken ct)
    {
        if(!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out var id))return Unauthorized();
        await users.ChangeOwnPasswordAsync(id,request,ct);
        return NoContent();
    }

    [AllowAnonymous]
    [EnableRateLimiting("Authentication")]
    [HttpPost("login")]
    [ProducesResponseType(typeof(AuthResponseDto), 200)]
    public async Task<IActionResult> Login(
        [FromBody] LoginRequestDto request,
        CancellationToken cancellationToken)
    {
        var principal =
            await _identityService.AuthenticateAsync(request);

        if (principal is null)
        {
            return AuthenticationFailed();
        }

        var response = await _authSessionService.CreateAsync(
            principal,
            cancellationToken);

        if (response is null)
        {
            return AuthenticationFailed();
        }

        HttpContext.Items["AuditLoginPrincipal"] = principal;
        return Ok(response);
    }

    [AllowAnonymous]
    [EnableRateLimiting("Authentication")]
    [HttpPost("refresh")]
    [ProducesResponseType(typeof(AuthResponseDto), 200)]
    public async Task<IActionResult> Refresh(
        [FromBody] RefreshRequestDto request,
        CancellationToken cancellationToken)
    {
        var response = await _authSessionService.RefreshAsync(
            request.RefreshToken,
            cancellationToken);

        if (response is null)
        {
            return AuthenticationFailed();
        }

        return Ok(response);
    }

    [Authorize(Policy = "AuthenticatedUser")]
    [HttpPost("logout")]
    [ProducesResponseType(204)]
    public async Task<IActionResult> Logout(
        CancellationToken cancellationToken)
    {
        await _authSessionService.LogoutAsync(
            User,
            cancellationToken);

        return NoContent();
    }

    [Authorize(Policy = "AuthenticatedUser")]
    [HttpGet("me")]
    [ProducesResponseType(typeof(MarketApp.Api.Models.CurrentUserResponse), 200)]
    public IActionResult Me()
    {
        return Ok(new
        {
            userId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            userName = User.Identity?.Name,
            sessionId = User.FindFirstValue(AppClaimTypes.SessionId),
            roles = User.FindAll(ClaimTypes.Role)
                .Select(claim => claim.Value)
                .Distinct()
                .ToArray()
        });
    }

    private ObjectResult AuthenticationFailed()
    {
        return Problem(
            statusCode: StatusCodes.Status401Unauthorized,
            title: "Authentication failed",
            detail: "The credentials or session are invalid or unavailable.");
    }

    // Ahmed 2026-12-14: the user sets a new password with the one-time code the system admin gave them.
    [AllowAnonymous]
    [EnableRateLimiting("PasswordRecovery")]
    [HttpPost("reset-with-code")]
    [ProducesResponseType(204)]
    public async Task<IActionResult> ResetWithCode(
        [FromBody] ResetWithCodeRequestDto request,
        CancellationToken cancellationToken)
    {
        if (!await _passwordRecoveryService.ResetWithCodeAsync(request, cancellationToken))
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Password reset failed",
                detail: "The code is invalid, used or expired, or the new password does not meet the requirements.");
        }

        return NoContent();
    }
}
