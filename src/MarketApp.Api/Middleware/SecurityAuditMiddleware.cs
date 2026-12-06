using System.Security.Claims;
using MarketApp.Infrastructure.Monitoring;
using MarketApp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
namespace MarketApp.Api.Middleware;
// Authentication outcomes contain route/status only, never request bodies or tokens.
public sealed class SecurityAuditMiddleware(RequestDelegate next,ILogger<SecurityAuditMiddleware> log)
{
 public async Task InvokeAsync(HttpContext context,IServiceScopeFactory scopes){
  await next(context);var route=(context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText??"Unmatched";
  var login=route.Equals("api/auth/login",StringComparison.OrdinalIgnoreCase);var logout=route.Equals("api/auth/logout",StringComparison.OrdinalIgnoreCase);var rejected=context.Response.StatusCode is 401 or 403;if(!login&&!logout&&!rejected)return;
  try{await using var scope=scopes.CreateAsyncScope();var db=scope.ServiceProvider.GetRequiredService<AppDbContext>();
   var a=AuditCapture.New(context,"Access",login?(context.Response.StatusCode<300?"LoginSucceeded":"LoginFailed"):logout?"LoggedOut":"Denied");a.Severity=rejected?"Warning":"Information";
   if(context.Items["AuditLoginPrincipal"] is ClaimsPrincipal principal&&Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier),out var actor)){a.ActorId=actor;a.ActorName=principal.Identity?.Name??"User";}
   a.ChangesJson=System.Text.Json.JsonSerializer.Serialize(new{route,status=context.Response.StatusCode});db.AuditEvents.Add(a);db.NotificationOutbox.Add(new(){AuditEventId=a.Id});using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));await db.SaveChangesAsync(timeout.Token);
  }catch(Exception ex){log.LogCritical("Security audit could not be persisted. Trace {Trace}; type {Type}",context.TraceIdentifier,ex.GetType().Name);}
 }
}
