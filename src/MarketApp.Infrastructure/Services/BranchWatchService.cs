using MarketApp.Application.Services;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MarketApp.Infrastructure.Services;

// BRD section 7 notifications: tell the owner (finance) about a branch that did not close its day, or whose
// cashier has not been in touch for more than a day. Each branch is reported at most once per Sudan day and kind.
public sealed class BranchWatchService(AppDbContext db)
{
    public const string EntityType = "BranchWatch", ClosingOverdue = "ClosingOverdue", RegisterOffline = "RegisterOffline";

    public async Task<int> RunAsync(DateTime nowUtc, CancellationToken ct)
    {
        var today = SaleReceiptNumber.BusinessDay(nowUtc);
        var midnight = TimeZoneInfo.ConvertTimeToUtc(today.ToDateTime(TimeOnly.MinValue), SaleReceiptNumber.BranchZone);
        var since = nowUtc.AddDays(-1);
        var branches = await db.Branches.AsNoTracking().Where(b => b.IsActive).Select(b => new { b.Id, b.Name }).ToListAsync(ct);
        var raised = 0;
        foreach (var b in branches)
        {
            // Records from before today that no closing has taken yet.
            var oldest = await db.SalesInvoices.AsNoTracking().Where(s => s.BranchId == b.Id && s.DailyClosingId == null && s.SoldAtUtc < midnight)
                .Select(s => (DateTime?)s.SoldAtUtc).MinAsync(ct);
            var expense = await db.BranchExpenses.AsNoTracking().Where(e => e.BranchId == b.Id && e.DailyClosingId == null && e.VoidedAtUtc == null &&
                e.PaidFromDrawer && e.CreatedAtUtc < midnight).Select(e => (DateTime?)e.CreatedAtUtc).MinAsync(ct);
            if ((oldest ?? expense) is DateTime from)
                raised += await RaiseAsync(b.Id, b.Name, ClosingOverdue, today, new { b.Name, OpenSinceUtc = oldest is null || expense < oldest ? expense : oldest }, ct);

            var lastSeen = await db.CashierRegisters.AsNoTracking().Where(r => r.BranchId == b.Id).Select(r => (DateTime?)r.LastSeenAtUtc).MaxAsync(ct);
            if (lastSeen is DateTime seen && seen < since)
                raised += await RaiseAsync(b.Id, b.Name, RegisterOffline, today, new { b.Name, LastSeenAtUtc = seen }, ct);
        }
        return raised;
    }

    private async Task<int> RaiseAsync(Guid branchId, string name, string action, DateOnly day, object details, CancellationToken ct)
    {
        var key = $"{action}:{branchId:N}:{day:yyyyMMdd}";
        if (await db.AuditEvents.AnyAsync(a => a.EntityType == EntityType && a.CorrelationId == key, ct)) return 0;
        var audit = db.CreateAuditEvent(EntityType, action);
        audit.CorrelationId = key;
        audit.EntityId = branchId.ToString();
        audit.BranchId = branchId;
        audit.ActorName = "System";
        audit.Severity = "Warning";
        audit.ChangesJson = System.Text.Json.JsonSerializer.Serialize(details);
        db.AuditEvents.Add(audit);
        db.NotificationOutbox.Add(new() { AuditEventId = audit.Id });
        await db.SaveChangesAsync(ct);
        return 1;
    }
}

public sealed class BranchWatchWorker(IServiceScopeFactory scopes, ILogger<BranchWatchWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(30));
        try
        {
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<BranchWatchService>().RunAsync(DateTime.UtcNow, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                catch (Exception exception) { logger.LogWarning(exception, "Branch watch failed; it will retry."); }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { /* Shutdown. */ }
    }
}
