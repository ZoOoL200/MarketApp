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
}