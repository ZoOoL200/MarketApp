using MarketApp.Application.Common.Security;
using MarketApp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MarketApp.Infrastructure.Identity;

public class IdentityInitializer
{
    private readonly AppDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole<Guid>> _roleManager;
    private readonly IConfiguration _configuration;

    public IdentityInitializer(
        AppDbContext context,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole<Guid>> roleManager,
        IConfiguration configuration)
    {
        _context = context;
        _userManager = userManager;
        _roleManager = roleManager;
        _configuration = configuration;
    }

    public async Task<string> InitializeRolesAsync(
        CancellationToken cancellationToken = default)
    {
        await using var transaction =
            await _context.Database.BeginTransactionAsync(cancellationToken);

        await EnsureRolesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return "All six application roles are ready. "
            + "No user accounts, passwords, or role assignments were changed.";
    }

    public async Task<string> InitializeAsync(
        CancellationToken cancellationToken = default)
    {
        await using var transaction =
            await _context.Database.BeginTransactionAsync(cancellationToken);

        await EnsureRolesAsync(cancellationToken);

        var stakeholders =
            await _userManager.GetUsersInRoleAsync(AppRoles.Stakeholder);

        if (stakeholders.Count > 0)
        {
            await transaction.CommitAsync(cancellationToken);

            return "Roles are ready. A stakeholder account already exists; "
                + "no account, password, or role assignment was changed.";
        }

        var userName =
            GetRequiredSetting("BootstrapStakeholder", "UserName").Trim();

        var email =
            GetRequiredSetting("BootstrapStakeholder", "Email").Trim();

        var fullName =
            GetRequiredSetting("BootstrapStakeholder", "FullName").Trim();

        // Preserve the password exactly as configured.
        var password =
            GetRequiredSetting("BootstrapStakeholder", "Password");

        ValidateAccountLengths(userName, email, fullName);

        var existingUser = await _userManager.FindByNameAsync(userName);
        var existingEmail = await _userManager.FindByEmailAsync(email);

        if (existingUser is not null || existingEmail is not null)
        {
            throw new InvalidOperationException(
                "The configured username or email belongs to an existing "
                + "account. Setup will not promote an existing account.");
        }

        var user = new ApplicationUser
        {
            UserName = userName,
            Email = email,
            FullName = fullName,
            IsActive = true,
            EmailConfirmed = false,
            LockoutEnabled = true
        };

        EnsureSuccess(
            await _userManager.CreateAsync(user, password),
            "Creating the stakeholder account");

        EnsureSuccess(
            await _userManager.AddToRoleAsync(
                user,
                AppRoles.Stakeholder),
            "Assigning the stakeholder role");

        await transaction.CommitAsync(cancellationToken);

        return "Identity setup completed. All application roles and "
            + "the first stakeholder account are ready.";
    }

    public async Task<string> InitializeSystemAdminAsync(
        CancellationToken cancellationToken = default)
    {
        await using var transaction =
            await _context.Database.BeginTransactionAsync(cancellationToken);

        await EnsureRolesAsync(cancellationToken);

        var administrators =
            await _userManager.GetUsersInRoleAsync(AppRoles.SystemAdmin);

        if (administrators.Count > 0)
        {
            await transaction.CommitAsync(cancellationToken);

            return "Roles are ready. A SystemAdmin account already exists; "
                + "no account, password, or role assignment was changed.";
        }

        var userName =
            GetRequiredSetting("BootstrapSystemAdmin", "UserName").Trim();

        // E-mail is not used by the app any more (Ahmed 2026-12-14), so Email and FullName are optional here.
        var email =
            (_configuration["BootstrapSystemAdmin:Email"] is { Length: > 0 } configuredEmail
                && !string.IsNullOrWhiteSpace(configuredEmail)
                ? configuredEmail
                : $"{userName}@marketapp.local").Trim();

        var fullName =
            (_configuration["BootstrapSystemAdmin:FullName"] is { } configuredName
                && !string.IsNullOrWhiteSpace(configuredName)
                ? configuredName
                : "مدير النظام").Trim();

        // Preserve the password exactly as configured.
        var password =
            GetRequiredSetting("BootstrapSystemAdmin", "Password");

        ValidateAccountLengths(userName, email, fullName);

        var existingUser = await _userManager.FindByNameAsync(userName);
        var existingEmail = await _userManager.FindByEmailAsync(email);

        if (existingUser is not null || existingEmail is not null)
        {
            throw new InvalidOperationException(
                "The configured username or email already belongs to an account. "
                + "Use a unique username and email for the administrator.");
        }

        var administrator = new ApplicationUser
        {
            UserName = userName,
            FullName = fullName,
            Email = email,
            IsActive = true,
            EmailConfirmed = false,
            LockoutEnabled = true
        };

        EnsureSuccess(
            await _userManager.CreateAsync(administrator, password),
            "Creating SystemAdmin account");

        EnsureSuccess(
            await _userManager.AddToRoleAsync(
                administrator,
                AppRoles.SystemAdmin),
            "Assigning SystemAdmin role");

        await transaction.CommitAsync(cancellationToken);

        return "All application roles are ready. "
            + "The first SystemAdmin account was created successfully.";
    }

    private async Task EnsureRolesAsync(
        CancellationToken cancellationToken)
    {
        string[] requiredRoles =
        [
            AppRoles.SystemAdmin,
            AppRoles.FinanceManager,
            AppRoles.SystemAuditor,
            AppRoles.Stakeholder,
            AppRoles.PurchasingManager,
            AppRoles.WarehouseOperator,
            AppRoles.BranchManager,
            AppRoles.Seller
        ];

        foreach (var roleName in requiredRoles)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await _roleManager.RoleExistsAsync(roleName))
            {
                continue;
            }

            var role = new IdentityRole<Guid>
            {
                Id = Guid.NewGuid(),
                Name = roleName
            };

            EnsureSuccess(
                await _roleManager.CreateAsync(role),
                $"Creating role '{roleName}'");
        }
    }

    private string GetRequiredSetting(string section, string name)
    {
        var key = $"{section}:{name}";
        var value = _configuration[key];

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException(
                $"Missing configuration: {key}.");
        }

        return value;
    }

    private static void ValidateAccountLengths(
        string userName,
        string email,
        string fullName)
    {
        if (userName.Length > 256 ||
            email.Length > 256 ||
            fullName.Length > 150)
        {
            throw new InvalidOperationException(
                "Username and email must not exceed 256 characters. "
                + "Full name must not exceed 150 characters.");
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

        var errors = string.Join(
            "; ",
            result.Errors.Select(error => error.Description));

        throw new InvalidOperationException(
            $"{operation} failed: {errors}");
    }
}