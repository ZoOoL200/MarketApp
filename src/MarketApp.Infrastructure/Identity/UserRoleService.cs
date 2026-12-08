using System.ComponentModel.DataAnnotations;
using System.Data;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Users;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MarketApp.Infrastructure.Identity;

public sealed class UserRoleService : IUserRoleService
{
    private readonly AppDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole<Guid>> _roleManager;
    private readonly IUserManagementService _userManagementService;
    private readonly ILogger<UserRoleService> _logger;

    public UserRoleService(
        AppDbContext context,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole<Guid>> roleManager,
        IUserManagementService userManagementService,
        ILogger<UserRoleService> logger)
    {
        _context = context;
        _userManager = userManager;
        _roleManager = roleManager;
        _userManagementService = userManagementService;
        _logger = logger;
    }

    public Task<UserDetailsDto> SetStaffOperationalRolesAsync(
        Guid userId,
        Guid actorId,
        UpdateOperationalRolesDto request,
        CancellationToken cancellationToken = default)
    {
        return SetOperationalRolesAsync(
            userId,
            actorId,
            request,
            stakeholderTarget: false,
            cancellationToken: cancellationToken);
    }

    public Task<UserDetailsDto> SetStakeholderOperationalRolesAsync(
        Guid userId,
        Guid actorId,
        UpdateOperationalRolesDto request,
        CancellationToken cancellationToken = default)
    {
        return SetOperationalRolesAsync(
            userId,
            actorId,
            request,
            stakeholderTarget: true,
            cancellationToken: cancellationToken);
    }

