using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Monitoring;
using MarketApp.Domain.Entity.Monitoring;
using MarketApp.Infrastructure.Monitoring;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Tests;
public sealed partial class SalesApiTests
{
 [Fact]
 public async Task Audit_filters_by_partial_actor_and_branch_name_in_list_and_export()
 {
  await using var db=NewDb();
  var match=new AuditEvent{ActorName="حساب المراقبة",BranchId=_branch,EntityType="Price",Action="Modified"};
  db.AuditEvents.AddRange(match,
   new AuditEvent{ActorName=match.ActorName,BranchId=_otherBranch,EntityType="Price",Action="Modified"},
   new AuditEvent{ActorName="آخر",BranchId=_branch,EntityType="Price",Action="Modified"});
  await db.SaveChangesAsync();
  Role(AppRoles.SystemAuditor,_owner);
  var list=await _client.GetFromJsonAsync<PagedResult<AuditDto>>("/api/audit?actorName="+Uri.EscapeDataString("المراقبة")+"&branchName=mai");
  Assert.Equal(match.Id,Assert.Single(list!.Items).Id);
  var export=await _client.PostAsJsonAsync("/api/audit/export",new AuditQuery{ActorName="المراقبة",BranchName="mai"});
  export.EnsureSuccessStatusCode();
  Assert.Equal(match.Id,Assert.Single((await export.Content.ReadFromJsonAsync<List<AuditDto>>())!).Id);
 }
 [Fact]
 public async Task Audit_filters_by_a_comma_list_of_entity_types_in_list_and_export()
 {
  await using var db=NewDb();
  var rate=new AuditEvent{ActorName="فئة الأسعار",EntityType="ExchangeRate",Action="Added"};
  var price=new AuditEvent{ActorName="فئة الأسعار",EntityType="BranchProductPrice",Action="Modified"};
  db.AuditEvents.AddRange(rate,price,new AuditEvent{ActorName="فئة الأسعار",EntityType="StockTransfer",Action="Added"});
  await db.SaveChangesAsync();
  Role(AppRoles.SystemAuditor,_owner);
  var list=await _client.GetFromJsonAsync<PagedResult<AuditDto>>("/api/audit?actorName="+Uri.EscapeDataString("فئة الأسعار")+"&entityType="+Uri.EscapeDataString("ExchangeRate, BranchProductPrice"));
  Assert.Equal(new[]{rate.Id,price.Id}.Order(),list!.Items.Select(x=>x.Id).Order());
  var export=await _client.PostAsJsonAsync("/api/audit/export",new AuditQuery{ActorName="فئة الأسعار",EntityType="ExchangeRate,BranchProductPrice"});
  export.EnsureSuccessStatusCode();
  Assert.Equal(2,(await export.Content.ReadFromJsonAsync<List<AuditDto>>())!.Count);
 }
 [Fact]public async Task Audit_and_outbox_roll_back_with_business_transaction(){
  await using var db=NewDb();var count=await db.AuditEvents.CountAsync();var pending=await db.NotificationOutbox.CountAsync();
  await using(var tx=await db.Database.BeginTransactionAsync()){var price=await db.BranchProductPrices.SingleAsync();price.MinimumSellingPrice=190;await db.SaveChangesAsync();Assert.True(await db.AuditEvents.CountAsync()>count);Assert.True(await db.NotificationOutbox.CountAsync()>pending);await tx.RollbackAsync();}
  db.ChangeTracker.Clear();Assert.Equal(count,await db.AuditEvents.CountAsync());Assert.Equal(pending,await db.NotificationOutbox.CountAsync());Assert.Equal(150,(await db.BranchProductPrices.SingleAsync()).MinimumSellingPrice);
 }
 [Fact]public async Task Audit_captures_before_after_and_redacts_credentials(){
  await using var db=NewDb();var user=await db.Users.SingleAsync(x=>x.Id==_owner);user.PasswordHash="DO-NOT-LOG-PASSWORD";user.SecurityStamp="DO-NOT-LOG-STAMP";user.IsActive=false;db.ChangeTracker.DetectChanges();
  var http=new DefaultHttpContext{User=new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim(ClaimTypes.NameIdentifier,_manager.ToString()),new Claim(ClaimTypes.Name,"manager")},"test"))};var audit=AuditCapture.Capture(db.Entry(user),http)!;
  Assert.Equal(_manager,audit.ActorId);Assert.Contains("PasswordChanged",audit.ChangesJson);Assert.Contains("\"before\":true",audit.ChangesJson);Assert.Contains("\"after\":false",audit.ChangesJson);Assert.DoesNotContain("DO-NOT-LOG",audit.ChangesJson);
  await db.SaveChangesAsync();Assert.All(await db.AuditEvents.Where(x=>x.EntityId==_owner.ToString()).ToListAsync(),x=>Assert.DoesNotContain("DO-NOT-LOG",x.ChangesJson));
 }
 [Fact]public async Task Audit_evidence_and_reviews_are_append_only(){
  await using var db=NewDb();var audit=await db.AuditEvents.FirstAsync();audit.Action="tampered";await Assert.ThrowsAsync<InvalidOperationException>(()=>db.SaveChangesAsync());db.ChangeTracker.Clear();
  var review=new AuditReview{AuditEventId=audit.Id,ReviewerId=_owner,Note="Reviewed"};db.AuditReviews.Add(review);await db.SaveChangesAsync();db.AuditReviews.Remove(review);await Assert.ThrowsAsync<InvalidOperationException>(()=>db.SaveChangesAsync());
 }
 [Fact]public async Task Dispatcher_is_idempotent_and_branch_scoped(){
  Guid id;await using(var db=NewDb()){var role=new IdentityRole<Guid>{Id=Guid.NewGuid(),Name=AppRoles.SystemAuditor,NormalizedName="SYSTEMAUDITOR"};db.Roles.Add(role);db.UserRoles.Add(new(){UserId=_owner,RoleId=role.Id});var e=new AuditEvent{EntityType="BranchExpense",EntityId=Guid.NewGuid().ToString(),BranchId=_branch,Action="Added"};var o=new NotificationOutbox{AuditEventId=e.Id};id=o.Id;db.AuditEvents.Add(e);db.NotificationOutbox.Add(o);await db.SaveChangesAsync();}
  await using(var db=NewDb()){await NotificationDispatcher.DispatchAsync(db,id);db.ChangeTracker.Clear();await NotificationDispatcher.DispatchAsync(db,id);}
  await using(var db=NewDb()){var e=(await db.NotificationOutbox.SingleAsync(x=>x.Id==id)).AuditEventId;var n=await db.UserNotifications.Where(x=>x.AuditEventId==e).ToListAsync();Assert.Equal(2,n.Count);Assert.Contains(n,x=>x.UserId==_owner);Assert.Contains(n,x=>x.UserId==_manager);Assert.DoesNotContain(n,x=>x.UserId==_seller||x.UserId==_otherSeller);}
 }
 [Fact]public async Task Read_all_marks_only_the_callers_unread_cards_and_never_acknowledges(){
  Guid mine,important,archived,others;await using(var db=NewDb()){
   AuditEvent E(){var e=new AuditEvent{EntityType="BranchExpense",BranchId=_branch};db.AuditEvents.Add(e);return e;}
   var a=new UserNotification{UserId=_manager,AuditEventId=E().Id,Title="Info",Severity="Information"};
   var b=new UserNotification{UserId=_manager,AuditEventId=E().Id,Title="Warn",Severity="Warning"};
   var c=new UserNotification{UserId=_manager,AuditEventId=E().Id,Title="Old",Severity="Information",ArchivedAtUtc=DateTime.UtcNow};
   var d=new UserNotification{UserId=_owner,AuditEventId=E().Id,Title="Other",Severity="Information"};
   mine=a.Id;important=b.Id;archived=c.Id;others=d.Id;db.UserNotifications.AddRange(a,b,c,d);await db.SaveChangesAsync();}
  Role(AppRoles.BranchManager,_manager);
  var res=await _client.PostAsync("/api/notifications/read-all",null);Assert.Equal(HttpStatusCode.OK,res.StatusCode);
  Assert.Equal(2,(await res.Content.ReadFromJsonAsync<NotificationReadAllResult>())!.Marked);
  Assert.Equal(0,(await _client.GetFromJsonAsync<NotificationCounts>("/api/notifications/counts"))!.Unread);
  Assert.Equal(0,(await (await _client.PostAsync("/api/notifications/read-all",null)).Content.ReadFromJsonAsync<NotificationReadAllResult>())!.Marked);
  await using(var db=NewDb()){
   Assert.NotNull((await db.UserNotifications.SingleAsync(x=>x.Id==mine)).ReadAtUtc);
   var w=await db.UserNotifications.SingleAsync(x=>x.Id==important);Assert.NotNull(w.ReadAtUtc);Assert.Null(w.AcknowledgedAtUtc);
   Assert.Null((await db.UserNotifications.SingleAsync(x=>x.Id==archived)).ReadAtUtc);
   Assert.Null((await db.UserNotifications.SingleAsync(x=>x.Id==others)).ReadAtUtc);}
 }
 [Fact]public async Task Notifications_are_private_and_reading_does_not_acknowledge(){
  Guid id;await using(var db=NewDb()){var e=new AuditEvent{EntityType="BranchExpense",BranchId=_branch};db.AuditEvents.Add(e);var n=new UserNotification{UserId=_manager,AuditEventId=e.Id,Title="Private",Severity="Warning"};id=n.Id;db.UserNotifications.Add(n);await db.SaveChangesAsync();}
  Role(AppRoles.Seller,_seller);Assert.Empty((await _client.GetFromJsonAsync<PagedResult<NotificationDto>>("/api/notifications"))!.Items);Assert.Equal(HttpStatusCode.NotFound,(await _client.PostAsync($"/api/notifications/{id}/read",null)).StatusCode);
  Role(AppRoles.BranchManager,_manager);var read=await _client.PostAsync($"/api/notifications/{id}/read",null);Assert.Equal(HttpStatusCode.OK,read.StatusCode);var dto=await read.Content.ReadFromJsonAsync<NotificationDto>();Assert.NotNull(dto!.ReadAtUtc);Assert.Null(dto.AcknowledgedAtUtc);
  Assert.Equal(HttpStatusCode.Conflict,(await _client.PostAsync($"/api/notifications/{id}/archive",null)).StatusCode);foreach(var action in new[]{"acknowledge","archive","restore"})Assert.Equal(HttpStatusCode.OK,(await _client.PostAsync($"/api/notifications/{id}/{action}",null)).StatusCode);
 }
 [Theory][InlineData(AppRoles.Stakeholder)][InlineData(AppRoles.Seller)][InlineData(AppRoles.BranchManager)][InlineData(AppRoles.FinanceManager)][InlineData(AppRoles.SystemAdmin)]
 public async Task Audit_denies_unprivileged_roles(string role){Role(role,_owner);Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync("/api/audit")).StatusCode);}
 [Fact]public async Task Owner_cannot_manage_staff_or_open_the_audit_register(){
  Role(AppRoles.Stakeholder,_owner);
  foreach(var path in new[]{"/api/users","/api/users/assignment-branches","/api/audit/delivery-health"})
      Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync(path)).StatusCode);
  Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync("/api/users",new{})).StatusCode);
  Assert.Equal(HttpStatusCode.Forbidden,(await _client.PutAsJsonAsync($"/api/users/{_seller}/operational-roles",new{roles=new[]{"SystemAuditor"}})).StatusCode);
  Role(AppRoles.SystemAdmin,_owner);
  var lookup=await _client.GetAsync("/api/users/assignment-branches");
  lookup.EnsureSuccessStatusCode();
  var json=await lookup.Content.ReadAsStringAsync();
  Assert.Contains(_otherBranch.ToString(),json);
  Assert.DoesNotContain("address",json,StringComparison.OrdinalIgnoreCase);
 }
 [Fact]public async Task Transfer_handoff_notifies_the_responsible_endpoint_not_every_manager(){
  var l=await ScopeLocations();Role(AppRoles.WarehouseOperator,_owner);
  var transfer=await CreateTransfer(l.Central,_location,1);
  await using var db=NewDb();
  var wh=new IdentityRole<Guid>{Id=Guid.NewGuid(),Name=AppRoles.WarehouseOperator,NormalizedName="WAREHOUSEOPERATOR"};
  db.Roles.Add(wh);db.UserRoles.Add(new(){RoleId=wh.Id,UserId=_owner});await db.SaveChangesAsync();
  var a=new AuditEvent{EntityType="StockTransfer",EntityId=transfer.Id.ToString(),ChangesJson="""{"Status":{"before":1,"after":2}}"""};
  var shipped=await NotificationRouting.Targets(db,a,default);
  Assert.Contains(_manager,shipped.Keys);Assert.DoesNotContain(_owner,shipped.Keys);
  a.ChangesJson="""{"Status":{"before":2,"after":5}}""";
  var returning=await NotificationRouting.Targets(db,a,default);
  Assert.Contains(_owner,returning.Keys);Assert.DoesNotContain(_manager,returning.Keys);
 }
 [Fact]public async Task Auditor_can_review_without_changing_business(){
  Role(AppRoles.SystemAuditor,_owner);var page=await _client.GetFromJsonAsync<PagedResult<AuditDto>>("/api/audit");Assert.NotEmpty(page!.Items);var id=page.Items[0].Id;
  Assert.Equal(HttpStatusCode.OK,(await _client.PostAsJsonAsync($"/api/audit/{id}/reviews",new AddAuditReview{Note="Reviewed evidence",Status="Closed"})).StatusCode);
  foreach(var url in new[]{"/api/products","/api/purchase-invoices","/api/stock-transfers","/api/users"})Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync(url,new{})).StatusCode);
  Assert.Equal(page.Items[0].Action,(await _client.GetFromJsonAsync<AuditDto>($"/api/audit/{id}"))!.Action);
 }
 [Fact]public async Task Finance_reads_reports_without_warehouse_or_identity_privileges(){
  Role(AppRoles.FinanceManager,_owner);Assert.Equal(HttpStatusCode.OK,(await _client.GetAsync("/api/finance/branches")).StatusCode);foreach(var url in new[]{"/api/products","/api/purchase-invoices","/api/stock-transfers","/api/users"})Assert.Equal(HttpStatusCode.Forbidden,(await _client.PostAsJsonAsync(url,new{})).StatusCode);
 }
 [Fact]public async Task Reports_accept_a_leap_year_and_preserve_scope(){
  var q="?fromUtc=2024-01-01T00:00:00Z&toUtc=2025-01-01T00:00:00Z";Role(AppRoles.Stakeholder,_owner);Assert.Equal(HttpStatusCode.OK,(await _client.GetAsync("/api/owner/profit-summary"+q)).StatusCode);Role(AppRoles.BranchManager,_manager);Assert.Equal(HttpStatusCode.OK,(await _client.GetAsync(Base+"/reports/profit"+q)).StatusCode);Assert.Equal(HttpStatusCode.Forbidden,(await _client.GetAsync($"/api/branches/{_otherBranch}/reports/profit"+q)).StatusCode);Assert.Equal(HttpStatusCode.BadRequest,(await _client.GetAsync(Base+"/reports/profit?fromUtc=2023-01-01T00:00:00Z&toUtc=2025-01-01T00:00:00Z")).StatusCode);
 }
}
