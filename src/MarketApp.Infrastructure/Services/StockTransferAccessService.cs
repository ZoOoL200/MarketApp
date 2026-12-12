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
            var number = search.ToUpperInvariant();
            query = query.Where(
                transfer => transfer.Number.Contains(number));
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

    private IQueryable<Guid> Assigned(ClaimsPrincipal user)
    {
        var valid = TryGetUserId(user, out var userId) && user.IsInRole(AppRoles.BranchManager);
        return _context.UserBranchAssignments.Where(a => valid && a.UserId == userId && a.User.IsActive && a.Branch.IsActive).Select(a => a.BranchId);
    }
    private IQueryable<MarketApp.Domain.Entity.Main.InventoryLocation> OperableLocations(ClaimsPrincipal user)
    {
        var assigned = Assigned(user);
        var warehouse = TryGetUserId(user, out _) && user.IsInRole(AppRoles.WarehouseOperator);
        return _context.InventoryLocations.Where(l => (!l.BranchId.HasValue && warehouse) || (l.BranchId.HasValue && assigned.Contains(l.BranchId.Value)));
    }
    public Task<bool> CanOperateLocationAsync(ClaimsPrincipal user, Guid locationId, CancellationToken cancellationToken = default)
        => OperableLocations(user).AnyAsync(l => l.Id == locationId, cancellationToken);
    public Task<bool> CanManageSourceAsync(ClaimsPrincipal user, Guid transferId, CancellationToken cancellationToken = default)
    {
        var ids = OperableLocations(user).Select(l => l.Id);
        return _context.StockTransfers.AnyAsync(t => t.Id == transferId && ids.Contains(t.SourceLocationId), cancellationToken);
    }
    public Task<bool> CanManageDestinationAsync(ClaimsPrincipal user, Guid transferId, CancellationToken cancellationToken = default)
    {
        var ids = OperableLocations(user).Select(l => l.Id);
        return _context.StockTransfers.AnyAsync(t => t.Id == transferId && ids.Contains(t.DestinationLocationId), cancellationToken);
    }
    public async Task<bool> CanCreateAsync(ClaimsPrincipal user, Guid sourceId, Guid destinationId, CancellationToken cancellationToken = default)
    {
        if (sourceId == destinationId || !await CanOperateLocationAsync(user, sourceId, cancellationToken)) return false;
        // BR-TRF: any active location may receive, including another branch (direct transfer, finance approves once).
        return await _context.InventoryLocations.AnyAsync(l => l.Id == destinationId && l.IsActive, cancellationToken);
    }
    public async Task<IReadOnlyList<TransferLocationDto>> LocationsAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var assigned = Assigned(user);
        var warehouse = TryGetUserId(user, out _) && user.IsInRole(AppRoles.WarehouseOperator);
        var sources = OperableLocations(user).Select(l => l.Id);
        return await _context.InventoryLocations.AsNoTracking().Where(l => l.IsActive && (l.BranchId == null || l.Branch!.IsActive) && (warehouse || l.BranchId == null || assigned.Contains(l.BranchId.Value)))
            .OrderBy(l => l.Name).Select(l => new TransferLocationDto(l.Id, l.Name, l.BranchId, l.Branch == null ? null : l.Branch.Name, sources.Contains(l.Id))).ToListAsync(cancellationToken);
    }
    private IQueryable<StockTransfer> VisibleTransfers(ClaimsPrincipal user)
    {
        var q = _context.StockTransfers.AsNoTracking();
        if (!TryGetUserId(user, out _)) return q.Where(t => false);
        if (user.IsInRole(AppRoles.Stakeholder)) return q;
        var ids = OperableLocations(user).Select(l => l.Id);
        return q.Where(t => ids.Contains(t.SourceLocationId) || ids.Contains(t.DestinationLocationId));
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
                line.Quantity * line.BaselineUnitPrice) { ShortQuantity = line.ShortQuantity, DamagedQuantity = line.DamagedQuantity, SurplusQuantity = line.SurplusQuantity })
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
            lines) {NoLocalValuation=transfer.Lines.Any(l=>l.MinimumUsd.HasValue && !l.ExchangeRateId.HasValue), WaitingFor=transfer.Status!=MarketApp.Domain.Enums.StockTransferStatus.Draft || transfer.SourceLocation?.BranchId==transfer.DestinationLocation?.BranchId || (transfer.DestinationLocation?.BranchId == null && transfer.FinalLocationId == null)
                ? null : transfer.FinanceReviewerId is null ? "بانتظار اعتماد المالية" : transfer.DestinationLocation?.BranchId is null && transfer.CentralReviewerId is null ? "بانتظار قبول المخزن المركزي" : null,
                SourceLocationName=transfer.SourceLocation?.Name,DestinationLocationName=transfer.DestinationLocation?.Name,ReceiptNote=transfer.ReceiptNote};
    }
}