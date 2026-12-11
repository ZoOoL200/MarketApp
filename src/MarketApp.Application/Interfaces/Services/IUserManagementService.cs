using MarketApp.Application.Common.Results;
using MarketApp.Application.DTOs.Users;

namespace MarketApp.Application.Interfaces.Services;

public interface IUserManagementService
{
    Task<MarketApp.Application.Common.PagedResult<UserDetailsDto>> GetPageAsync(int pageNumber, int pageSize, CancellationToken ct = default);
    Task<UserDetailsDto> UpdateAccessAsync(Guid userId, Guid actorId, UpdateUserAccessDto request, CancellationToken ct = default);

    // Ahmed 2026-12-08: the system admin gives a staff member a temporary password by hand. Returns it once; it is never stored in clear.
    Task<string> SetTemporaryPasswordAsync(Guid userId, Guid actorId, CancellationToken ct = default);

    // Any user replaces their own password (for example the temporary one). Ends all of the user's sessions.
    Task ChangeOwnPasswordAsync(Guid userId, ChangePasswordDto request, CancellationToken ct = default);

    Task<UserManagementResult> CreateAsync(
        CreateUserRequestDto request,
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<UserDetailsDto?> GetByIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
    Task<UserManagementResult> CreateStakeholderAsync(
    CreateStakeholderRequestDto request,
    Guid actorId,
    CancellationToken cancellationToken = default);
}