using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MarketApp.Web.Models.Suppliers;

namespace MarketApp.Web.Services;

public sealed class SuppliersApiClient(
    HttpClient httpClient,
    AuthApiClient authApi,
    WebSessionStore sessions)
{
    public async Task<SupplierPage> GetPageAsync(
    string? sessionKey,
    int pageNumber,
    int pageSize,
    bool? isActive,
    string? search,
    CancellationToken cancellationToken = default)
    {
        var path =
            $"api/suppliers?PageNumber={pageNumber}&PageSize={pageSize}";

        if (isActive.HasValue)
        {
            path += isActive.Value
                ? "&IsActive=true"
                : "&IsActive=false";
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            path += $"&Search={Uri.EscapeDataString(search.Trim())}";
        }

        using var response = await SendAsync(
            HttpMethod.Get,
            path,
            sessionKey,
            null,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<SupplierPage>(
            cancellationToken: cancellationToken)
            ?? throw new JsonException("Empty supplier response.");
    }

    public async Task SaveAsync(
        string? sessionKey,
        Guid? supplierId,
        SaveSupplierRequest body,
        CancellationToken cancellationToken = default)
    {
        var method = supplierId.HasValue
            ? HttpMethod.Put
            : HttpMethod.Post;

        var path = supplierId.HasValue
            ? $"api/suppliers/{supplierId.Value}"
            : "api/suppliers";

        using var response = await SendAsync(
            method,
            path,
            sessionKey,
            body,
            cancellationToken);

        response.EnsureSuccessStatusCode();
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        string? sessionKey,
        SaveSupplierRequest? body,
        CancellationToken cancellationToken)
    {
        var token = await sessions.GetAccessTokenAsync(
            sessionKey,
            authApi,
            cancellationToken);

        if (string.IsNullOrWhiteSpace(token))
        {
            throw new HttpRequestException(
                "Authentication required.",
                null,
                HttpStatusCode.Unauthorized);
        }

        using var request = new HttpRequestMessage(method, path);

        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        var response = await httpClient.SendAsync(
            request,
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            response.Dispose();

            await sessions.RemoveAsync(sessionKey);

            throw new HttpRequestException(
                "Session expired.",
                null,
                HttpStatusCode.Unauthorized);
        }

        return response;
    }
}