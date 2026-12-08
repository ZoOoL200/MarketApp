namespace MarketApp.Application.DTOs.Users;

public record UserDetailsDto(
    Guid Id,
    string UserName,
    string FullName,
    string Email,
    bool IsActive,
    bool EmailConfirmed,
    DateTime CreatedAtUtc,
    IReadOnlyList<string> Roles,
    IReadOnlyList<Guid> BranchIds)
{
    // Latest successful sign-in from the security audit log; only the users list fills it.
    public DateTime? LastLoginAtUtc { get; init; }
}
