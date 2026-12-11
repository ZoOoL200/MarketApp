using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Authentication;

namespace MarketApp.Cashier.Core.Api;

/// <summary>Authenticated JSON client for the MarketApp API, with Arabic error messages for the register.</summary>
public sealed class CashierApiClient(Uri address, HttpMessageHandler? handler = null) : IDisposable
{
    private readonly HttpClient http = new(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(4) })
    {
        BaseAddress = address, Timeout = TimeSpan.FromSeconds(30)
    };
    private readonly SemaphoreSlim refreshing = new(1, 1);
    private AuthResponseDto? session;
    private DateTime renewAt;

    public Uri Address => http.BaseAddress!;
    public bool SignedIn => session is not null;

    public async Task LoginAsync(string userName, string password, CancellationToken ct = default)
    {
        using var response = await Send(() => http.PostAsJsonAsync("api/auth/login", new { userName, password }, ct), ct);
        SetSession(await ReadAsync<AuthResponseDto>(response, ct));
    }

    private void SetSession(AuthResponseDto token)
    {
        session = token;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        renewAt = DateTime.UtcNow.AddSeconds(Math.Max(0, token.ExpiresIn - 30));
    }

    /// <summary>
    /// A connect timeout surfaces as a cancellation; report it as "no answer" (HttpRequestException without a status)
    /// so callers fall back to offline the same way as for a refused connection.
    /// </summary>
    private static async Task<HttpResponseMessage> Send(Func<Task<HttpResponseMessage>> call, CancellationToken ct)
    {
        try { return await call(); }
        catch (OperationCanceledException e) when (!ct.IsCancellationRequested)
        {
            throw new HttpRequestException("تعذر الاتصال بالخادم", e);
        }
    }

    private async Task RefreshAsync(CancellationToken ct)
    {
        if (session is null || DateTime.UtcNow < renewAt) return;
        await refreshing.WaitAsync(ct);
        try
        {
            if (session is null || DateTime.UtcNow < renewAt) return;
            using var response = await Send(() => http.PostAsJsonAsync("api/auth/refresh", new { session.RefreshToken }, ct), ct);
            SetSession(await ReadAsync<AuthResponseDto>(response, ct));
        }
        finally { refreshing.Release(); }
    }

    /// <summary>True when the server answers at all (any status below 500) within a few seconds.</summary>
    public async Task<bool> ReachableAsync(CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(6));
        try
        {
            using var response = await http.GetAsync("api/branch-requests/policy", timeout.Token);
            return (int)response.StatusCode < 500;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return false; }
        catch (HttpRequestException) { return false; }
    }

    public async Task<T> GetAsync<T>(string path, CancellationToken ct = default)
    {
        await RefreshAsync(ct);
        using var response = await Send(() => http.GetAsync(path, ct), ct);
        return await ReadAsync<T>(response, ct);
    }

    public async Task<List<T>> PagesAsync<T>(string path, CancellationToken ct = default)
    {
        List<T> rows = [];
        for (int i = 1; ; i++)
        {
            char separator = path.Contains('?') ? '&' : '?';
            var page = await GetAsync<PagedResult<T>>($"{path}{separator}PageNumber={i}&PageSize=100", ct);
            rows.AddRange(page.Items);
            if (!page.HasNextPage) return rows;
        }
    }

    public async Task<T> PostAsync<T>(string path, object data, CancellationToken ct = default)
    {
        await RefreshAsync(ct);
        using var response = await Send(() => http.PostAsJsonAsync(path, data, ct), ct);
        return await ReadAsync<T>(response, ct);
    }

    /// <summary>Posts and returns the status too (e.g. 202 for a sale set aside for review).</summary>
    public async Task<(HttpStatusCode Status, T Body)> PostWithStatusAsync<T>(string path, object data, CancellationToken ct = default)
    {
        await RefreshAsync(ct);
        using var response = await Send(() => http.PostAsJsonAsync(path, data, ct), ct);
        return (response.StatusCode, await ReadAsync<T>(response, ct));
    }

    /// <summary>Product photo bytes (max 12 MB), or null. Never refreshes the token.</summary>
    public async Task<byte[]?> PhotoAsync(Guid productId, Guid photoId, CancellationToken ct)
    {
        using var response = await http.GetAsync($"api/products/{productId}/photos/{photoId}/content",
            HttpCompletionOption.ResponseHeadersRead, ct);
        const int limit = 12 * 1024 * 1024;
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > limit) return null;
        using var network = await response.Content.ReadAsStreamAsync(ct);
        using var stream = new MemoryStream();
        byte[] buffer = new byte[32768];
        int count;
        while ((count = await network.ReadAsync(buffer, ct)) != 0)
        {
            if (stream.Length + count > limit) return null;
            stream.Write(buffer, 0, count);
        }
        return stream.ToArray();
    }

    public async Task LogoutAsync()
    {
        try
        {
            if (session is not null) { using var _ = await http.PostAsync("api/auth/logout", null); }
        }
        catch (HttpRequestException) { }
        finally { Clear(); }
    }

    public void Clear() { session = null; http.DefaultRequestHeaders.Authorization = null; }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            string? detail = null;
            try
            {
                var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
                if (json.ValueKind == JsonValueKind.Object)
                    foreach (string name in new[] { "detail", "title" })
                        if (json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String) { detail = value.GetString(); break; }
            }
            catch (JsonException) { }
            catch (NotSupportedException) { }
            string message = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "تحقق من بيانات الدخول أو سجّل الدخول مجددًا.",
                HttpStatusCode.Forbidden => "لا يملك الحساب صلاحية هذه العملية.",
                _ => detail ?? $"تعذر تنفيذ الطلب ({(int)response.StatusCode})."
            };
            throw new HttpRequestException(message, null, response.StatusCode);
        }
        if (typeof(T) == typeof(object)) return default!;
        return await response.Content.ReadFromJsonAsync<T>(ct) ?? throw new IOException("استجابة الخادم غير مكتملة.");
    }

    public void Dispose() { http.Dispose(); refreshing.Dispose(); }
}
