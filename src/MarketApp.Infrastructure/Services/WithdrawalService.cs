using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Domain.Entity.Finance;
using MarketApp.Domain.Enums;
using MarketApp.Infrastructure.Persistence;
using MarketApp.Application.Services;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Infrastructure.Services;

// BR-EXP-05/06: the branch manager requests a withdrawal from his third; the owner approves
// each one. An approved withdrawal is a Withdrawal entry in the manager ledger (BR-PRF-04).
public sealed class WithdrawalService(AppDbContext db, ManagerLedgerService ledger)
{
    private static string Hash(object value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))));
    private static RequestException Invalid(string message) => new(400, message);

    public static WithdrawalDto ToDto(WithdrawalRequest w) => new(w.Id, w.Number, w.ClientRequestId, w.BranchId, w.ManagerUserId,
        w.AmountSdg, w.PaidFromDrawer, w.Note, w.RequestedAtUtc, w.Status, w.DecidedByUserId, w.DecidedAtUtc, w.DecisionNote,
        w.IsAdvance, w.LedgerEntryId, w.DailyClosingId);

    private Task<bool> IsBranchManagerAsync(Guid branchId, Guid userId, CancellationToken ct) =>
        (from a in db.UserBranchAssignments join u in db.Users on a.UserId equals u.Id
         join ur in db.UserRoles on u.Id equals ur.UserId join role in db.Roles on ur.RoleId equals role.Id
         where a.BranchId == branchId && a.UserId == userId && u.IsActive && role.Name == AppRoles.BranchManager
         select a).AnyAsync(ct);

    public async Task<(bool Replayed, WithdrawalDto Withdrawal)> RequestAsync(Guid branchId, Guid managerId, CreateWithdrawalDto r, CancellationToken ct)
    {
        if (r.ClientRequestId == Guid.Empty) throw Invalid("ClientRequestId is required.");
        if (decimal.Round(r.Amount, 2) != r.Amount) throw Invalid("Use at most 2 decimal places.");
        var note = r.Note.Trim();
        if (note.Length < 3) throw Invalid("اكتب سبب السحب.");
        var hash = Hash(new { branchId, managerId, r.ClientRequestId, r.Amount, r.PaidFromDrawer, note });
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var previous = await db.WithdrawalRequests.AsNoTracking().SingleOrDefaultAsync(w => w.BranchId == branchId && w.ClientRequestId == r.ClientRequestId, ct);
        if (previous is not null)
        {
            if (previous.RequestHash != hash) throw new ConflictException("This client identifier was already used with different data or a different user.");
            return (true, ToDto(previous));
        }
        var branch = await db.Branches.SingleOrDefaultAsync(b => b.Id == branchId && b.IsActive, ct) ?? throw new ConflictException("Branch is missing or inactive.");
        if (!await IsBranchManagerAsync(branchId, managerId, ct)) throw new RequestException(403, "Only the branch manager can request a withdrawal.");
        var now = DateTime.UtcNow;
        var value = new WithdrawalRequest { ClientRequestId = r.ClientRequestId, RequestHash = hash, BranchId = branchId,
            ManagerUserId = managerId, AmountSdg = r.Amount, PaidFromDrawer = r.PaidFromDrawer, Note = note,
            RequestedAtUtc = now, Number = await DocumentSequences.NextAsync(db, DocumentNumber.Withdrawal, branch.Code, now, ct) };
        db.WithdrawalRequests.Add(value);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return (false, ToDto(value));
    }

    public async Task<WithdrawalDto> ApproveAsync(Guid id, Guid actor, DecideWithdrawalDto r, CancellationToken ct)
    {
        var note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var w = await db.WithdrawalRequests.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new RequestException(404, "Withdrawal not found.");
        if (w.Status == WithdrawalStatus.Approved && w.DecidedByUserId == actor) return ToDto(w);
        if (w.Status != WithdrawalStatus.Pending) throw new ConflictException("تم البت في هذا الطلب من قبل.");
        var available = await ledger.AvailableAsync(w.BranchId, ct);
        var advance = w.AmountSdg > available;
        // BR-EXP-06: an advance is allowed, but only when the owner explicitly accepts it.
        if (advance && !r.AllowAdvance)
            throw new ConflictException($"المبلغ أكبر من رصيد المدير المتاح ({available:0.##}). وافق على السحب فوق الرصيد صراحة (AllowAdvance) أو ارفض الطلب.");
        if (!await IsBranchManagerAsync(w.BranchId, w.ManagerUserId, ct))
            throw new ConflictException("صاحب الطلب لم يعد مديراً نشطاً لهذا الفرع.");
        w.LedgerEntryId = await ledger.DeductAsync(w.BranchId, w.ManagerUserId, ManagerLedgerService.WithdrawalKind, w.AmountSdg,
            w.Id, actor, $"سحب {w.Number}: {w.Note}", w.Number, ct);
        w.Status = WithdrawalStatus.Approved; w.IsAdvance = advance;
        w.DecidedByUserId = actor; w.DecidedAtUtc = DateTime.UtcNow; w.DecisionNote = note;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return ToDto(w) with { AvailableBeforeSdg = available };
    }

    public async Task<WithdrawalDto> RejectAsync(Guid id, Guid actor, DecideWithdrawalDto r, CancellationToken ct)
    {
        var note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim();
        if (note is null || note.Length < 3) throw Invalid("اكتب سبب الرفض.");
        return await CloseAsync(id, actor, WithdrawalStatus.Rejected, note, w => true, ct);
    }

    public Task<WithdrawalDto> CancelAsync(Guid branchId, Guid id, Guid manager, CancellationToken ct)
        => CloseAsync(id, manager, WithdrawalStatus.Cancelled, null, w => w.BranchId == branchId && w.ManagerUserId == manager, ct);

    private async Task<WithdrawalDto> CloseAsync(Guid id, Guid actor, WithdrawalStatus status, string? note, Func<WithdrawalRequest, bool> allowed, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var w = await db.WithdrawalRequests.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new RequestException(404, "Withdrawal not found.");
        if (!allowed(w)) throw new RequestException(404, "Withdrawal not found.");
        if (w.Status == status && w.DecidedByUserId == actor) return ToDto(w);
        if (w.Status != WithdrawalStatus.Pending) throw new ConflictException("تم البت في هذا الطلب من قبل.");
        w.Status = status; w.DecidedByUserId = actor; w.DecidedAtUtc = DateTime.UtcNow; w.DecisionNote = note;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return ToDto(w);
    }

    public async Task<WithdrawalDto?> GetAsync(Guid id, CancellationToken ct)
    {
        var w = await db.WithdrawalRequests.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return w is null ? null : ToDto(w) with { AvailableBeforeSdg = await ledger.AvailableAsync(w.BranchId, ct) };
    }

    public async Task<PagedResult<WithdrawalDto>> ListAsync(Guid? branchId, WithdrawalQuery q, CancellationToken ct)
    {
        if (q.PageNumber < 1 || q.PageSize is < 1 or > 100) throw Invalid("ترقيم الصفحة غير صحيح.");
        var search = string.IsNullOrWhiteSpace(q.Search) ? null : q.Search.Trim().ToUpperInvariant();
        var rows = db.WithdrawalRequests.AsNoTracking().Where(w => (branchId == null || w.BranchId == branchId) && (q.Status == null || w.Status == q.Status)
            && (search == null || w.Number.Contains(search)));
        var count = await rows.CountAsync(ct);
        var items = await rows.OrderByDescending(w => w.RequestedAtUtc).ThenByDescending(w => w.Id)
            .Skip((q.PageNumber - 1) * q.PageSize).Take(q.PageSize).ToListAsync(ct);
        // Pending requests carry the manager's balance so the approver sees an advance before deciding.
        var available = new Dictionary<Guid, decimal>();
        foreach (var branch in items.Where(w => w.Status == WithdrawalStatus.Pending).Select(w => w.BranchId).Distinct())
            available[branch] = await ledger.AvailableAsync(branch, ct);
        return new(items.Select(w => available.TryGetValue(w.BranchId, out var a) ? ToDto(w) with { AvailableBeforeSdg = a } : ToDto(w)).ToList(),
            count, q.PageNumber, q.PageSize);
    }
}
