using System.Security.Claims;
using MarketApp.Web.Components.Pages;
using MarketApp.Web.Services;
namespace MarketApp.Web.Tests;
public sealed partial class PortalWebTests
{
 [Theory][InlineData("FinanceManager","reports/owner-net")][InlineData("SystemAuditor","audit")]
 public void New_roles_have_portal_access_without_operations(string role,string expected){Assert.True(PortalRoles.CanEnter([role]));var user=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role,role)],"Test"));var links=PortalNavigation.For(user).Select(x=>x.Url).ToList();Assert.Contains(expected,links);Assert.Contains("notifications",links);Assert.DoesNotContain("users",links);Assert.DoesNotContain("purchase-invoices",links);Assert.DoesNotContain("stock-transfers",links);}
 [Fact]public async Task Notifications_render_empty_state(){using var stub=new ApiStub();var html=await RenderScope<Notifications>(stub,["BranchManager"]);Assert.Contains("لا توجد إشعارات",html);Assert.Single(stub.Requests);Assert.StartsWith("/api/notifications?",stub.Requests[0].Path);}
 [Fact]public async Task Audit_loads_evidence_and_health(){using var stub=new ApiStub{Respond=r=>r.RequestUri!.AbsolutePath=="/api/audit/delivery-health"?(object)new{pending=2,retrying=1,oldestPendingAtUtc=(DateTime?)null}:new{items=Array.Empty<object>(),totalCount=0,pageNumber=1,pageSize=25}};var html=await RenderScope<Audit>(stub,["SystemAuditor"]);Assert.Contains("2 قيد الانتظار",html);Assert.Equal(2,stub.Requests.Count);Assert.All(stub.Requests,x=>Assert.StartsWith("/api/audit",x.Path));}
}
