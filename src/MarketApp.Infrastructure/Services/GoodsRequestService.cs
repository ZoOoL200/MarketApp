using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.DTOs.StockTransfers;
using MarketApp.Domain.Entity.Inventory;
using MarketApp.Domain.Enums;
using MarketApp.Infrastructure.Persistence;
using MarketApp.Application.Services;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Infrastructure.Services;

// BR-TRF: branch goods requests. The manager asks; finance or the warehouse answers with a transfer or a reason.
public sealed class GoodsRequestService(AppDbContext db)
{
    private static string Hash(object value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))));

    private IQueryable<GoodsRequestDto> Rows(IQueryable<GoodsRequest> q) => q.OrderByDescending(r => r.CreatedAtUtc).ThenBy(r => r.Id)
        .Select(r => new GoodsRequestDto(r.Id, r.Number, r.BranchId, db.Branches.Where(b => b.Id == r.BranchId).Select(b => b.Name).Single(),
            r.Status, r.Note, r.CreatedByUserId, r.CreatedAtUtc, r.ClosedByUserId, r.ClosedAtUtc, r.CloseReason, r.StockTransferId,
            r.Lines.OrderBy(l => l.LineNumber).Select(l => new GoodsRequestLineDto(l.ProductId,
                db.Products.Where(p => p.Id == l.ProductId).Select(p => p.Name).Single(), l.Quantity)).ToList()));

    private async Task<GoodsRequestDto> GetAsync(Guid id, CancellationToken ct)
        => await Rows(db.GoodsRequests.AsNoTracking().Where(r => r.Id == id)).SingleAsync(ct);

    public async Task<Guid?> BranchOfAsync(Guid id, CancellationToken ct)
        => await db.GoodsRequests.Where(r => r.Id == id).Select(r => (Guid?)r.BranchId).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<GoodsRequestDto>> ListAsync(Guid? branchId, string? status, CancellationToken ct)
    {
        if (status is not (null or GoodsRequest.Open or GoodsRequest.Fulfilled or GoodsRequest.Rejected or GoodsRequest.Cancelled))
            throw new RequestException(400, "حالة غير معروفة.");
        var q = db.GoodsRequests.AsNoTracking().Where(r => (branchId == null || r.BranchId == branchId) && (status == null || r.Status == status));
        return await Rows(q).Take(200).ToListAsync(ct);
    }

    public async Task<(bool Replayed, GoodsRequestDto Request)> CreateAsync(Guid branchId, Guid actor, CreateGoodsRequestDto r, CancellationToken ct)
    {
        if (r.ClientRequestId == Guid.Empty) throw new RequestException(400, "ClientRequestId is required.");
        if (r.Lines.Any(l => l is null) || r.Lines.Select(l => l.ProductId).Distinct().Count() != r.Lines.Count ||
            r.Lines.Any(l => l.Quantity <= 0 || decimal.Round(l.Quantity, 3) != l.Quantity))
            throw new RequestException(400, "اذكر كل صنف مرة واحدة بكمية موجبة.");
        var note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim();
        var hash = Hash(new { branchId, actor, r.ClientRequestId, note, lines = r.Lines.Select(l => new { l.ProductId, l.Quantity }) });
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var previous = await db.GoodsRequests.AsNoTracking().SingleOrDefaultAsync(x => x.ClientRequestId == r.ClientRequestId, ct);
        if (previous is not null)
        {
            if (previous.RequestHash != hash) throw new ConflictException("This client identifier was already used with different data or a different user.");
            return (true, await GetAsync(previous.Id, ct));
        }
        var branchCode = await db.Branches.Where(b => b.Id == branchId && b.IsActive).Select(b => b.Code).SingleOrDefaultAsync(ct)
            ?? throw new RequestException(404, "الفرع غير موجود.");
        var ids = r.Lines.Select(l => l.ProductId).ToList();
        if (await db.Products.CountAsync(p => ids.Contains(p.Id) && p.IsActive, ct) != ids.Count) throw new RequestException(400, "صنف غير موجود أو موقوف.");
        var request = new GoodsRequest { ClientRequestId = r.ClientRequestId, RequestHash = hash, BranchId = branchId, Note = note, CreatedByUserId = actor };
        request.Number = await DocumentSequences.NextAsync(db, DocumentNumber.GoodsRequest, branchCode, request.CreatedAtUtc, ct);
        for (var i = 0; i < r.Lines.Count; i++)
            request.Lines.Add(new GoodsRequestLine { GoodsRequestId = request.Id, LineNumber = i + 1, ProductId = r.Lines[i].ProductId, Quantity = r.Lines[i].Quantity });
        db.GoodsRequests.Add(request);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return (false, await GetAsync(request.Id, ct));
    }

    // Cancel (by the branch) or reject (by the owner side); both keep the request with the reason.
    public async Task<GoodsRequestDto> CloseAsync(Guid id, Guid actor, string status, string reason, CancellationToken ct)
    {
        reason = reason.Trim();
        if (reason.Length < 3) throw new RequestException(400, "اكتب السبب.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var request = await db.GoodsRequests.SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw new RequestException(404, "الطلب غير موجود.");
        if (request.Status == status && request.ClosedByUserId == actor && request.CloseReason == reason) return await GetAsync(id, ct);
        if (request.Status != GoodsRequest.Open) throw new ConflictException("الطلب لم يعد مفتوحًا.");
        request.Status = status; request.ClosedByUserId = actor; request.ClosedAtUtc = DateTime.UtcNow; request.CloseReason = reason;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<GoodsRequestDto> FulfilAsync(Guid id, Guid actor, Guid transferId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var request = await db.GoodsRequests.SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw new RequestException(404, "الطلب غير موجود.");
        if (request.Status == GoodsRequest.Fulfilled && request.StockTransferId == transferId) return await GetAsync(id, ct);
        if (request.Status != GoodsRequest.Open) throw new ConflictException("الطلب لم يعد مفتوحًا.");
        var transfer = await db.StockTransfers.AsNoTracking().Where(t => t.Id == transferId)
            .Select(t => new { t.Status, Branch = t.FinalLocationId != null
                ? db.InventoryLocations.Where(l => l.Id == t.FinalLocationId).Select(l => l.BranchId).Single() : t.DestinationLocation.BranchId })
            .SingleOrDefaultAsync(ct) ?? throw new RequestException(404, "التحويل غير موجود.");
        if (transfer.Branch != request.BranchId) throw new RequestException(400, "التحويل لا يذهب إلى فرع الطلب.");
        if (transfer.Status is StockTransferStatus.Cancelled or StockTransferStatus.Returned) throw new ConflictException("التحويل ملغى أو مرتجع.");
        if (await db.GoodsRequests.AnyAsync(r => r.StockTransferId == transferId, ct)) throw new ConflictException("هذا التحويل مربوط بطلب آخر.");
        request.Status = GoodsRequest.Fulfilled; request.StockTransferId = transferId; request.ClosedByUserId = actor; request.ClosedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return await GetAsync(id, ct);
    }
}
