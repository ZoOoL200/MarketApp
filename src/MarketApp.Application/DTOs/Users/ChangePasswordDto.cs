using System.ComponentModel.DataAnnotations;

namespace MarketApp.Application.DTOs.Users;

public sealed class ChangePasswordDto
{
    [Required, StringLength(100)]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 6)]
    public string NewPassword { get; set; } = string.Empty;
}

public sealed record TemporaryPasswordDto(string TemporaryPassword);
