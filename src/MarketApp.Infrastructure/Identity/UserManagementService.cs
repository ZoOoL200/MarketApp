using System.ComponentModel.DataAnnotations;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.Common.Results;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Users;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MarketApp.Infrastructure.Identity;

public class UserManagementService : IUserManagementService
{
    private readonly AppDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole<Guid>> _roleManager;

    public UserManagementService(
        AppDbContext context,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole<Guid>> roleManager)
    {
        _context = context;
        _userManager = userManager;
        _roleManager = roleManager;
    }

    public async Task<UserManagementResult> CreateAsync(
        CreateUserRequestDto request,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        var validationError = ValidateRequest(request);

        if (validationError is not null)
        {
            return new UserManagementResult(
                UserManagementResultStatus.InvalidRequest,
                Error: validationError);
        }

        return await CreateAccountAsync(
            request.UserName.Trim(),
            request.FullName.Trim(),
            request.Email.Trim(),
            request.Password,
            request.GetRequestedRoles(),
            request.BranchIds.ToArray(),
            actorId,
            cancellationToken);
    }

    public async Task<UserManagementResult> CreateStakeholderAsync(
        CreateStakeholderRequestDto request,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        // Stakeholder accounts can only be created by an active SystemAdmin.
        var actor = await _userManager.FindByIdAsync(actorId.ToString());

        if (actor is null ||
            !actor.IsActive ||
            !await _userManager.IsInRoleAsync(
                actor,
                AppRoles.SystemAdmin))
        {
            throw new RequestException(
                403,
                "Only an active SystemAdmin can create stakeholder accounts.");
        }

        var validationError = ValidateRequest(request);

        if (validationError is not null)
        {
            return new UserManagementResult(
                UserManagementResultStatus.InvalidRequest,
                Error: validationError);
        }

        return await CreateAccountAsync(
            request.UserName.Trim(),
            request.FullName.Trim(),
            request.Email.Trim(),
            request.Password,
            [AppRoles.Stakeholder, ..request.OperationalRoles],
            Array.Empty<Guid>(),
            actorId,
            cancellationToken);
    }

