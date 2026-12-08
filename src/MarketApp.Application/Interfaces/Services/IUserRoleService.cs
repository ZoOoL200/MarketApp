using MarketApp.Application.DTOs.Users;

namespace MarketApp.Application.Interfaces.Services;

public interface IUserRoleService
{
    Task<UserDetailsDto> SetStaffOperationalRolesAsync(
        Guid userId,
        Guid actorId,
        UpdateOperationalRolesDto request,
        CancellationToken cancellationToken = default);

    Task<UserDetailsDto> SetStakeholderOperationalRolesAsync(
        Guid userId,
        Guid actorId,
        UpdateOperationalRolesDto request,
        CancellationToken cancellationToken = default);

    // Grants or removes SystemAdmin on an owner (Stakeholder) account. Another active SystemAdmin acts.
    Task<UserDetailsDto> SetStakeholderSystemAdminAsync(
        Guid userId,
        Guid actorId,
        bool enabled,
        CancellationToken cancellationToken = default);
}
