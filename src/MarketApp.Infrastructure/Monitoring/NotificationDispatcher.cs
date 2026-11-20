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
  var a=await db.AuditEvents.SingleAsync(x=>x.Id==item.AuditEventId,ct);var users=await NotificationRouting.Recipients(db,a,ct);
  var existing=await db.UserNotifications.Where(x=>x.AuditEventId==a.Id).Select(x=>x.UserId).ToListAsync(ct);
  var financialReaders = a.EntityType is "BulkPriceChange" or "PurchaseInvoice" or "PurchaseCurrencySnapshot" or "ExchangeRate" or "UsdPricingActivation" or "PriceProtection"
    ? await (from ur in db.UserRoles join role in db.Roles on ur.RoleId equals role.Id
        where role.Name == MarketApp.Application.Common.Security.AppRoles.Stakeholder || role.Name == MarketApp.Application.Common.Security.AppRoles.FinanceManager
        select ur.UserId).Distinct().ToListAsync(ct) : [];
  var auditors = a.EntityType is "PriceProtection" or "PurchaseInvoice" or "PurchaseCurrencySnapshot"
    ? await (from ur in db.UserRoles join role in db.Roles on ur.RoleId equals role.Id
        where role.Name == MarketApp.Application.Common.Security.AppRoles.SystemAuditor
        select ur.UserId).Distinct().ToListAsync(ct) : [];
  string TargetLink(Guid user) => (a.EntityType is "PurchaseInvoice" or "PurchaseCurrencySnapshot") && Guid.TryParse(a.EntityId, out _)
    ? financialReaders.Contains(user) ? "/purchase-costs/" + a.EntityId : auditors.Contains(user) ? "/audit" : "/purchase-invoices/" + a.EntityId
    : a.EntityType == "PriceProtection"
    ? financialReaders.Contains(user) ? "/usd-pricing" : auditors.Contains(user) ? "/audit" : "/pricing"
    : (a.EntityType is "BulkPriceChange" or "ExchangeRate" or "UsdPricingActivation") && !financialReaders.Contains(user) ? "/audit" : NotificationRouting.Link(a);
  foreach(var user in users.Except(existing))db.UserNotifications.Add(new(){UserId=user,AuditEventId=a.Id,Title=NotificationRouting.Title(a),Severity=a.Severity,Link=TargetLink(user),CreatedAtUtc=a.OccurredAtUtc});
  item.CompletedAtUtc=DateTime.UtcNow;item.LastErrorCode=null;await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
 }
}
