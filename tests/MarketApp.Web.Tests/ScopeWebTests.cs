using System.Net;
using MarketApp.Web.Components.Purchases;
using MarketApp.Web.Components.Shared;
using MarketApp.Web.Components.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
namespace MarketApp.Web.Tests;
public sealed partial class PortalWebTests
{
    private static async Task<string> RenderScope<T>(ApiStub stub,string[] roles,Dictionary<string,object?>? parameters=null,string? uri=null) where T:IComponent
    {
        using var services=Services(stub,roles);
        if(uri is not null)services.GetRequiredService<NavigationManager>().NavigateTo(uri);await using var renderer=new ComponentRenderer(services,services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async()=>{var output=renderer.BeginRenderingComponent(typeof(T),parameters is null?ParameterView.Empty:ParameterView.FromDictionary(parameters));await output.QuiescenceTask;return WebUtility.HtmlDecode(output.ToHtmlString());});
    }
    [Theory]
    [InlineData("PurchasingManager","Draft",true,false,false)]
    [InlineData("PurchasingManager","Posted",false,false,false)]
    [InlineData("WarehouseOperator","Posted",false,true,true)]
    [InlineData("Stakeholder","Posted",false,false,true)]
    public async Task Purchase_screen_separates_post_receive_and_stock_access(string role,string status,bool post,bool receive,bool stock)
    {
        var id=Guid.NewGuid();using var stub=new ApiStub{Respond=_=>new{id,number="PUR-TEST",financeApproved=true,supplierId=Guid.NewGuid(),inventoryLocationId=Guid.NewGuid(),invoiceDate="2026-11-04",status,createdAtUtc=DateTime.UtcNow,totalAmount=0,lines=Array.Empty<object>()}};
        var html=await RenderScope<PurchaseInvoiceDetails>(stub,[role],new(){{"InvoiceId",id}});Assert.Equal(post,html.Contains("ترحيل إلى مسؤول المخزن"));Assert.Equal(receive,html.Contains("تأكيد الاستلام وإضافة المخزون"));Assert.Equal(stock,html.Contains("عرض الرصيد الحالي"));Assert.DoesNotContain(stub.Requests,r=>r.Path.StartsWith("/api/stock"));Assert.DoesNotContain("تعذر",html);
    }
    [Fact]
    public async Task Manager_name_shows_only_assigned_branch_names()
    {
        var own=Guid.NewGuid();var other=Guid.NewGuid();using var stub=new ApiStub{Respond=r=>r.RequestUri!.AbsolutePath=="/api/auth/profile"?new{id=Guid.NewGuid(),userName="manager",fullName="مدير",email="manager@example.test",isActive=true,emailConfirmed=true,createdAtUtc=DateTime.UtcNow,roles=new[]{"BranchManager","Stakeholder"},branchIds=new[]{own}}:new{items=new[]{new{id=own,name="الخرطوم",code="B1",isActive=true},new{id=other,name="فرع آخر",code="B2",isActive=true}},totalCount=2,pageNumber=1,pageSize=100}};
        var html=await RenderScope<ManagerBranchLabel>(stub,["BranchManager"]);Assert.Contains("فرع الخرطوم",html);Assert.DoesNotContain("فرع آخر",html);
    }
    [Fact]
    public async Task Movement_table_shows_before_delta_after_and_unknown_legacy_values()
    {
        using var stub=new ApiStub{Respond=r=>r.RequestUri!.AbsolutePath=="/api/stock/movements"?new{items=new[]{new{id=Guid.NewGuid(),productId=Guid.NewGuid(),productName="منتج",productSku="P",inventoryLocationId=Guid.NewGuid(),inventoryLocationName="المركزي",movementType="PurchaseReceipt",quantityBefore=(decimal?)3,quantityChange=4,quantityAfter=(decimal?)7,occurredAtUtc=DateTime.UtcNow},new{id=Guid.NewGuid(),productId=Guid.NewGuid(),productName="قديم",productSku="P2",inventoryLocationId=Guid.NewGuid(),inventoryLocationName="المركزي",movementType="PurchaseReceipt",quantityBefore=(decimal?)null,quantityChange=2,quantityAfter=(decimal?)null,occurredAtUtc=DateTime.UtcNow}},totalCount=2,pageNumber=1,pageSize=25}:new{items=Array.Empty<object>(),totalCount=0,pageNumber=1,pageSize=100}};
        var html = await RenderScope<StockMovements>(stub, ["WarehouseOperator"]);
        Assert.Contains("الكمية قبل العملية", html);
        Assert.Contains("تغير الكمية", html);
        Assert.Contains("الكمية بعد العملية", html);
        Assert.Contains("غير مسجل", html);
        Assert.Contains($"<td>{3m:F2}</td>", html);
        Assert.Contains($"<td dir=\"ltr\">{4m:F2}</td>", html);
        Assert.Contains($"<td>{7m:F2}</td>", html);
    }
}
