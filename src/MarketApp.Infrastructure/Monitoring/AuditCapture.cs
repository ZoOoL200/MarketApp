using System.Security.Claims;
using System.Text.Json;
using MarketApp.Domain.Entity.Monitoring;
using MarketApp.Infrastructure.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
namespace MarketApp.Infrastructure.Monitoring;
public static class AuditCapture
{
 // Allow-list: never serialize complete entity/request objects or credentials.
 private static readonly HashSet<string> Fields=new(StringComparer.Ordinal){
 "CentralReviewerId","ParentTransferId","FinalLocationId","BaselineUsd","MinimumUsd","SuggestedUsd","FinanceApproved","FinanceReviewerId","FinanceReviewedAtUtc","ApprovedAtUtc","ApprovedByUserId","CurrentRateId","ChangeSdg","AvailableAfterSdg","EntitlementSdg","CumulativeNetSdg","AvailableSdg","ThroughUtc","StartUtc","Kind","Sequence","ReversesEntryId","ClientOperationId","CreatedByUserId","Id","UserId","RoleId","BranchId","ProductId","CategoryId","SupplierId","InventoryLocationId","SourceLocationId","DestinationLocationId","PurchaseInvoiceId","StockTransferId","SalesInvoiceId","SalesInvoiceLineId","EmployeeUserId","ManagerUserId","Name","UserName","Code","Sku","Number","Status","IsActive","EmailConfirmed","LockoutEnd","AccessFailedCount","Quantity","ReturnedQuantity","QuantityBefore","QuantityAfter","QuantityChange","MovementType","Revision","BaselineRevision","NewBaselineUnitPrice","NewMinimumSellingPrice","QuantityAtChange","LineNumber","UnitPrice","UnitCost","UnitCostUsd","AverageUnitCostUsd","UnitCostUsdSnapshot","BaselineUnitPriceSnapshot","BaselineUnitPrice","MinimumSellingPrice","SellingUnitPrice","Amount","Percent","Category","OccurredAtUtc","SoldAtUtc","InvoiceDate","PostedAtUtc","ReceivedAtUtc","ReceivedByUserId","ShippedAtUtc","ReturnedAtUtc","ReturnRequestedAtUtc","VoidedAtUtc","VoidedByUserId","EffectiveFromUtc","Restock","SortOrder","IsReady","DeletedAtUtc"};
 public static bool IsAudited(EntityEntry e)=>e.Entity is not MarketApp.Domain.Entity.Sales.CashierRegister && // register heartbeats are telemetry, not records
  (e.Metadata.ClrType.Namespace?.StartsWith("MarketApp.Domain.Entity.")==true&&e.Metadata.ClrType.Namespace!="MarketApp.Domain.Entity.Monitoring"||e.Entity is ApplicationUser or ApplicationUserBranch||e.Metadata.ClrType.Name.StartsWith("IdentityUserRole")||e.Metadata.ClrType.Name.StartsWith("IdentityRole`"));
 public static AuditEvent? Capture(EntityEntry entry,HttpContext? http){
  if(!IsAudited(entry)||entry.State is not(EntityState.Added or EntityState.Modified or EntityState.Deleted))return null;
  var changes=new SortedDictionary<string,object?>();
  foreach(var p in entry.Properties.Where(p=>Fields.Contains(p.Metadata.Name))){
   if(entry.State==EntityState.Modified&&(!p.IsModified||Equals(p.OriginalValue,p.CurrentValue)))continue;
   changes[p.Metadata.Name]=new{before=entry.State==EntityState.Added?null:p.OriginalValue,after=entry.State==EntityState.Deleted?null:p.CurrentValue};
  }
  if(entry.Metadata.ClrType.Namespace?.StartsWith("MarketApp.Domain.Entity.")==true){
   foreach(var p in entry.Properties.Where(p=>!Fields.Contains(p.Metadata.Name)&&p.Metadata.Name is not("Version" or "UpdatedAtUtc" or "CreatedAtUtc" or "RequestHash" or "ContentHash" or "StorageKey")&&(entry.State!=EntityState.Modified||p.IsModified&&!Equals(p.OriginalValue,p.CurrentValue))))changes[p.Metadata.Name]=new{changed=true,valueOmitted=true};
  }
  if(entry.Entity is ApplicationUser&&entry.State==EntityState.Modified&&entry.Properties.Any(p=>p.Metadata.Name=="PasswordHash"&&p.IsModified&&!Equals(p.OriginalValue,p.CurrentValue)))changes["PasswordChanged"]=true;
  if(changes.Count==0)return null;
  var type=entry.Metadata.ClrType.Name.Split('`')[0];var a=New(http,type,entry.State.ToString());
  a.EntityId=string.Join("/",entry.Properties.Where(p=>p.Metadata.IsPrimaryKey()).Select(p=>p.CurrentValue?.ToString()));
  a.BranchId=entry.Properties.FirstOrDefault(p=>p.Metadata.Name=="BranchId")?.CurrentValue as Guid?;a.ChangesJson=JsonSerializer.Serialize(changes);
  a.Severity=type is "BulkPriceChange" or "PurchaseCurrencySnapshot" or "ApplicationUser" or "IdentityUserRole" or "IdentityRole" or "BranchProductPrice" or "ManagerProfitShare" or "ManagerLedgerEntry" or "UsdPricingActivation" or "ExchangeRate"?"Warning":"Information";return a;
 }
 public static AuditEvent New(HttpContext? http,string type,string action)=>new(){ActorId=Guid.TryParse(http?.User.FindFirstValue(ClaimTypes.NameIdentifier),out var id)?id:null,ActorName=http?.User.Identity?.Name??(http is null?"System":"Anonymous"),CorrelationId=http?.TraceIdentifier??Guid.NewGuid().ToString("N"),EntityType=type,Action=action};
}
