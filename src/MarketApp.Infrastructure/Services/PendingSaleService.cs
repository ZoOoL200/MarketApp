using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Domain.Entity.Sales;
using MarketApp.Domain.Enums;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Infrastructure.Services;

// BR-SAL-13: offline sales the server could not post are held, then posted or voided with a reason.
public sealed class PendingSaleService(AppDbContext db, ISalesService sales)
{
    private static string Hash(object value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    public static PendingOfflineSaleDto ToDto(PendingOfflineSale p) => new(p.Id, p.BranchId, p.ClientSaleId, p.SoldByUserId, p.SoldAtUtc,
        p.TotalSdg, p.CashSdg, p.BankakSdg, p.Reason, p.Status, p.CreatedAtUtc, p.ResolvedByUserId, p.ResolvedAtUtc, p.ResolutionNote, p.SalesInvoiceId);

    public async Task<PendingOfflineSaleDto?> FindAsync(Guid branchId, Guid clientSaleId, CancellationToken ct)
        => await db.PendingOfflineSales.AsNoTracking().Where(p => p.BranchId == branchId && p.ClientSaleId == clientSaleId)
            .Select(p => ToDto(p)).SingleOrDefaultAsync(ct);

    public async Task<(bool Replayed, PendingOfflineSaleDto Sale)> HoldAsync(Guid branchId, Guid sellerId, SyncSaleDto submission, string reason, CancellationToken ct)
    {
        db.ChangeTracker.Clear(); // Drop whatever the failed posting attempt had tracked.
        var hash = Hash(new { branchId, sellerId, submission });
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var previous = await db.PendingOfflineSales.AsNoTracking().SingleOrDefaultAsync(p => p.BranchId == branchId && p.ClientSaleId == submission.Sale.ClientSaleId, ct);
        if (previous is not null)
        {
            if (previous.RequestHash != hash) throw new ConflictException("This client identifier was already used with different data or a different user.");
            return (true, ToDto(previous));
        }
        var sale = submission.Sale; var payment = sale.Payment!;
        var total = sale.Lines.Sum(l => l.Quantity * l.SellingUnitPrice);
        var cash = payment.Method switch { PaymentMethod.Cash => total, PaymentMethod.Mixed => payment.CashAmount ?? 0m, _ => 0m };
        var pending = new PendingOfflineSale { BranchId = branchId, ClientSaleId = sale.ClientSaleId, RequestHash = hash, SoldByUserId = sellerId,
            SoldAtUtc = submission.SoldAtUtc, SubmissionJson = JsonSerializer.Serialize(submission), TotalSdg = total, CashSdg = cash,
            BankakSdg = total - cash, Reason = reason.Length <= 500 ? reason : reason[..500] };
        db.PendingOfflineSales.Add(pending);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return (false, ToDto(pending));
    }

    // A held sale that finance posted through the reconcile endpoint is resolved too, so it is never counted twice.
    public async Task MarkPostedAsync(Guid branchId, Guid clientSaleId, Guid invoiceId, Guid actor, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var row = await db.PendingOfflineSales.SingleOrDefaultAsync(p => p.BranchId == branchId && p.ClientSaleId == clientSaleId && p.Status == PendingOfflineSale.Pending, ct);
        if (row is null) return;
        row.Status = PendingOfflineSale.Posted; row.SalesInvoiceId = invoiceId; row.ResolvedByUserId = actor; row.ResolvedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<PendingOfflineSaleDto>> ListAsync(Guid? branchId, string? status, CancellationToken ct)
    {
        if (status is not (null or PendingOfflineSale.Pending or PendingOfflineSale.Posted or PendingOfflineSale.Voided))
            throw new RequestException(400, "حالة غير معروفة.");
        return await db.PendingOfflineSales.AsNoTracking().Where(p => (branchId == null || p.BranchId == branchId) && (status == null || p.Status == status))
            .OrderByDescending(p => p.CreatedAtUtc).ThenBy(p => p.Id).Take(200).Select(p => ToDto(p)).ToListAsync(ct);
    }

    public async Task<Guid?> BranchOfAsync(Guid id, CancellationToken ct)
        => await db.PendingOfflineSales.Where(p => p.Id == id).Select(p => (Guid?)p.BranchId).SingleOrDefaultAsync(ct);

    // Finance may post at the recorded prices even if they changed since (reconciliation); the manager only retries as is.
    public async Task<PendingOfflineSaleDto> PostAsync(Guid id, Guid actor, bool reconcile, CancellationToken ct)
    {
        var pending = await db.PendingOfflineSales.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw new RequestException(404, "البيع المعلّق غير موجود.");
        if (pending.Status == PendingOfflineSale.Posted) return ToDto(pending);
        if (pending.Status != PendingOfflineSale.Pending) throw new ConflictException("أُلغي هذا البيع.");
        var submission = JsonSerializer.Deserialize<SyncSaleDto>(pending.SubmissionJson)!;
        // The sale posts under its original seller; a retry after a crash replays the same invoice.
        var posted = await sales.SyncAsync(pending.BranchId, pending.SoldByUserId, submission, ct, reconcile ? actor : null);
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var row = await db.PendingOfflineSales.SingleAsync(p => p.Id == id, ct);
        if (row.Status == PendingOfflineSale.Pending)
        {
            row.Status = PendingOfflineSale.Posted; row.SalesInvoiceId = posted.Sale.Id; row.ResolvedByUserId = actor; row.ResolvedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        return ToDto(row);
    }

    public async Task<PendingOfflineSaleDto> VoidAsync(Guid id, Guid actor, string reason, CancellationToken ct)
    {
        reason = reason.Trim();
        if (reason.Length < 3) throw new RequestException(400, "اكتب السبب.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var row = await db.PendingOfflineSales.SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw new RequestException(404, "البيع المعلّق غير موجود.");
        if (row.Status == PendingOfflineSale.Voided && row.ResolvedByUserId == actor && row.ResolutionNote == reason) return ToDto(row);
        if (row.Status != PendingOfflineSale.Pending) throw new ConflictException("لم يعد هذا البيع معلّقًا.");
        row.Status = PendingOfflineSale.Voided; row.ResolvedByUserId = actor; row.ResolvedAtUtc = DateTime.UtcNow; row.ResolutionNote = reason;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return ToDto(row);
    }
}

public sealed class CashierRegisterService(AppDbContext db)
{
    public static readonly TimeSpan OnlineWindow = TimeSpan.FromMinutes(5);

    private async Task<int> HoursAsync(CancellationToken ct)
        => (await db.RegisterPolicies.AsNoTracking().SingleOrDefaultAsync(x => x.Id == 1, ct))?.Hours ?? 24;

    public async Task<RegisterHeartbeatResultDto> HeartbeatAsync(Guid branchId, Guid actor, RegisterHeartbeatDto r, CancellationToken ct)
    {
        if (r.RegisterId == Guid.Empty) throw new RequestException(400, "RegisterId is required.");
        var now = DateTime.UtcNow;
        var register = await db.CashierRegisters.SingleOrDefaultAsync(x => x.Id == r.RegisterId, ct);
        if (register is null) db.CashierRegisters.Add(register = new() { Id = r.RegisterId, BranchId = branchId });
        else if (register.BranchId != branchId) throw new ConflictException("هذا الجهاز مسجّل لفرع آخر.");
        register.Name = r.Name.Trim(); register.AppVersion = r.AppVersion?.Trim(); register.PendingSales = r.PendingSales;
        register.LastUserId = actor; register.LastSeenAtUtc = now;
        if (register.Code is null)
        {
            // Next free K-number in this branch; the unique index guards two registers registering at the same moment.
            var used = await db.CashierRegisters.Where(x => x.BranchId == branchId && x.Code != null).Select(x => x.Code!).ToListAsync(ct);
            var n = 1;
            while (used.Contains($"K{n}")) n++;
            register.Code = $"K{n}";
        }
        await db.SaveChangesAsync(ct);
        var hours = await HoursAsync(ct);
        return new(now, hours, now.AddHours(hours)) { RegisterCode = register.Code };
    }

    public async Task<IReadOnlyList<CashierRegisterDto>> ListAsync(Guid? branchId, CancellationToken ct)
    {
        var since = DateTime.UtcNow - OnlineWindow;
        return await db.CashierRegisters.AsNoTracking().Where(x => branchId == null || x.BranchId == branchId).OrderBy(x => x.Name)
            .Select(x => new CashierRegisterDto(x.Id, x.BranchId, x.Name, x.LastUserId, x.LastSeenAtUtc, x.AppVersion, x.PendingSales, x.LastSeenAtUtc >= since) { Code = x.Code })
            .ToListAsync(ct);
    }
}
