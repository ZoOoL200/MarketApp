using System.ComponentModel.DataAnnotations;
using MarketApp.Application.Common.Security;

namespace MarketApp.Application.DTOs.Users;

public sealed class UpdateOperationalRolesDto : IValidatableObject
{
    // Empty removes both operational roles.
    // Other existing roles remain unchanged.
    [Required]
    [MaxLength(4)]
    public List<string> Roles { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(
        ValidationContext validationContext)
    {
        if (Roles is null)
        {
            yield break;
        }

        if (Roles.Any(role =>
                role != AppRoles.FinanceManager &&
                role != AppRoles.SystemAuditor &&
                role != AppRoles.PurchasingManager &&
                role != AppRoles.WarehouseOperator))
        {
            yield return new ValidationResult(
                "Only FinanceManager, SystemAuditor, PurchasingManager and WarehouseOperator "
                + "can be assigned through this endpoint.",
                [nameof(Roles)]);
        }

        if (Roles.Distinct(StringComparer.Ordinal).Count()
            != Roles.Count)
        {
            yield return new ValidationResult(
                "Roles cannot contain duplicates.",
                [nameof(Roles)]);
        }
    }
}