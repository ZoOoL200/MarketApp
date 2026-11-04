using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MarketApp.Application.Common;
namespace MarketApp.Web.Services;
public sealed class PortalApiClient(HttpClient http,AuthApiClient auth,WebSessionStore sessions)
{
    public async Task<T> GetAsync<T>(string? key,string path,CancellationToken ct=default)=>(await SendAsync<T>(key,HttpMethod.Get,path,null,ct))!;
    public Task<T?> PostAsync<T>(string? key,string path,object? body,CancellationToken ct=default)=>SendAsync<T>(key,HttpMethod.Post,path,body,ct);
    public Task<T?> PutAsync<T>(string? key,string path,object body,CancellationToken ct=default)=>SendAsync<T>(key,HttpMethod.Put,path,body,ct);
    public async Task<List<T>> AllAsync<T>(string? key,string path,CancellationToken ct=default)
    {
        var items=new List<T>();
        for(var n=1;n<=1000;n++){var page=await GetAsync<PagedResult<T>>(key,$"{path}{(path.Contains('?')?'&':'?')}PageNumber={n}&PageSize=100",ct);items.AddRange(page.Items);if(!page.HasNextPage)return items;}
        throw new PortalApiException("القائمة كبيرة جداً. استخدم البحث.",HttpStatusCode.BadRequest);
    }
    private async Task<T?> SendAsync<T>(string? key,HttpMethod method,string path,object? body,CancellationToken ct)
    {
        var token=await sessions.GetAccessTokenAsync(key,auth,ct);
        if(string.IsNullOrEmpty(token))throw new HttpRequestException("Session expired",null,HttpStatusCode.Unauthorized);
        using var request=new HttpRequestMessage(method,path);request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
        if(body is not null)request.Content=JsonContent.Create(body);
        using var response=await http.SendAsync(request,ct);
        if(response.StatusCode==HttpStatusCode.Unauthorized){await sessions.RemoveAsync(key);throw new HttpRequestException("Session expired",null,response.StatusCode);}
        if(!response.IsSuccessStatusCode)
        {
            var message=response.StatusCode switch{HttpStatusCode.Forbidden=>"ليس لديك صلاحية تنفيذ هذه العملية.",HttpStatusCode.NotFound=>"السجل غير موجود أو غير متاح لهذا الحساب.",HttpStatusCode.Conflict=>"تعارضت العملية مع البيانات الحالية. حدّث السجل وراجع القيم.",HttpStatusCode.TooManyRequests=>"طلبات كثيرة. انتظر قليلاً ثم حاول مرة أخرى.",_=>"تعذر إتمام الطلب. راجع البيانات وحاول مرة أخرى."};
            if(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict)
            {
                try{var problem=await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken:ct);
                if(problem.TryGetProperty("detail",out var d)&&d.ValueKind==JsonValueKind.String)message+=" "+d.GetString();
                if(problem.TryGetProperty("errors",out var errors))foreach(var field in errors.EnumerateObject())foreach(var error in field.Value.EnumerateArray())message+=" "+error.GetString();}catch(JsonException){}
            }
            throw new PortalApiException(message,response.StatusCode);
        }
        if(response.StatusCode==HttpStatusCode.NoContent)return default;
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken:ct);
    }
}
public sealed class PortalApiException(string message,HttpStatusCode statusCode):Exception(message){public HttpStatusCode StatusCode{get;}=statusCode;}
