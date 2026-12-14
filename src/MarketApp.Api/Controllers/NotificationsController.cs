using System.Security.Claims;
using MarketApp.Application.Common.Security;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Monitoring;
using MarketApp.Domain.Entity.Monitoring;
using MarketApp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Controllers;
[ApiController,Route("api/notifications"),Authorize(Policy="AuthenticatedUser")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class NotificationsController(AppDbContext db):ControllerBase
{
 private Guid Actor=>Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
 // Recheck current roles and branch assignment for previously delivered cards too.
 private IQueryable<UserNotification> Inbox(){
  var actor=Actor;
  var own=db.UserNotifications.Where(n=>n.UserId==actor);
  if(User.IsInRole(AppRoles.SystemAuditor))return own;
  var admin=User.IsInRole(AppRoles.SystemAdmin);
  var financial=User.IsInRole(AppRoles.FinanceManager);
  var warehouse=User.IsInRole(AppRoles.WarehouseOperator);
  var buying=User.IsInRole(AppRoles.PurchasingManager);
  var manager=User.IsInRole(AppRoles.BranchManager);
  var branches=db.UserBranchAssignments.Where(b=>b.UserId==actor && b.Branch.IsActive).Select(b=>b.BranchId);
  var transfers=db.StockTransfers.Where(t=>
     (warehouse && (t.SourceLocation.BranchId==null || t.DestinationLocation.BranchId==null)) ||
     (manager && ((t.SourceLocation.BranchId.HasValue && branches.Contains(t.SourceLocation.BranchId.Value)) ||
       (t.DestinationLocation.BranchId.HasValue && branches.Contains(t.DestinationLocation.BranchId.Value)))));
  return from n in own join a in db.AuditEvents on n.AuditEventId equals a.Id
   where (n.Link!="/audit" && !n.Link.StartsWith("/audit?")) && (
    (a.EntityType=="BranchRequest" && (
       (financial && a.Action=="Added") ||
       (warehouse && a.Action!="Added" && a.BranchId==null) ||
       (manager && a.Action!="Added" && a.BranchId.HasValue && branches.Contains(a.BranchId.Value)))) ||
    (admin && (a.EntityType=="ApplicationUser"||a.EntityType=="ApplicationUserBranch"||a.EntityType=="IdentityUserRole"||a.EntityType=="IdentityRole")) ||
    (financial && a.EntityType=="StockTransfer" && n.Link=="/transfer-reviews") ||
    (financial && (a.EntityType=="StakeholderExpense" || a.EntityType=="PurchaseInvoice" && n.Link.StartsWith("/purchase-costs/"))) ||
    (financial && (a.EntityType=="ExchangeRate"||a.EntityType=="BulkPriceChange"||a.EntityType=="UsdPricingActivation"||a.EntityType=="PriceProtection"||a.EntityType=="BranchProductPrice"||a.EntityType=="BranchExpense"||a.EntityType=="ManagerLedgerEntry"||a.EntityType=="PurchaseCurrencySnapshot")) ||
    (buying && (a.EntityType=="PurchaseInvoice"||a.EntityType=="PurchaseCurrencySnapshot")) ||
    (warehouse && a.EntityType=="PurchaseInvoice" && (n.Title=="فاتورة مشتريات مُرحّلة بانتظار الاستلام" || (a.ChangesJson.Contains("\"PostedAtUtc\":") && a.ChangesJson.Contains("\"Status\":") && a.Action=="Modified"))) ||
    (manager && a.BranchId.HasValue && branches.Contains(a.BranchId.Value) && (a.EntityType=="PriceProtection"||a.EntityType=="BranchProductPrice"||a.EntityType=="BranchExpense"||a.EntityType=="ManagerLedgerEntry")) ||
    (a.EntityType=="StockTransfer" && transfers.Any(t=>t.Id.ToString().ToLower()==a.EntityId.ToLower())))
   select n;
 }
 private static NotificationDto Dto(UserNotification n)=>new(n.Id,n.AuditEventId,n.Title,n.Severity,n.Link,n.CreatedAtUtc,n.ReadAtUtc,n.AcknowledgedAtUtc,n.ArchivedAtUtc);
 [HttpGet]
 public async Task<IActionResult> List([FromQuery]int pageNumber=1,[FromQuery]int pageSize=25,[FromQuery]string filter="all",CancellationToken ct=default){
  if(pageNumber<1||pageNumber>1000000||pageSize<1||pageSize>100||filter is not("all" or "unread" or "archived"))return BadRequest();
  var q=Inbox().AsNoTracking();q=filter=="archived"?q.Where(n=>n.ArchivedAtUtc!=null):q.Where(n=>n.ArchivedAtUtc==null);if(filter=="unread")q=q.Where(n=>n.ReadAtUtc==null);
  var count=await q.CountAsync(ct);var rows=await q.OrderByDescending(n=>n.CreatedAtUtc).ThenBy(n=>n.Id).Skip((pageNumber-1)*pageSize).Take(pageSize).ToListAsync(ct);
  return Ok(new PagedResult<NotificationDto>(rows.Select(Dto).ToList(),count,pageNumber,pageSize));
 }
 [HttpGet("counts")]
 public async Task<IActionResult> Counts(CancellationToken ct)=>Ok(new NotificationCounts(await Inbox().CountAsync(n=>n.ReadAtUtc==null&&n.ArchivedAtUtc==null,ct),await Inbox().CountAsync(n=>n.Severity!="Information"&&n.AcknowledgedAtUtc==null,ct)));
 // Marks every unread card in the caller's inbox as read. Important cards still need their own acknowledgement.
 [HttpPost("read-all")]
 public async Task<IActionResult> ReadAll(CancellationToken ct){
  var now=DateTime.UtcNow;
  var rows=await Inbox().Where(n=>n.ReadAtUtc==null&&n.ArchivedAtUtc==null).ToListAsync(ct);
  foreach(var n in rows)n.ReadAtUtc=now;
  if(rows.Count>0)await db.SaveChangesAsync(ct);
  return Ok(new NotificationReadAllResult(rows.Count));
 }
 [HttpPost("{id:guid}/{operation}")]
 public async Task<IActionResult> Change(Guid id,string operation,CancellationToken ct){
  if(operation is not("read" or "acknowledge" or "archive" or "restore"))return BadRequest();
  var n=await Inbox().SingleOrDefaultAsync(x=>x.Id==id,ct);if(n is null)return NotFound();
  if(operation=="read")n.ReadAtUtc??=DateTime.UtcNow;
  if(operation=="acknowledge"){n.ReadAtUtc??=DateTime.UtcNow;n.AcknowledgedAtUtc??=DateTime.UtcNow;}
  if(operation=="archive"){if(n.Severity!="Information"&&n.AcknowledgedAtUtc is null)return Problem(statusCode:409,detail:"Acknowledge this important notification before archiving it.");n.ArchivedAtUtc??=DateTime.UtcNow;}
  if(operation=="restore")n.ArchivedAtUtc=null;
  await db.SaveChangesAsync(ct);return Ok(Dto(n));
 }
}
