using System.ComponentModel.DataAnnotations;

namespace MarketApp.Application.DTOs.Authentication;

// Ahmed 2026-12-14: no e-mail. The system admin issues a one-time code, the user sets a new password with it.
public class ResetWithCodeRequestDto
{
    [Required, StringLength(256)]
    public string UserName { get; set; } = string.Empty;

    [Required, StringLength(32)]
    public string Code { get; set; } = string.Empty;

    [Required]
    [StringLength(1024, MinimumLength = 4, ErrorMessage = "Use a password between 4 and 1024 characters.")]
    public string NewPassword { get; set; } = string.Empty;

    [Required, StringLength(1024)]
    [Compare(nameof(NewPassword), ErrorMessage = "The passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed record ResetCodeDto(string Code, DateTime ExpiresAtUtc, string UserName, string FullName);

// One account the caller may issue a reset code for (owner: staff only; system admin: everyone but self).
public sealed record ResetTargetDto(Guid Id, string FullName, string UserName, string[] Roles, bool IsActive);
