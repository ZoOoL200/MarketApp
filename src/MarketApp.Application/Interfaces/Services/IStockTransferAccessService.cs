using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.DTOs.StockTransfers;

namespace MarketApp.Application.Interfaces.Services;

public interface IStockTransferAccessService
{
    Task<PagedResult<StockTransferDto>> GetPageAsync(
        ClaimsPrincipal user,
        PageQuery page,
        CancellationToken cancellationToken = default);

    Task<StockTransferDto?> GetByIdAsync(
        ClaimsPrincipal user,
        Guid transferId,
        CancellationToken cancellationToken = default);

    Task<bool> CanOperateLocationAsync(ClaimsPrincipal user, Guid locationId, CancellationToken cancellationToken = default);
    Task<bool> CanManageSourceAsync(ClaimsPrincipal user, Guid transferId, CancellationToken cancellationToken = default);
    Task<bool> CanCreateAsync(ClaimsPrincipal user, Guid sourceId, Guid destinationId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TransferLocationDto>> LocationsAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);
    Task<bool> CanManageDestinationAsync(
        ClaimsPrincipal user,
        Guid transferId,
        CancellationToken cancellationToken = default);
}