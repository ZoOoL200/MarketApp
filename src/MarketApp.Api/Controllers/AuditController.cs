using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Monitoring;
using MarketApp.Domain.Entity.Monitoring;
using MarketApp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Controllers;
[ApiController,Route("api/audit"),Authorize(Policy="AuthenticatedUser",Roles=AppRoles.SystemAuditor)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class AuditController(AppDbContext db):ControllerBase
{
 private Guid Actor=>Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
 private IQueryable<AuditEvent> Query(AuditQuery f){
  var start=f.FromUtc??DateTime.UtcNow.AddDays(-7);var end=f.ToUtc??DateTime.UtcNow;
  if(start.Kind!=DateTimeKind.Utc||end.Kind!=DateTimeKind.Utc||start>=end||end-start>TimeSpan.FromDays(366))throw new MarketApp.Application.Common.Exceptions.RequestException(400,"Use UTC dates, an exclusive end, and at most 366 days.");
  // EntityType may name several record types separated by commas (the screen's categories).
  var types=f.EntityType?.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
  var query=db.AuditEvents.AsNoTracking().Where(x=>x.OccurredAtUtc>=start&&x.OccurredAtUtc<end&&(f.ActorId==null||x.ActorId==f.ActorId)&&(f.BranchId==null||x.BranchId==f.BranchId)&&(types==null||types.Length==0||types.Contains(x.EntityType))&&(f.Action==null||x.Action==f.Action));
  if (!string.IsNullOrWhiteSpace(f.ActorName)) {
   var name = f.ActorName.Trim().ToUpperInvariant();
   query = query.Where(x => x.ActorName.ToUpper().Contains(name));
  }
  if (!string.IsNullOrWhiteSpace(f.BranchName)) {
   var name = f.BranchName.Trim().ToUpperInvariant();
   query = query.Where(x => db.Branches.Any(b => b.Id == x.BranchId && b.Name.ToUpper().Contains(name)));
  }
  return query;
 }
 private static AuditDto Dto(AuditEvent a)=>new(a.Id,a.OccurredAtUtc,a.ActorId,a.ActorName,a.EntityType,a.EntityId,a.BranchId,a.Action,a.Severity,a.ChangesJson,a.CorrelationId);
 [HttpGet]
 public async Task<IActionResult> List([FromQuery]AuditQuery f,CancellationToken ct){var q=Query(f);var count=await q.CountAsync(ct);var rows=await q.OrderByDescending(x=>x.OccurredAtUtc).ThenBy(x=>x.Id).Skip((f.PageNumber-1)*f.PageSize).Take(f.PageSize).ToListAsync(ct);return Ok(new PagedResult<AuditDto>(rows.Select(Dto).ToList(),count,f.PageNumber,f.PageSize));}
 [HttpGet("{id:guid}")]
 public async Task<IActionResult> Get(Guid id,CancellationToken ct){var a=await db.AuditEvents.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,ct);return a is null?NotFound():Ok(Dto(a));}
 [HttpGet("{id:guid}/reviews")]
 public async Task<IActionResult> Reviews(Guid id,[FromQuery]int pageNumber=1,[FromQuery]int pageSize=25,CancellationToken ct=default){
  if(pageNumber<1||pageNumber>1000000||pageSize<1||pageSize>100)return BadRequest();var q=db.AuditReviews.AsNoTracking().Where(x=>x.AuditEventId==id);var count=await q.CountAsync(ct);
  var rows=await q.OrderBy(x=>x.CreatedAtUtc).ThenBy(x=>x.Id).Skip((pageNumber-1)*pageSize).Take(pageSize).Select(x=>new AuditReviewDto(x.Id,x.ReviewerId,x.CreatedAtUtc,x.Status,x.Note)).ToListAsync(ct);return Ok(new PagedResult<AuditReviewDto>(rows,count,pageNumber,pageSize));
 }
 [HttpPost("{id:guid}/reviews")]
 public async Task<IActionResult> Review(Guid id,AddAuditReview request,CancellationToken ct){
  if(request.Note.Trim().Length<3)return BadRequest();if(!await db.AuditEvents.AnyAsync(x=>x.Id==id,ct))return NotFound();
  var row=new AuditReview{AuditEventId=id,ReviewerId=Actor,Status=request.Status,Note=request.Note.Trim()};db.AuditReviews.Add(row);await db.SaveChangesAsync(ct);return Ok(new AuditReviewDto(row.Id,row.ReviewerId,row.CreatedAtUtc,row.Status,row.Note));
 }
 [HttpPost("export")]
 public async Task<IActionResult> Export(AuditQuery f,CancellationToken ct){
  var rows=await Query(f).OrderBy(x=>x.OccurredAtUtc).ThenBy(x=>x.Id).Take(1001).ToListAsync(ct);if(rows.Count>1000)return Problem(statusCode:400,detail:"Narrow filters to at most 1000 records per export.");
  var a=db.CreateAuditEvent("AuditExport","Exported");a.ChangesJson=System.Text.Json.JsonSerializer.Serialize(new{count=rows.Count,f.FromUtc,f.ToUtc,f.ActorId,f.BranchId,f.ActorName,f.BranchName,f.EntityType,f.Action});db.AuditEvents.Add(a);db.NotificationOutbox.Add(new(){AuditEventId=a.Id});await db.SaveChangesAsync(ct);
  return File(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(rows.Select(Dto)),"application/json","market-audit.json");
 }
 [HttpGet("delivery-health")]
 public async Task<IActionResult> Health(CancellationToken ct){var q=db.NotificationOutbox.AsNoTracking().Where(x=>x.CompletedAtUtc==null);return Ok(new DeliveryHealth(await q.CountAsync(ct),await q.CountAsync(x=>x.Attempts>0,ct),await q.Select(x=>(DateTime?)x.CreatedAtUtc).MinAsync(ct)));}
}
