using System.ComponentModel.DataAnnotations;
namespace MarketApp.Application.DTOs.Users;
public sealed class UpdateUserAccessDto
{
    // Null preserves the current roles for existing clients.
    [MaxLength(6)] public List<string>? Roles { get; set; }
    public bool IsActive { get; set; } = true;
    [Required, MaxLength(100)] public List<Guid> BranchIds { get; set; } = [];
}
