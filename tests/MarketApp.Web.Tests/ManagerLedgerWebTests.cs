using MarketApp.Web.Components.Pages;
namespace MarketApp.Web.Tests;
public sealed partial class PortalWebTests
{
    [Theory][InlineData("BranchManager",false)][InlineData("FinanceManager",true)]
    public async Task Ledger_shows_balance_but_only_finance_and_owner_can_manage(string role,bool canManage)
    {
        var branch=Guid.NewGuid();var manager=Guid.NewGuid();
        using var stub=new ApiStub{Respond=r=>r.RequestUri!.AbsolutePath switch
        {
            "/api/manager-ledger/branches"=>new[]{new{id=branch,name="فرع الخرطوم"}},
            var p when p.EndsWith("/managers")=>new[]{new{id=manager,name="مدير الفرع"}},
            var p when p.EndsWith("/entries")=>new{items=Array.Empty<object>(),totalCount=0,pageNumber=1,pageSize=25},
            _=>new{branchId=branch,managerUserId=manager,startUtc=DateTime.UtcNow.Date.AddDays(-30),throughUtc=DateTime.UtcNow.Date,version=2,cumulativeNetSdg=180000m,entitlementSdg=60000m,paidSdg=20000m,availableSdg=40000m,lossCarrySdg=0m}
        }};
        var html=await RenderScope<ManagerLedger>(stub,[role]);
        Assert.Contains("40,000.00",html);Assert.DoesNotContain("40,000.000",html);Assert.Contains("60,000.00",html);Assert.DoesNotContain("60,000.000",html);
        Assert.Equal(canManage,html.Contains("معاينة الحساب"));Assert.Equal(canManage,html.Contains("تسجيل استلام المدير"));
        Assert.DoesNotContain("تعذر",html);
        Assert.All(stub.Requests,x=>Assert.StartsWith("/api/manager-ledger",x.Path));
    }
}
