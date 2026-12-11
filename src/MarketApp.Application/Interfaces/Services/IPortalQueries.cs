using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Branches;
using MarketApp.Application.DTOs.InventoryLocations;
using MarketApp.Application.DTOs.Stock;
using MarketApp.Application.DTOs.Users;
using MarketApp.Application.DTOs.Sales;
namespace MarketApp.Application.Interfaces.Services;
public record StaffLookupDto(Guid Id,string FullName,string UserName);
// Who runs each active branch: names only, for finance screens that show who asked or who sold.
public record BranchManagerDto(Guid BranchId,Guid UserId,string FullName);
public interface IPortalQueries
{
    Task<PagedResult<BranchDto>> BranchesAsync(ClaimsPrincipal user,BranchQueryDto page,CancellationToken ct);
    Task<BranchDto?> BranchAsync(ClaimsPrincipal user,Guid id,CancellationToken ct);
    Task<PagedResult<InventoryLocationDto>> LocationsAsync(ClaimsPrincipal user,InventoryLocationQueryDto page,CancellationToken ct);
    Task<InventoryLocationDto?> LocationAsync(ClaimsPrincipal user,Guid id,CancellationToken ct);
    Task<IReadOnlyList<PurchaseStockRow>?> PurchaseStockAsync(ClaimsPrincipal user, Guid invoiceId, CancellationToken ct);
    Task<PagedResult<StockBalanceDto>> StockAsync(ClaimsPrincipal user,StockQueryDto page,CancellationToken ct);
    Task<StockMatrixDto> StockMatrixAsync(ClaimsPrincipal user,StockMatrixQuery query,CancellationToken ct);
    Task<PagedResult<StockMovementDto>> MovementsAsync(ClaimsPrincipal user,StockQueryDto page,CancellationToken ct);
    Task<IReadOnlyList<StaffLookupDto>> StaffAsync(Guid branchId,CancellationToken ct);
    Task<IReadOnlyList<BranchManagerDto>> BranchManagersAsync(CancellationToken ct);
    Task<PagedResult<UserDetailsDto>> UsersAsync(PageQuery page,bool stakeholdersOnly,CancellationToken ct);
}