    public async Task<UserDetailsDto> SetStakeholderSystemAdminAsync(
        Guid userId,
        Guid actorId,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty || actorId == Guid.Empty)
            throw new RequestException(400, "A valid target user and acting user are required.");
        if (userId == actorId)
            throw new RequestException(400, "You cannot change your own roles through this endpoint.");

        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var actor = await _context.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Id == actorId, cancellationToken);
        if (actor is null || !actor.IsActive || !await _userManager.IsInRoleAsync(actor, AppRoles.SystemAdmin))
            throw new RequestException(403, $"An active {AppRoles.SystemAdmin} account is required.");

        var target = await _context.Users.SingleOrDefaultAsync(user => user.Id == userId, cancellationToken)
            ?? throw new RequestException(404, "User not found.");
        var currentRoles = (await _userManager.GetRolesAsync(target)).ToArray();
        if (!currentRoles.Contains(AppRoles.Stakeholder) ||
            !currentRoles.All(role => role == AppRoles.Stakeholder || role == AppRoles.SystemAdmin || IsStaffRole(role)))
            throw new RequestException(400, "Only an owner (Stakeholder) account can be given SystemAdmin here.");
        if (!await _roleManager.RoleExistsAsync(AppRoles.SystemAdmin))
            throw new RequestException(409, $"The role '{AppRoles.SystemAdmin}' has not been initialized.");

        // The actor is another active SystemAdmin, so removing it here never leaves the system without one.
        var has = currentRoles.Contains(AppRoles.SystemAdmin);
        if (has != enabled)
        {
            EnsureSuccess(enabled
                    ? await _userManager.AddToRoleAsync(target, AppRoles.SystemAdmin)
                    : await _userManager.RemoveFromRoleAsync(target, AppRoles.SystemAdmin),
                enabled ? "Assigning SystemAdmin" : "Removing SystemAdmin");
            EnsureSuccess(await _userManager.UpdateSecurityStampAsync(target), "Updating the security stamp");
            var now = DateTime.UtcNow;
            await _context.AuthSessions
                .Where(session => session.UserId == userId && session.RevokedAtUtc == null)
                .ExecuteUpdateAsync(updates => updates.SetProperty(session => session.RevokedAtUtc, now), cancellationToken);
        }

        var updatedUser = await _userManagementService.GetByIdAsync(userId, cancellationToken)
            ?? throw new RequestException(404, "User not found.");
        await transaction.CommitAsync(cancellationToken);
        if (has != enabled)
            _logger.LogInformation("SystemAdmin {Change} on owner account. ActorId: {ActorId}; TargetUserId: {TargetUserId}.",
                enabled ? "granted" : "removed", actorId, userId);
        return updatedUser;
    }

    private async Task<UserDetailsDto> SetOperationalRolesAsync(
        Guid userId,
        Guid actorId,
        UpdateOperationalRolesDto request,
        bool stakeholderTarget,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty || actorId == Guid.Empty)
        {
            throw new RequestException(
                400,
                "A valid target user and acting user are required.");
        }

        ValidateRequest(request);

        var requestedRoles = request.Roles
            .OrderBy(role => role, StringComparer.Ordinal)
            .ToArray();

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);

        var requiredActorRole = AppRoles.SystemAdmin;

        // Check the actor in the database as well as in the controller.
        var actor = await _context.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(
                user => user.Id == actorId,
                cancellationToken);

        if (actor is null ||
            !actor.IsActive ||
            !await _userManager.IsInRoleAsync(
                actor,
                requiredActorRole))
        {
            throw new RequestException(
                403,
                $"An active {requiredActorRole} account is required.");
        }

        if (userId == actorId)
        {
            throw new RequestException(
                400,
                "You cannot change your own roles through this endpoint.");
        }

        var target = await _context.Users
            .SingleOrDefaultAsync(
                user => user.Id == userId,
                cancellationToken)
            ?? throw new RequestException(
                404,
                "User not found.");

        var currentRoles = (
            await _userManager.GetRolesAsync(target)
        ).ToArray();

        if (stakeholderTarget)
        {
            var validStakeholder =
                currentRoles.Contains(AppRoles.Stakeholder) &&
                currentRoles.All(role =>
                    role == AppRoles.Stakeholder ||
                    role == AppRoles.SystemAdmin ||
                    IsStaffRole(role));

            if (!validStakeholder)
            {
                throw new RequestException(
                    400,
                    "This endpoint manages existing stakeholder accounts "
                    + "only. SystemAdmin accounts cannot be changed here.");
            }
        }
        else
        {
            var validStaff =
                currentRoles.Length > 0 &&
                currentRoles.All(IsStaffRole);

            if (!validStaff)
            {
                throw new RequestException(
                    400,
                    "This endpoint manages ordinary staff only. "
                    + "Stakeholder and SystemAdmin accounts "
                    + "cannot be changed here.");
            }
        }

        foreach (var role in requestedRoles)
        {
            if (!await _roleManager.RoleExistsAsync(role))
            {
                throw new RequestException(
                    409,
                    $"The role '{role}' has not been initialized.");
            }
        }

        var previousOperationalRoles = currentRoles
            .Where(IsOperationalRole)
            .OrderBy(role => role, StringComparer.Ordinal)
            .ToArray();

        var retainedRoles = currentRoles
            .Where(role => !IsOperationalRole(role))
            .ToArray();

        if (retainedRoles.Length == 0 &&
            requestedRoles.Length == 0)
        {
            throw new RequestException(
                400,
                "The account must retain at least one role. "
                + "To prevent login, deactivate the staff account "
                + "through the access endpoint.");
        }

        var rolesToRemove = previousOperationalRoles
            .Except(requestedRoles, StringComparer.Ordinal)
            .ToArray();

        var rolesToAdd = requestedRoles
            .Except(previousOperationalRoles, StringComparer.Ordinal)
            .ToArray();

        var changed =
            rolesToRemove.Length > 0 ||
            rolesToAdd.Length > 0;

        if (changed)
        {
            if (rolesToRemove.Length > 0)
            {
                EnsureSuccess(
                    await _userManager.RemoveFromRolesAsync(
                        target,
                        rolesToRemove),
                    "Removing operational roles");
            }

            if (rolesToAdd.Length > 0)
            {
                EnsureSuccess(
                    await _userManager.AddToRolesAsync(
                        target,
                        rolesToAdd),
                    "Assigning operational roles");
            }

            // Existing JWTs fail the security-stamp check.
            EnsureSuccess(
                await _userManager.UpdateSecurityStampAsync(target),
                "Updating the security stamp");

            // Existing refresh sessions are also revoked.
            var now = DateTime.UtcNow;

            await _context.AuthSessions
                .Where(session =>
                    session.UserId == userId &&
                    session.RevokedAtUtc == null)
                .ExecuteUpdateAsync(
                    updates => updates.SetProperty(
                        session => session.RevokedAtUtc,
                        now),
                    cancellationToken);
        }

        var updatedUser =
            await _userManagementService.GetByIdAsync(
                userId,
                cancellationToken)
            ?? throw new RequestException(
                404,
                "User not found.");

        await transaction.CommitAsync(cancellationToken);

        if (changed)
        {
            _logger.LogInformation(
                "Operational roles changed. ActorId: {ActorId}; "
                + "TargetUserId: {TargetUserId}; "
                + "PreviousRoles: {PreviousRoles}; "
                + "NewRoles: {NewRoles}.",
                actorId,
                userId,
                string.Join(", ", previousOperationalRoles),
                string.Join(", ", requestedRoles));
        }

        return updatedUser;
    }

    private static bool IsOperationalRole(string role)
    {
        return role is
            AppRoles.FinanceManager or
            AppRoles.SystemAuditor or
            AppRoles.PurchasingManager or
            AppRoles.WarehouseOperator;
    }

    private static bool IsStaffRole(string role)
    {
        return role is
            AppRoles.FinanceManager or
            AppRoles.SystemAuditor or
            AppRoles.PurchasingManager or
            AppRoles.WarehouseOperator or
            AppRoles.BranchManager or
            AppRoles.Seller;
    }

    private static void ValidateRequest(
        UpdateOperationalRolesDto request)
    {
        if (request is null)
        {
            throw new RequestException(
                400,
                "A request body is required.");
        }

        var results = new List<ValidationResult>();

        if (!Validator.TryValidateObject(
                request,
                new ValidationContext(request),
                results,
                validateAllProperties: true))
        {
            throw new RequestException(
                400,
                string.Join(
                    " ",
                    results.Select(result =>
                        result.ErrorMessage ?? "Invalid request.")));
        }
    }

    private static void EnsureSuccess(
        IdentityResult result,
        string operation)
    {
        if (result.Succeeded)
        {
            return;
        }

        throw new RequestException(
            409,
            $"{operation} failed: "
            + string.Join(
                "; ",
                result.Errors.Select(error => error.Description)));
    }
}