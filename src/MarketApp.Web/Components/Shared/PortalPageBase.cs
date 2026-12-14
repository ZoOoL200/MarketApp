using System.Net;
using System.Security.Claims;
using System.Text.Json;
using MarketApp.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
namespace MarketApp.Web.Components.Shared;
public abstract class PortalPageBase:ComponentBase,IDisposable
{
    [Inject]protected PortalApiClient Api{get;set;}=null!;
    [Inject]protected AuthenticationStateProvider Authentication{get;set;}=null!;
    [Inject]protected NavigationManager Navigation{get;set;}=null!;
    protected ClaimsPrincipal User{get;private set;}=new();
    protected string? SessionKey{get;private set;}
    protected bool Busy{get;private set;}
    protected string? Error{get;set;}
    protected string? Success{get;set;}
    protected CancellationTokenSource Lifetime{get;}=new();
    protected override async Task OnInitializedAsync(){User=(await Authentication.GetAuthenticationStateAsync()).User;SessionKey=User.FindFirst(WebSessionStore.ClaimType)?.Value;await RunAsync(LoadAsync);}
    protected virtual Task LoadAsync()=>Task.CompletedTask;
    protected bool HasRole(string role)=>User.IsInRole(role);
    private readonly LiveSearch liveSearch = new();

    protected Task ScheduleSearch(Func<Task> search) =>
        liveSearch.QueueAsync(search, () => Busy, Lifetime.Token);

    protected Task SearchNow(Func<Task> search)
    {
        if (Busy) return Task.CompletedTask;
        liveSearch.Cancel();
        return search();
    }

    protected void CancelSearch() => liveSearch.Cancel();

    protected async Task RunAsync(Func<Task> work)
    {
        if(Busy)return;Busy=true;Error=null;Success=null;
        try{await work();}
        catch(HttpRequestException ex) when(ex.StatusCode==HttpStatusCode.Unauthorized){Navigation.NavigateTo("/account/login",forceLoad:true);}
        catch(PortalApiException ex){Error=ex.Message;}
        catch(OperationCanceledException) when(Lifetime.IsCancellationRequested){}
        catch(Exception ex) when(ex is HttpRequestException or OperationCanceledException or JsonException){Error="تعذر تأكيد نتيجة الطلب. حدّث السجل قبل تكرار عملية مالية؛ فقد تكون نُفذت.";}
        finally{Busy=false;}
    }
    private readonly Dictionary<Guid,string> _productNames=[];
    protected string ProductName(Guid id)=>_productNames.GetValueOrDefault(id,"اسم المنتج غير متاح");
    protected async Task ReadProductNames(IEnumerable<Guid> ids)
    {
        foreach(var id in ids.Distinct().Where(id=>!_productNames.ContainsKey(id)))
        {
            try{var p=await Api.GetAsync<MarketApp.Application.DTOs.Products.ProductDto>(SessionKey,$"api/products/{id}",Lifetime.Token);_productNames[id]=p.Name;}
            catch(PortalApiException ex)when(ex.StatusCode==HttpStatusCode.NotFound){_productNames[id]="منتج غير متاح";}
        }
    }
    protected static string Amount(decimal? n)=>n?.ToString("N2")??"غير متاح";
    protected static string Date(DateTime d)=>DateTime.SpecifyKind(d,DateTimeKind.Utc).ToString("yyyy-MM-dd HH:mm")+" UTC";
    protected virtual void OnDisposing(){}
    public void Dispose(){OnDisposing();Lifetime.Cancel();Lifetime.Dispose();GC.SuppressFinalize(this);}
}
