using MarketApp.Domain.Entity.Monitoring;
using MarketApp.Infrastructure.Monitoring;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Infrastructure.Persistence;
public partial class AppDbContext
{
 private readonly IHttpContextAccessor? _http;
 public DbSet<AuditEvent> AuditEvents=>Set<AuditEvent>();
 public DbSet<NotificationOutbox> NotificationOutbox=>Set<NotificationOutbox>();
 public DbSet<UserNotification> UserNotifications=>Set<UserNotification>();
 public DbSet<AuditReview> AuditReviews=>Set<AuditReview>();
 public AuditEvent CreateAuditEvent(string type,string action)=>AuditCapture.New(_http?.HttpContext,type,action);
 private List<object> PrepareAudit(){
  ChangeTracker.DetectChanges();
  if(ChangeTracker.Entries().Any(e=>e.Entity is MarketApp.Domain.Entity.Pricing.BulkPriceChange or MarketApp.Domain.Entity.Purchasing.PurchaseCurrencySnapshot or MarketApp.Domain.Entity.Purchasing.PurchaseCurrencyLine or AuditEvent or AuditReview or MarketApp.Domain.Entity.Finance.ManagerLedgerEntry or MarketApp.Domain.Entity.Pricing.UsdPricingActivation or MarketApp.Domain.Entity.Pricing.ExchangeRate&&e.State is EntityState.Modified or EntityState.Deleted))throw new InvalidOperationException("Audit evidence is append-only.");
  var created=new List<object>();
  foreach(var entry in ChangeTracker.Entries().ToArray()){
   var a=AuditCapture.Capture(entry,_http?.HttpContext);if(a is null)continue;a.BranchId??=ResolveBranch(entry);AuditEvents.Add(a);created.Add(a);
   if(NotificationRouting.NeedsDelivery(a)){var item=new NotificationOutbox{AuditEventId=a.Id};NotificationOutbox.Add(item);created.Add(item);}
  }return created;
 }
 private Guid? ResolveBranch(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry){
  Guid? Id(string name)=>entry.Properties.FirstOrDefault(p=>p.Metadata.Name==name)?.CurrentValue as Guid?;
  if(Id("InventoryLocationId") is Guid location){var local=InventoryLocations.Local.FirstOrDefault(x=>x.Id==location);return local is not null?local.BranchId:InventoryLocations.AsNoTracking().Where(x=>x.Id==location).Select(x=>x.BranchId).FirstOrDefault();}
  if(Id("SalesInvoiceId") is Guid sale)return SalesInvoices.Local.FirstOrDefault(x=>x.Id==sale)?.BranchId??SalesInvoices.AsNoTracking().Where(x=>x.Id==sale).Select(x=>(Guid?)x.BranchId).FirstOrDefault();
  return null;
 }
 public override int SaveChanges(bool acceptAllChangesOnSuccess){var created=PrepareAudit();try{return base.SaveChanges(acceptAllChangesOnSuccess);}catch{foreach(var e in created)Entry(e).State=EntityState.Detached;throw;}}
 public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess,CancellationToken ct=default){var created=PrepareAudit();try{return await base.SaveChangesAsync(acceptAllChangesOnSuccess,ct);}catch{foreach(var e in created)Entry(e).State=EntityState.Detached;throw;}}
}
