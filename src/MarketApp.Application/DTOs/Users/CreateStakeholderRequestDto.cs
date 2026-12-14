using System.ComponentModel.DataAnnotations;

namespace MarketApp.Application.DTOs.Users;

public sealed class CreateStakeholderRequestDto : IValidatableObject
{
    [Required, MaxLength(4)]
    public List<string> OperationalRoles { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (OperationalRoles is not null && (OperationalRoles.Distinct().Count() != OperationalRoles.Count ||
            OperationalRoles.Any(r => !MarketApp.Application.Common.Security.OwnerAccess.OperationalRoles.Contains(r))))
            yield return new ValidationResult("اختر أدواراً تشغيلية مسموحة دون تكرار.", [nameof(OperationalRoles)]);
    }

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
}