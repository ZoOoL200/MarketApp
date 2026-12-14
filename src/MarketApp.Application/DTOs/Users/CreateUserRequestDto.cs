using System.ComponentModel.DataAnnotations;
using MarketApp.Application.Common.Security;

namespace MarketApp.Application.DTOs.Users;

public class CreateUserRequestDto : IValidatableObject
{
    [Required]
    [StringLength(256)]
    public string UserName { get; set; } = string.Empty;

    [Required]
    [StringLength(150)]
    public string FullName { get; set; } = string.Empty;

    // Optional: there is no e-mail recovery, so staff need no e-mail address.
    [EmailAddress]
    [StringLength(256)]
    public string? Email { get; set; }

    [Required]
    [StringLength(1024, MinimumLength = 4)]
    public string Password { get; set; } = string.Empty;

    // Preferred format for new clients.
    [MaxLength(6)]
    public List<string>? Roles { get; set; }

    // Compatibility with existing clients and HTTP tests.
    // Supply either Role or Roles, never both.
    [StringLength(64)]
    public string? Role { get; set; }

    [Required]
    [MaxLength(50)]
    public List<Guid> BranchIds { get; set; } = [];

    public string[] GetRequestedRoles()
    {
        if (Roles is not null)
        {
            return Roles.ToArray();
        }

        return Role is null
            ? Array.Empty<string>()
            : new[] { Role };
    }

    public IEnumerable<ValidationResult> Validate(
        ValidationContext validationContext)
    {
        if (Roles is not null && Role is not null)
        {
            yield return new ValidationResult(
                "Supply either Roles or Role, not both.",
                [nameof(Roles), nameof(Role)]);

            yield break;
        }

        var requestedRoles = GetRequestedRoles();

        if (requestedRoles.Length is < 1 or > 6)
        {
            yield return new ValidationResult(
                "Choose between one and six staff roles.",
                [nameof(Roles), nameof(Role)]);
        }

        if (requestedRoles.Any(role =>
                role != AppRoles.FinanceManager &&
                role != AppRoles.SystemAuditor &&
                role != AppRoles.PurchasingManager &&
                role != AppRoles.WarehouseOperator &&
                role != AppRoles.BranchManager &&
                role != AppRoles.Seller))
        {
            yield return new ValidationResult(
                "Allowed staff roles are FinanceManager, SystemAuditor, PurchasingManager, "
                + "WarehouseOperator, BranchManager, and Seller.",
                [nameof(Roles), nameof(Role)]);
        }

        if (requestedRoles.Distinct(StringComparer.Ordinal).Count()
            != requestedRoles.Length)
        {
            yield return new ValidationResult(
                "Roles cannot contain duplicates.",
                [nameof(Roles)]);
        }

        if (BranchIds is null)
        {
            yield break;
        }

        if (BranchIds.Any(id => id == Guid.Empty))
        {
            yield return new ValidationResult(
                "Branch IDs cannot be empty.",
                [nameof(BranchIds)]);
        }

        if (BranchIds.Distinct().Count() != BranchIds.Count)
        {
            yield return new ValidationResult(
                "Branch IDs cannot contain duplicates.",
                [nameof(BranchIds)]);
        }

        var needsBranches =
            requestedRoles.Contains(AppRoles.BranchManager) ||
            requestedRoles.Contains(AppRoles.Seller);

        if (needsBranches && BranchIds.Count == 0)
        {
            yield return new ValidationResult(
                "BranchManager and Seller accounts need "
                + "at least one assigned branch.",
                [nameof(BranchIds)]);
        }

        if (!needsBranches && BranchIds.Count > 0)
        {
            yield return new ValidationResult(
                "Branch assignments require the BranchManager "
                + "or Seller role.",
                [nameof(BranchIds)]);
        }
    }
}