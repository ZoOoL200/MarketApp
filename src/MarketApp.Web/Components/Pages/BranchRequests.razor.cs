using MarketApp.Application.DTOs.InventoryLocations;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Web.Services;

namespace MarketApp.Web.Components.Pages;

public partial class BranchRequests
{
    private bool CanReview => HasRole("FinanceManager");
    private bool CanReportDamage => HasRole("WarehouseOperator");
    private IEnumerable<BranchRequestRow> VisibleRequests => items.Skip((currentPage - 1) * 20).Take(20);
    private void SelectProduct(Guid id) => product = id;
    private static string FormatQuantity(decimal value) => value.ToString("0.00");
    private static string StatusLabel(string status) => status switch
    {
        "Approved" => "معتمد",
        "Rejected" => "مرفوض",
        _ => "بانتظار المالية"
    };

    const string Path = "api/branch-requests";
    List<BranchRequestRow> items = [];
    List<InventoryLocationDto> sites = [];
    int hours = 24, currentPage = 1;
    bool history;
    Guid site, product;
    decimal quantity;
    string reason = "";
    SubmitBranchRequest? pending;
    static string Kind(string kind) => kind switch { "Count"=>"جرد", "Expense"=>"مصروف", _=>"تالف" };
    protected override async Task LoadAsync()
    {
        if (HasRole("FinanceManager"))
            hours = (await Api.GetAsync<RegisterPolicyDto>(SessionKey, Path+"/policy", Lifetime.Token)).Hours;
        if (HasRole("WarehouseOperator"))
            sites = (await Api.AllAsync<InventoryLocationDto>(SessionKey,"api/inventory-locations",Lifetime.Token))
                .Where(l => l.IsActive && l.BranchId == null).ToList();
        await Read();
    }
    async Task Read()
    {
        items = await Api.GetAsync<List<BranchRequestRow>>(SessionKey, $"{Path}?history={history}", Lifetime.Token);
        currentPage = Math.Clamp(currentPage,1,Math.Max(1,(items.Count+19)/20));
    }
    Task ChangePage(int value) { currentPage=value; return Task.CompletedTask; }
    Task Reload() => RunAsync(async()=>{currentPage=1; await Read();});
    Task SavePolicy() => RunAsync(async()=>{
        if (hours < 1 || hours > 24) { Error="اختر من ساعة واحدة حتى 24 ساعة."; return; }
        await Api.PostAsync<RegisterPolicyDto>(SessionKey,Path+"/policy",new RegisterPolicyDto(hours),Lifetime.Token);
        Success="حُفظت المهلة. تُطبّق مع تحديث الأسعار التالي.";
    });
    Task Review(BranchRequestRow item, bool approve) => RunAsync(async()=>{
        await Api.PostAsync<object>(SessionKey,$"{Path}/{item.Id}/review",new ReviewRequest(approve),Lifetime.Token);
        await Read();
        Success=approve?"اعتُمد الطلب.":"رُفض الطلب.";
    });
    Task Damage() => RunAsync(async()=>{
        if (site==Guid.Empty || product==Guid.Empty || quantity<=0 || reason.Trim().Length<3)
        { Error="اختر المخزن والمنتج وأدخل الكمية والسبب."; return; }
        pending ??= new(Guid.NewGuid(),"Damage",null,site,product,quantity,reason);
        try { await Api.PostAsync<object>(SessionKey,Path,pending,Lifetime.Token); }
        catch (PortalApiException ex) when ((int)ex.StatusCode<500) {pending=null;throw;}
        pending=null; quantity=0; reason=""; await Read(); Success="أُرسل التالف إلى المالية.";
    });
}
