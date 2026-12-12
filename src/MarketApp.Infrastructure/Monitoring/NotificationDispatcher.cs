using MarketApp.Domain.Entity.Monitoring;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
namespace MarketApp.Infrastructure.Monitoring;
public sealed class NotificationDispatcher(IServiceScopeFactory scopes,ILogger<NotificationDispatcher> log):BackgroundService
{
 protected override async Task ExecuteAsync(CancellationToken stop){
  using var timer=new PeriodicTimer(TimeSpan.FromSeconds(15));
  while(!stop.IsCancellationRequested){try{
   using var scope=scopes.CreateScope();var db=scope.ServiceProvider.GetRequiredService<AppDbContext>();
   var ids=await db.NotificationOutbox.AsNoTracking().Where(x=>x.CompletedAtUtc==null&&x.NextAttemptAtUtc<=DateTime.UtcNow).OrderBy(x=>x.CreatedAtUtc).Select(x=>x.Id).Take(50).ToListAsync(stop);
   foreach(var id in ids){try{await DispatchAsync(db,id,stop);}catch(OperationCanceledException)when(stop.IsCancellationRequested){throw;}catch(Exception ex){
    db.ChangeTracker.Clear();var pending=await db.NotificationOutbox.SingleOrDefaultAsync(x=>x.Id==id,stop);
    if(pending is not null&&pending.CompletedAtUtc is null){pending.Attempts++;pending.LastErrorCode=ex.GetType().Name;pending.NextAttemptAtUtc=DateTime.UtcNow.AddSeconds(Math.Min(3600,15*Math.Pow(2,Math.Min(pending.Attempts,8))));await db.SaveChangesAsync(stop);}
    log.LogError("Notification delivery failed for {OutboxId}; retry scheduled. Type {Type}",id,ex.GetType().Name);
   }finally{db.ChangeTracker.Clear();}}
  }catch(OperationCanceledException)when(stop.IsCancellationRequested){break;}catch(Exception ex){log.LogError("Notification worker unavailable: {Type}",ex.GetType().Name);}
  try{if(!await timer.WaitForNextTickAsync(stop))break;}catch(OperationCanceledException)when(stop.IsCancellationRequested){break;}}
 }
 public static async Task DispatchAsync(AppDbContext db,Guid id,CancellationToken ct=default){
  await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
  var item=await db.NotificationOutbox.SingleAsync(x=>x.Id==id,ct);if(item.CompletedAtUtc.HasValue)return;
  var a=await db.AuditEvents.SingleAsync(x=>x.Id==item.AuditEventId,ct);var users=await NotificationRouting.Targets(db,a,ct);
  if ((a.EntityType is "PurchaseInvoice" or "StockTransfer" or "BranchRequest") &&
      !string.IsNullOrEmpty(a.EntityId) && a.Severity == "Information")
  {
      var events = db.AuditEvents.Where(e => e.EntityType == a.EntityType && e.EntityId == a.EntityId);
      var older = await (from n in db.UserNotifications
                         join e in events on n.AuditEventId equals e.Id
                         where n.Severity == "Information" && n.ArchivedAtUtc == null &&
                               e.OccurredAtUtc < a.OccurredAtUtc
                         select n).ToListAsync(ct);
      foreach (var card in older) card.ArchivedAtUtc = DateTime.UtcNow;
      var newer = await db.NotificationOutbox.AnyAsync(o => o.CompletedAtUtc != null &&
          events.Any(e => e.Id == o.AuditEventId && e.OccurredAtUtc > a.OccurredAtUtc), ct);
      if (newer) users.Clear();
  }
  var existing=await db.UserNotifications.Where(x=>x.AuditEventId==a.Id).Select(x=>x.UserId).ToListAsync(ct);
  var title=users.Count==0?"":await NotificationRouting.TitleWithNumberAsync(db,a,ct);
  foreach(var user in users.Keys.Except(existing))db.UserNotifications.Add(new(){UserId=user,AuditEventId=a.Id,Title=title,Severity=a.Severity,Link=users[user],CreatedAtUtc=a.OccurredAtUtc});
  item.CompletedAtUtc=DateTime.UtcNow;item.LastErrorCode=null;await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
 }
}
