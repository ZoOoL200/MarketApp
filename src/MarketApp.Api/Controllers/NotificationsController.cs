using System.Security.Claims;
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
 private static NotificationDto Dto(UserNotification n)=>new(n.Id,n.AuditEventId,n.Title,n.Severity,n.Link,n.CreatedAtUtc,n.ReadAtUtc,n.AcknowledgedAtUtc,n.ArchivedAtUtc);
 [HttpGet]
 public async Task<IActionResult> List([FromQuery]int pageNumber=1,[FromQuery]int pageSize=25,[FromQuery]string filter="all",CancellationToken ct=default){
  if(pageNumber<1||pageNumber>1000000||pageSize<1||pageSize>100||filter is not("all" or "unread" or "archived"))return BadRequest();
  var q=db.UserNotifications.AsNoTracking().Where(n=>n.UserId==Actor);q=filter=="archived"?q.Where(n=>n.ArchivedAtUtc!=null):q.Where(n=>n.ArchivedAtUtc==null);if(filter=="unread")q=q.Where(n=>n.ReadAtUtc==null);
  var count=await q.CountAsync(ct);var rows=await q.OrderByDescending(n=>n.CreatedAtUtc).ThenBy(n=>n.Id).Skip((pageNumber-1)*pageSize).Take(pageSize).ToListAsync(ct);
  return Ok(new PagedResult<NotificationDto>(rows.Select(Dto).ToList(),count,pageNumber,pageSize));
 }
 [HttpGet("counts")]
 public async Task<IActionResult> Counts(CancellationToken ct)=>Ok(new NotificationCounts(await db.UserNotifications.CountAsync(n=>n.UserId==Actor&&n.ReadAtUtc==null&&n.ArchivedAtUtc==null,ct),await db.UserNotifications.CountAsync(n=>n.UserId==Actor&&n.Severity!="Information"&&n.AcknowledgedAtUtc==null,ct)));
 [HttpPost("{id:guid}/{operation}")]
 public async Task<IActionResult> Change(Guid id,string operation,CancellationToken ct){
  if(operation is not("read" or "acknowledge" or "archive" or "restore"))return BadRequest();
  var n=await db.UserNotifications.SingleOrDefaultAsync(x=>x.Id==id&&x.UserId==Actor,ct);if(n is null)return NotFound();
  if(operation=="read")n.ReadAtUtc??=DateTime.UtcNow;
  if(operation=="acknowledge"){n.ReadAtUtc??=DateTime.UtcNow;n.AcknowledgedAtUtc??=DateTime.UtcNow;}
  if(operation=="archive"){if(n.Severity!="Information"&&n.AcknowledgedAtUtc is null)return Problem(statusCode:409,detail:"Acknowledge this important notification before archiving it.");n.ArchivedAtUtc??=DateTime.UtcNow;}
  if(operation=="restore")n.ArchivedAtUtc=null;
  await db.SaveChangesAsync(ct);return Ok(Dto(n));
 }
}
