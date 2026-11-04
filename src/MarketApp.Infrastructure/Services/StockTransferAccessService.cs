using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.DTOs.StockTransfers;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Domain.Entity.Inventory;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Infrastructure.Services;

public sealed class StockTransferAccessService
    : IStockTransferAccessService
{
    private readonly AppDbContext _context;

    public StockTransferAccessService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<PagedResult<StockTransferDto>> GetPageAsync(
        ClaimsPrincipal user,
        PageQuery page,
        CancellationToken cancellationToken = default)
    {
        if (page.PageNumber < 1
            || page.PageNumber > 1000000
            || page.PageSize < 1
            || page.PageSize > 100)
        {
            throw new RequestException(
                400,
                "PageNumber must be 1–1000000 and PageSize 1–100.");
        }

        var query = VisibleTransfers(user);

        var search = page.Search?.Trim();

        if (!string.IsNullOrEmpty(search))
        {
            query = query.Where(
                transfer => transfer.Number.Contains(search));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var transfers = await query
            .OrderByDescending(transfer => transfer.CreatedAtUtc)
            .ThenBy(transfer => transfer.Id)
            .Skip((page.PageNumber - 1) * page.PageSize)
            .Take(page.PageSize)
            .Include(transfer => transfer.SourceLocation).Include(transfer => transfer.DestinationLocation)
            .Include(transfer => transfer.Lines)
            .ToListAsync(cancellationToken);

        var items = transfers.Select(ToDto).ToList();

        return new PagedResult<StockTransferDto>(
            items,
            totalCount,
            page.PageNumber,
            page.PageSize);
    }

    public async Task<StockTransferDto?> GetByIdAsync(
        ClaimsPrincipal user,
        Guid transferId,
        CancellationToken cancellationToken = default)
    {
        var transfer = await VisibleTransfers(user)
            .Include(item => item.SourceLocation).Include(item => item.DestinationLocation)
            .Include(item => item.Lines)
            .SingleOrDefaultAsync(
                item => item.Id == transferId,
                cancellationToken);

        return transfer is null ? null : ToDto(transfer);
    }

    public Task<bool> CanManageDestinationAsync(
        ClaimsPrincipal user,
        Guid transferId,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetUserId(user, out var userId)
            || !user.IsInRole(AppRoles.BranchManager))
        {
            return Task.FromResult(false);
        }

        // Deliberately require a branch assignment, even when this user
        // also has Stakeholder or WarehouseOperator.
        return AssignedDestinationTransfers(userId)
            .AnyAsync(
                transfer => transfer.Id == transferId,
                cancellationToken);
    }

    private IQueryable<StockTransfer> VisibleTransfers(
        ClaimsPrincipal user)
    {
        var transfers = _context.StockTransfers.AsNoTracking();

        if (!TryGetUserId(user, out var userId))
        {
            return transfers.Where(transfer => false);
        }

        if (user.IsInRole(AppRoles.Stakeholder)
            || user.IsInRole(AppRoles.WarehouseOperator))
        {
            return transfers;
        }

        if (user.IsInRole(AppRoles.BranchManager))
        {
            return AssignedDestinationTransfers(userId);
        }

        return transfers.Where(transfer => false);
    }

    private IQueryable<StockTransfer> AssignedDestinationTransfers(
        Guid userId)
    {
        var assignedBranchIds = _context.UserBranchAssignments
            .AsNoTracking()
            .Where(assignment =>
                assignment.UserId == userId
                && assignment.User.IsActive
                && assignment.Branch.IsActive)
            .Select(assignment => assignment.BranchId);

        return _context.StockTransfers
            .AsNoTracking()
            .Where(transfer =>
                transfer.DestinationLocation.BranchId.HasValue
                && assignedBranchIds.Contains(
                    transfer.DestinationLocation.BranchId.Value));
    }

    private static bool TryGetUserId(
        ClaimsPrincipal user,
        out Guid userId)
    {
        userId = Guid.Empty;

        return user.Identity?.IsAuthenticated == true
            && Guid.TryParse(
                user.FindFirstValue(ClaimTypes.NameIdentifier),
                out userId)
            && userId != Guid.Empty;
    }

    private static StockTransferDto ToDto(StockTransfer transfer)
    {
        var lines = transfer.Lines
            .OrderBy(line => line.LineNumber)
            .Select(line => new StockTransferLineDto(
                line.Id,
                line.LineNumber,
                line.ProductId,
                line.Quantity,
                line.BaselineUnitPrice,
                line.Quantity * line.BaselineUnitPrice))
            .ToList();

        return new StockTransferDto(
            transfer.Id,
            transfer.Number,
            transfer.SourceLocationId,
            transfer.DestinationLocationId,
            transfer.Status.ToString(),
            transfer.Notes,
            transfer.CreatedAtUtc,
            transfer.ShippedAtUtc,
            transfer.ReceivedAtUtc,
            transfer.ReturnReason,
            transfer.ReturnRequestedAtUtc,
            transfer.ReturnedAtUtc,
            lines.Sum(line => line.BaselineAmount),
            lines) {SourceLocationName=transfer.SourceLocation?.Name,DestinationLocationName=transfer.DestinationLocation?.Name};
    }
}