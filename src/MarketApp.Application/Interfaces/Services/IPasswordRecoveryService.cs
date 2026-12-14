using MarketApp.Application.DTOs.Authentication;

namespace MarketApp.Application.Interfaces.Services;

public interface IPasswordRecoveryService
{
    // The system admin issues a one-time code (valid one hour). It is returned once and stored only as a hash.
    Task<ResetCodeDto> IssueCodeAsync(Guid userId, Guid actorId, CancellationToken cancellationToken = default);

    // Accounts the caller may issue a code for. Search matches name or user name.
    Task<MarketApp.Application.Common.PagedResult<ResetTargetDto>> TargetsAsync(Guid actorId, MarketApp.Application.DTOs.Sales.PageQuery page, CancellationToken cancellationToken = default);

    // The user sets a new password with the code. False for any invalid, used or expired code.
    Task<bool> ResetWithCodeAsync(ResetWithCodeRequestDto request, CancellationToken cancellationToken = default);
}
