using MarketApp.Web.Components;
using MarketApp.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;

var builder = WebApplication.CreateBuilder(args);
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    foreach (var address in builder.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [])
    {
        if (!IPAddress.TryParse(address, out var proxy))
            throw new InvalidOperationException("ReverseProxy:KnownProxies must contain IP addresses.");
        options.KnownProxies.Add(proxy);
    }
});

builder.Services
    .AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddRazorPages();
builder.Services.AddCascadingAuthenticationState();

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<WebSessionStore>();

builder.Services
    .AddAuthentication(
        CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "__Host-MarketApp.Web";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.Path = "/";

        options.LoginPath = "/account/login";
        options.AccessDeniedPath = "/access-denied";

        options.ExpireTimeSpan = TimeSpan.FromDays(7);
        options.SlidingExpiration = false;

        options.Events = new CookieAuthenticationEvents
        {
            OnValidatePrincipal = async context =>
            {
                var sessions = context.HttpContext.RequestServices
                    .GetRequiredService<WebSessionStore>();

                var key = context.Principal?
                    .FindFirst(WebSessionStore.ClaimType)?.Value;

                if (!sessions.IsActive(key))
                {
                    context.RejectPrincipal();

                    await context.HttpContext.SignOutAsync(
                        CookieAuthenticationDefaults
                            .AuthenticationScheme);
                }
            }
        };
    });

builder.Services.AddAuthorization();

var apiBaseUrl = builder.Configuration["MarketApi:BaseUrl"];

if (!Uri.TryCreate(
        apiBaseUrl,
        UriKind.Absolute,
        out var apiUri)
    || apiUri.Scheme != Uri.UriSchemeHttps
    || !string.IsNullOrEmpty(apiUri.UserInfo)
    || !string.IsNullOrEmpty(apiUri.Query)
    || !string.IsNullOrEmpty(apiUri.Fragment)
    || !apiUri.AbsoluteUri.EndsWith('/'))
{
    throw new InvalidOperationException(
        "MarketApi:BaseUrl must be an HTTPS URL ending with '/'.");
}

builder.Services
    .AddHttpClient<AuthApiClient>(client =>
    {
        client.BaseAddress = apiUri;
        client.Timeout = TimeSpan.FromSeconds(90);
    })
    .RedactLoggedHeaders(new[] { "Authorization" });

builder.Services
    .AddHttpClient<ProductsApiClient>(client =>
    {
        client.BaseAddress = apiUri;
        client.Timeout = TimeSpan.FromSeconds(90);
        client.MaxResponseContentBufferSize = 4 * 1024 * 1024;
    })
    .RedactLoggedHeaders(new[] { "Authorization" });

builder.Services
    .AddHttpClient<ProductPhotosApiClient>(client =>
    {
        client.BaseAddress = apiUri;
        client.Timeout = TimeSpan.FromMinutes(3);
        client.MaxResponseContentBufferSize = 4 * 1024 * 1024;
    })
    .RedactLoggedHeaders(new[] { "Authorization" });

builder.Services
    .AddHttpClient<CategoriesApiClient>(client =>
    {
        client.BaseAddress = apiUri;
        client.Timeout = TimeSpan.FromSeconds(90);
        client.MaxResponseContentBufferSize = 4 * 1024 * 1024;
    })
    .RedactLoggedHeaders(new[] { "Authorization" });

builder.Services
    .AddHttpClient<SuppliersApiClient>(client =>
    {
        client.BaseAddress = apiUri;
        client.Timeout = TimeSpan.FromSeconds(90);
        client.MaxResponseContentBufferSize = 4 * 1024 * 1024;
    })
    .RedactLoggedHeaders(new[] { "Authorization" });

builder.Services
    .AddHttpClient<BranchesApiClient>(client =>
    {
        client.BaseAddress = apiUri;
        client.Timeout = TimeSpan.FromSeconds(90);
        client.MaxResponseContentBufferSize = 4 * 1024 * 1024;
    })
    .RedactLoggedHeaders(new[] { "Authorization" });

builder.Services
    .AddHttpClient<InventoryLocationsApiClient>(client =>
    {
        client.BaseAddress = apiUri;
        client.Timeout = TimeSpan.FromSeconds(90);
        client.MaxResponseContentBufferSize = 4 * 1024 * 1024;
    })
    .RedactLoggedHeaders(new[] { "Authorization" });

builder.Services
    .AddHttpClient<PurchaseInvoicesApiClient>(client =>
    {
        client.BaseAddress = apiUri;
        client.Timeout = TimeSpan.FromSeconds(90);
        client.MaxResponseContentBufferSize = 4 * 1024 * 1024;
    })
    .RedactLoggedHeaders(new[] { "Authorization" });

builder.Services
    .AddHttpClient<StockApiClient>(client =>
    {
        client.BaseAddress = apiUri;
        client.Timeout = TimeSpan.FromSeconds(90);
        client.MaxResponseContentBufferSize = 4 * 1024 * 1024;
    })
    .RedactLoggedHeaders(new[] { "Authorization" });

builder.Services
    .AddHttpClient<StockTransfersApiClient>(client =>
    {
        client.BaseAddress = apiUri;
        client.Timeout = TimeSpan.FromSeconds(90);
        client.MaxResponseContentBufferSize = 4 * 1024 * 1024;
    })
    .RedactLoggedHeaders(new[] { "Authorization" });

builder.Services.AddScoped<InboxChanges>();
builder.Services.AddHttpClient<PortalApiClient>(client=>{client.BaseAddress=apiUri;client.Timeout=TimeSpan.FromSeconds(90);client.MaxResponseContentBufferSize=4*1024*1024;}).RedactLoggedHeaders(new[]{"Authorization"});
var app = builder.Build();
app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler(
        "/Error",
        createScopeForErrors: true);

    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRouting();

app.UseAuthentication();
app.Use(async (ctx,next)=>{ctx.User=MarketApp.Application.Common.Security.OwnerAccess.Effective(ctx.User);await next();});
app.UseAuthorization();

app.UseAntiforgery();

app.MapGet("/health/live", () => Results.Ok(new { status = "Healthy" })).AllowAnonymous();
app.MapStaticAssets();
app.MapRazorPages();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();