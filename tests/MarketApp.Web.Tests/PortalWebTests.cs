using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using MarketApp.Web.Components.Pages;
using MarketApp.Web.Components.Shared;
using MarketApp.Web.Models.Authentication;
using MarketApp.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.HtmlRendering.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MarketApp.Web.Tests;

public sealed partial class PortalWebTests
{
    [Theory]
    [InlineData(typeof(Pricing))]
    [InlineData(typeof(ReportsHub))]
    [InlineData(typeof(Sales))]
    [InlineData(typeof(CreateSale))]
    [InlineData(typeof(StockMovements))]
    [InlineData(typeof(StockAdjustments))]
    [InlineData(typeof(Accounting))]
    [InlineData(typeof(ExpenseWorkspace))]
    [InlineData(typeof(UserWorkspace))]
    public async Task Screens_render_empty_data_without_errors(Type component)
    {
        using var handler = new ApiStub();
        using var services = Services(handler);
        await using var renderer = new ComponentRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = renderer.BeginRenderingComponent(component, ParameterView.Empty);
            await output.QuiescenceTask;
            return WebUtility.HtmlDecode(output.ToHtmlString());
        });
        Assert.DoesNotContain("تعذر", html);
        Assert.DoesNotContain("Session expired", html);
        Assert.Contains("<", html);
        Assert.All(handler.Requests, request => Assert.Equal("Bearer qa-token", request.Authorization));
    }

    [Fact]
    public async Task Lost_write_response_is_not_automatically_retried()
    {
        using var handler = new ApiStub { FailWrites = true };
        using var services = Services(handler);
        var key = await SessionKey(services);
        await Assert.ThrowsAsync<HttpRequestException>(() => services.GetRequiredService<PortalApiClient>().PostAsync<object>(key, "api/branches/branch/sales", new { clientSaleId = Guid.NewGuid() }));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Unauthorized_api_response_invalidates_web_session()
    {
        using var handler = new ApiStub { Unauthorized = true };
        using var services = Services(handler);
        var key = await SessionKey(services);
        await Assert.ThrowsAsync<HttpRequestException>(() => services.GetRequiredService<PortalApiClient>().GetAsync<object>(key, "api/auth/profile"));
        Assert.False(services.GetRequiredService<WebSessionStore>().IsActive(key));
    }

    [Fact]
    public void Navigation_separates_administrator_seller_and_operational_roles()
    {
        static ClaimsPrincipal User(params string[] roles) => new(new ClaimsIdentity(roles.Select(r => new Claim(ClaimTypes.Role, r)), "Test"));
        Assert.Empty(PortalNavigation.For(User("Seller")));
        Assert.Equal(new[] { "branches", "users", "notifications", "account" }, PortalNavigation.For(User("SystemAdmin")).Select(x => x.Url));
        var combined = PortalNavigation.For(User("PurchasingManager", "WarehouseOperator")).Select(x => x.Url).ToArray();
        Assert.Contains("purchase-invoices", combined);
        Assert.Contains("stock-transfers", combined);
        Assert.DoesNotContain("reports", combined);
    }

    private static async Task<string> SessionKey(IServiceProvider services) =>
        (await services.GetRequiredService<AuthenticationStateProvider>().GetAuthenticationStateAsync()).User.FindFirst(WebSessionStore.ClaimType)!.Value;

    private static ServiceProvider Services(ApiStub handler, string[]? roles = null)
    {
        roles ??= ["Stakeholder", "BranchManager"];
        var collection = new ServiceCollection();
        collection.AddLogging();
        collection.AddSingleton<Microsoft.JSInterop.IJSRuntime, TestJs>();
        collection.AddScoped<InboxChanges>();
        collection.AddMemoryCache();
        collection.AddAuthorizationCore();
        collection.AddCascadingAuthenticationState();
        collection.AddSingleton<WebSessionStore>();
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test/") };
        collection.AddSingleton(new AuthApiClient(http));
        collection.AddSingleton<PortalApiClient>(p => new(http, p.GetRequiredService<AuthApiClient>(), p.GetRequiredService<WebSessionStore>()));
        collection.AddSingleton<NavigationManager>(new TestNavigation());
        collection.AddSingleton<AuthenticationStateProvider>(p =>
        {
            var userId = Guid.NewGuid();
            var key = p.GetRequiredService<WebSessionStore>().Create(
                new LoginResponse("Bearer", "qa-token", 1800, "qa-refresh", DateTime.UtcNow.AddHours(2)),
                new CurrentUserResponse(userId, "qa", Guid.NewGuid(), roles), DateTimeOffset.UtcNow);
            return new TestAuthentication(new ClaimsPrincipal(new ClaimsIdentity([
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(WebSessionStore.ClaimType, key),
                ..roles.Select(r=>new Claim(ClaimTypes.Role,r))], "Test")));
        });
        return collection.BuildServiceProvider();
    }

    // Tests component rendering only, not browser layout or SignalR interaction.
    private sealed class ComponentRenderer(IServiceProvider services, ILoggerFactory logger) : StaticHtmlRenderer(services, logger)
    {
        protected override IComponent ResolveComponentForRenderMode(Type componentType, int? parentComponentId, IComponentActivator activator, IComponentRenderMode renderMode)
            => activator.CreateInstance(componentType);
    }
    private sealed class TestAuthentication(ClaimsPrincipal user) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(user));
    }
    private sealed class TestJs : Microsoft.JSInterop.IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier,object?[]? args)=>ValueTask.FromResult(default(TValue)!);
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier,CancellationToken ct,object?[]? args)=>ValueTask.FromResult(default(TValue)!);
    }
    private sealed class TestNavigation : NavigationManager
    {
        public TestNavigation() => Initialize("https://web.test/", "https://web.test/");
        protected override void NavigateToCore(string uri, bool forceLoad) => Uri = ToAbsoluteUri(uri).ToString();
    }
    private sealed class ApiStub : HttpMessageHandler
    {
        public Func<HttpRequestMessage,object>? Respond {get;init;}
        public bool FailWrites { get; init; }
        public bool Unauthorized { get; init; }
        public List<(string Path, string? Authorization)> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.PathAndQuery, request.Headers.Authorization?.ToString()));
            if (FailWrites && request.Method != HttpMethod.Get) throw new HttpRequestException("Simulated lost response");
            if (Unauthorized) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(Respond?.Invoke(request) ?? new { items = Array.Empty<object>(), totalCount = 0, pageNumber = 1, pageSize = 25 })
            });
        }
    }
}