    public async Task<UserDetailsDto?> GetByIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await _context.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.Id == userId,
                cancellationToken);

        if (user is null)
        {
            return null;
        }

        var roles = await _userManager.GetRolesAsync(user);

        var branchIds = await _context.UserBranchAssignments
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderBy(x => x.BranchId)
            .Select(x => x.BranchId)
            .ToArrayAsync(cancellationToken);

        return new UserDetailsDto(
            user.Id,
            user.UserName ?? string.Empty,
            user.FullName,
            user.Email ?? string.Empty,
            user.IsActive,
            user.EmailConfirmed,
            user.CreatedAtUtc,
            roles.OrderBy(role => role, StringComparer.Ordinal).ToArray(),
            branchIds);
    }

    public async Task<PagedResult<UserDetailsDto>> GetPageAsync(
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
    {
        if (pageNumber < 1 ||
            pageNumber > 1_000_000 ||
            pageSize < 1 ||
            pageSize > 100)
        {
            throw new RequestException(
                400,
                "Invalid page parameters.");
        }

        var count = await _context.Users.CountAsync(ct);

        var ids = await _context.Users
            .AsNoTracking()
            .OrderBy(user => user.UserName)
            .ThenBy(user => user.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(user => user.Id)
            .ToListAsync(ct);

        var items = new List<UserDetailsDto>();

        foreach (var id in ids)
        {
            var user = await GetByIdAsync(id, ct);

            if (user is not null)
            {
                items.Add(user);
            }
        }

        return new PagedResult<UserDetailsDto>(
            items,
            count,
            pageNumber,
            pageSize);
    }

    public async Task<UserDetailsDto> UpdateAccessAsync(
        Guid userId,
        Guid actorId,
        UpdateUserAccessDto request,
        CancellationToken ct = default)
    {
        if (request.BranchIds is null ||
            request.BranchIds.Count > 100 ||
            request.BranchIds.Contains(Guid.Empty))
        {
            throw new RequestException(
                400,
                "Invalid branch assignments.");
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync(ct);

        var user = await _context.Users
            .SingleOrDefaultAsync(
                item => item.Id == userId,
                ct)
            ?? throw new RequestException(
                404,
                "User not found.");

        var roles = await _userManager.GetRolesAsync(user);

        // Only ordinary staff can be managed through this endpoint.
        // This also rejects accounts with any unknown or privileged role.
        var isStaff =
            roles.Count > 0 &&
            roles.All(IsStaffRole);

        if (user.Id == actorId || !isStaff)
        {
            throw new RequestException(
                400,
                "This endpoint manages other staff accounts only. "
                + "It cannot alter Stakeholder or SystemAdmin access.");
        }

        if (request.Roles is { } requested)
        {
            var actor = await _context.Users.SingleOrDefaultAsync(u => u.Id == actorId, ct);
            if (actor is null || !actor.IsActive || !await _userManager.IsInRoleAsync(actor, AppRoles.SystemAdmin))
                throw new RequestException(403, "An active SystemAdmin account is required.");

            if (requested.Count is < 1 or > 6 || !requested.All(IsStaffRole)
                || requested.Distinct(StringComparer.Ordinal).Count() != requested.Count)
                throw new RequestException(400, "اختر أدوار موظف صالحة دون تكرار.");
        }

        var effectiveRoles = request.Roles ?? roles;
        var branchIds = request.BranchIds
            .Distinct()
            .ToArray();

        var needsBranches =
            effectiveRoles.Contains(AppRoles.BranchManager) ||
            effectiveRoles.Contains(AppRoles.Seller);

        if (request.IsActive &&
            needsBranches &&
            branchIds.Length == 0)
        {
            throw new RequestException(
                400,
                "Active branch staff need at least one assigned branch.");
        }

        if (!needsBranches && branchIds.Length > 0)
        {
            throw new RequestException(
                400,
                "Branch assignments require the BranchManager "
                + "or Seller role.");
        }

        var activeBranchCount = await _context.Branches
            .CountAsync(
                branch =>
                    branchIds.Contains(branch.Id) &&
                    branch.IsActive,
                ct);

        if (activeBranchCount != branchIds.Length)
        {
            throw new RequestException(
                400,
                "Every assigned branch must exist and be active.");
        }

        if (request.Roles is not null)
        {
            var remove = roles.Except(effectiveRoles).ToArray();
            var add = effectiveRoles.Except(roles).ToArray();
            foreach (var role in add)
                if (!await _roleManager.RoleExistsAsync(role))
                    throw new RequestException(409, "أحد الأدوار غير متاح حالياً.");
            if (remove.Length > 0 && !(await _userManager.RemoveFromRolesAsync(user, remove)).Succeeded)
                throw new RequestException(409, "تعذّر تحديث الأدوار. حدّث القائمة ثم حاول مجددًا.");
            if (add.Length > 0 && !(await _userManager.AddToRolesAsync(user, add)).Succeeded)
                throw new RequestException(409, "تعذّر تحديث الأدوار. حدّث القائمة ثم حاول مجددًا.");
        }

        user.IsActive = request.IsActive;
        user.ConcurrencyStamp = Guid.NewGuid().ToString();

        var previousAssignments = await _context.UserBranchAssignments
            .Where(assignment => assignment.UserId == userId)
            .ToListAsync(ct);

        _context.UserBranchAssignments.RemoveRange(
            previousAssignments.Where(
                assignment => !branchIds.Contains(assignment.BranchId)));

        var previousBranchIds = previousAssignments
            .Select(assignment => assignment.BranchId);

        var newAssignments = branchIds
            .Except(previousBranchIds)
            .Select(branchId => new ApplicationUserBranch
            {
                UserId = userId,
                BranchId = branchId
            });

        _context.UserBranchAssignments.AddRange(newAssignments);

        // Invalidate access and refresh sessions in the same transaction.
        user.SecurityStamp = Guid.NewGuid().ToString();

        var now = DateTime.UtcNow;

        await _context.AuthSessions
            .Where(session =>
                session.UserId == userId &&
                session.RevokedAtUtc == null)
            .ExecuteUpdateAsync(
                updates => updates.SetProperty(
                    session => session.RevokedAtUtc,
                    now),
                ct);

        await _context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return (await GetByIdAsync(userId, ct))!;
    }

    // Unambiguous characters only (no 0/O, 1/l/I) so it can be read out or written down without mistakes.
    private const string TemporaryAlphabet = "23456789abcdefghjkmnpqrstuvwxyz";

    public async Task<string> SetTemporaryPasswordAsync(Guid userId, Guid actorId, CancellationToken ct = default)
    {
        var actor = await _context.Users.SingleOrDefaultAsync(u => u.Id == actorId, ct);
        if (actor is null || !actor.IsActive || !await _userManager.IsInRoleAsync(actor, AppRoles.SystemAdmin))
            throw new RequestException(403, "An active SystemAdmin account is required.");
        var user = await _context.Users.SingleOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new RequestException(404, "User not found.");
        var roles = await _userManager.GetRolesAsync(user);
        // Same reach as access changes: other staff only. Owners and admins use the e-mail reset link.
        if (user.Id == actorId || roles.Count == 0 || !roles.All(IsStaffRole))
            throw new RequestException(400, "كلمة المرور المؤقتة للموظفين فقط. المالك يستخدم رابط إعادة التعيين على بريده.");
        if (!user.IsActive) throw new RequestException(409, "فعّل الحساب أولاً.");

        var password = string.Create(10, 0, (chars, _) =>
        {
            for (var i = 0; i < chars.Length; i++)
                chars[i] = TemporaryAlphabet[System.Security.Cryptography.RandomNumberGenerator.GetInt32(TemporaryAlphabet.Length)];
        });

        await using var transaction = await _context.Database.BeginTransactionAsync(ct);
        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        var reset = await _userManager.ResetPasswordAsync(user, token, password);
        if (!reset.Succeeded) throw new RequestException(409, "تعذّر تعيين كلمة المرور. حاول مجدداً.");
        await _userManager.SetLockoutEndDateAsync(user, null);
        await _userManager.ResetAccessFailedCountAsync(user);
        var now = DateTime.UtcNow;
        await _context.AuthSessions.Where(s => s.UserId == userId && s.RevokedAtUtc == null)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.RevokedAtUtc, now), ct);
        // The password itself is never written to the audit log.
        var audit = _context.CreateAuditEvent("ApplicationUser", "PasswordReset");
        audit.EntityId = userId.ToString();
        audit.ChangesJson = System.Text.Json.JsonSerializer.Serialize(new { UserName = user.UserName, TemporaryPassword = true });
        _context.AuditEvents.Add(audit);
        await _context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return password;
    }

    public async Task ChangeOwnPasswordAsync(Guid userId, ChangePasswordDto request, CancellationToken ct = default)
    {
        var user = await _context.Users.SingleOrDefaultAsync(u => u.Id == userId && u.IsActive, ct)
            ?? throw new RequestException(404, "User not found.");
        if (request.NewPassword == request.CurrentPassword)
            throw new RequestException(400, "اختر كلمة مرور مختلفة عن الحالية.");
        await using var transaction = await _context.Database.BeginTransactionAsync(ct);
        var result = await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
            throw new RequestException(400, result.Errors.Any(e => e.Code == "PasswordMismatch")
                ? "كلمة المرور الحالية غير صحيحة." : "كلمة المرور الجديدة غير مقبولة.");
        var now = DateTime.UtcNow;
        await _context.AuthSessions.Where(s => s.UserId == userId && s.RevokedAtUtc == null)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.RevokedAtUtc, now), ct);
        var audit = _context.CreateAuditEvent("ApplicationUser", "PasswordChanged");
        audit.EntityId = userId.ToString();
        audit.ChangesJson = "{}";
        _context.AuditEvents.Add(audit);
        await _context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private async Task<UserManagementResult> CreateAccountAsync(
        string userName,
        string fullName,
        string email,
        string password,
        string[] roles,
        Guid[] branchIds,
        Guid? createdByUserId,
        CancellationToken cancellationToken)
    {
        foreach (var role in roles)
        {
            if (!await _roleManager.RoleExistsAsync(role))
            {
                return new UserManagementResult(
                    UserManagementResultStatus.Conflict,
                    Error: $"The role '{role}' has not been initialized.");
            }
        }

        if (await _userManager.FindByNameAsync(userName) is not null)
        {
            return new UserManagementResult(
                UserManagementResultStatus.Conflict,
                Error: "This username is already in use.");
        }

        if (await _userManager.FindByEmailAsync(email) is not null)
        {
            return new UserManagementResult(
                UserManagementResultStatus.Conflict,
                Error: "This email address is already in use.");
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                cancellationToken);

        try
        {
            var activeBranchCount = await _context.Branches
                .AsNoTracking()
                .CountAsync(
                    branch =>
                        branchIds.Contains(branch.Id) &&
                        branch.IsActive,
                    cancellationToken);

            if (activeBranchCount != branchIds.Length)
            {
                return new UserManagementResult(
                    UserManagementResultStatus.InvalidRequest,
                    Error: "Every assigned branch must exist and be active.");
            }

            var user = new ApplicationUser
            {
                UserName = userName,
                FullName = fullName,
                Email = email,
                IsActive = true,
                EmailConfirmed = false,
                LockoutEnabled = true,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedByUserId = createdByUserId
            };

            // Preserve the password exactly as supplied.
            var createResult = await _userManager.CreateAsync(
                user,
                password);

            if (!createResult.Succeeded)
            {
                return FromIdentityFailure(createResult);
            }

            var roleResult = await _userManager.AddToRolesAsync(
                user,
                roles);

            if (!roleResult.Succeeded)
            {
                return FromIdentityFailure(roleResult);
            }

            var assignments = branchIds.Select(branchId =>
                new ApplicationUserBranch
                {
                    UserId = user.Id,
                    BranchId = branchId
                });

            _context.UserBranchAssignments.AddRange(assignments);

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            var dto = new UserDetailsDto(
                user.Id,
                user.UserName!,
                user.FullName,
                user.Email!,
                user.IsActive,
                user.EmailConfirmed,
                user.CreatedAtUtc,
                roles.OrderBy(role => role, StringComparer.Ordinal).ToArray(),
                branchIds);

            return new UserManagementResult(
                UserManagementResultStatus.Success,
                User: dto);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: "UserNameIndex" or "EmailIndex"
            })
        {
            return new UserManagementResult(
                UserManagementResultStatus.Conflict,
                Error: "The username or email address is already in use.");
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.ForeignKeyViolation
            })
        {
            return new UserManagementResult(
                UserManagementResultStatus.Conflict,
                Error: "A related account, branch, or role changed. "
                    + "Refresh the data and try again.");
        }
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

    private static string? ValidateRequest(object request)
    {
        var validationResults = new List<ValidationResult>();

        if (Validator.TryValidateObject(
                request,
                new ValidationContext(request),
                validationResults,
                validateAllProperties: true))
        {
            return null;
        }

        return string.Join(
            " ",
            validationResults.Select(
                result => result.ErrorMessage ?? "Invalid request."));
    }

    private static UserManagementResult FromIdentityFailure(
        IdentityResult result)
    {
        var isConflict = result.Errors.Any(error =>
            error.Code is
                "DuplicateUserName" or
                "DuplicateEmail" or
                "ConcurrencyFailure");

        return new UserManagementResult(
            isConflict
                ? UserManagementResultStatus.Conflict
                : UserManagementResultStatus.InvalidRequest,
            Error: string.Join(
                " ",
                result.Errors.Select(error => error.Description)));
    }
}