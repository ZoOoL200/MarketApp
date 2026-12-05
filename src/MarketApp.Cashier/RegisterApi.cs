using System.IO;
using System.Windows.Media.Imaging;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Authentication;

namespace MarketApp.Cashier;

internal sealed class RegisterApi(RegisterServer server, HttpMessageHandler? handler = null) : IDisposable
{
    public RegisterServer Server { get; } = server;
    private readonly HttpClient http = new(handler ?? new HttpClientHandler { AllowAutoRedirect = false })
    {
        BaseAddress = server.Address, Timeout = TimeSpan.FromSeconds(30)
    };
    private AuthResponseDto? session;
    private DateTime renewAt;

    public async Task LoginAsync(string userName, string password)
    {
        using var response = await http.PostAsJsonAsync("api/auth/login", new { userName, password });
        SetSession(await ReadAsync<AuthResponseDto>(response));
    }

    private void SetSession(AuthResponseDto token)
    {
        session = token;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        renewAt = DateTime.UtcNow.AddSeconds(Math.Max(0, token.ExpiresIn - 30));
    }

    private async Task RefreshAsync()
    {
        if (session is not null && DateTime.UtcNow >= renewAt)
        {
            using var response = await http.PostAsJsonAsync("api/auth/refresh", new { session.RefreshToken });
            SetSession(await ReadAsync<AuthResponseDto>(response));
        }
    }

    public async Task<bool> ReachableAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        try
        {
            using var response = await http.GetAsync("api/branch-requests/policy", timeout.Token);
            return (int)response.StatusCode < 500;
        }
        catch (OperationCanceledException) { return false; }
        catch (HttpRequestException) { return false; }
    }

    public async Task<T> GetAsync<T>(string path)
    {
        await RefreshAsync();
        using var response = await http.GetAsync(path);
        return await ReadAsync<T>(response);
    }

    public async Task<BitmapSource?> ThumbnailAsync(Guid productId, Guid photoId, CancellationToken ct)
    {
        // Use the authenticated API. Photos are optional and never initiate concurrent token refreshes.
        using var response = await http.GetAsync($"api/products/{productId}/photos/{photoId}/content",
            HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode) return null;
        const int limit = 12 * 1024 * 1024;
        if (response.Content.Headers.ContentLength > limit) return null;
        using var network = await response.Content.ReadAsStreamAsync(ct);
        using var stream = new MemoryStream();
        byte[] buffer = new byte[32768];
        int count;
        while ((count = await network.ReadAsync(buffer.AsMemory(), ct)) != 0)
        {
            if (stream.Length + count > limit) return null;
            stream.Write(buffer, 0, count);
        }
        stream.Position = 0;
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.DecodePixelWidth = 200;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    public async Task<List<T>> PagesAsync<T>(string path)
    {
        List<T> rows = [];
        for (int i = 1; ; i++)
        {
            var separator = path.Contains('?') ? '&' : '?';
            var page = await GetAsync<PagedResult<T>>($"{path}{separator}PageNumber={i}&PageSize=100");
            rows.AddRange(page.Items);
            if (!page.HasNextPage) return rows;
        }
    }

    public async Task<T> PostAsync<T>(string path, object data)
    {
        await RefreshAsync();
        using var response = await http.PostAsJsonAsync(path, data);
        return await ReadAsync<T>(response);
    }

    public async Task LogoutAsync()
    {
        try
        {
            if (session is not null)
            {
                using var response = await http.PostAsync("api/auth/logout", null);
            }
        }
        finally { Clear(); }
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            string? detail = null;
            try
            {
                var json = await response.Content.ReadFromJsonAsync<JsonElement>();
                if (json.ValueKind == JsonValueKind.Object && json.TryGetProperty("detail", out var value))
                    detail = value.ToString();
            }
            catch (JsonException) { }
            string message = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "تحقق من بيانات الدخول أو سجّل الدخول مجددًا.",
                HttpStatusCode.Forbidden => "لا يملك الحساب صلاحية هذه العملية.",
                _ => detail ?? $"تعذر تنفيذ الطلب ({(int)response.StatusCode})."
            };
            throw new HttpRequestException(message, null, response.StatusCode);
        }
        return await response.Content.ReadFromJsonAsync<T>() ?? throw new IOException("استجابة الخادم غير مكتملة.");
    }

    public void Clear() { session = null; http.DefaultRequestHeaders.Authorization = null; }
    public void Dispose() => http.Dispose();
}
