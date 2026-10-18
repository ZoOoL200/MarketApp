using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MarketApp.Web.Models.Branches;

namespace MarketApp.Web.Services;

public sealed class BranchesApiClient(
    HttpClient httpClient,
    AuthApiClient authApi,
    WebSessionStore sessions)
{
    public async Task<BranchPage> GetPageAsync(
    string? sessionKey,
    int pageNumber,
    int pageSize,
    bool? isActive,
    string? search,
    CancellationToken cancellationToken = default)
    {
        var path =
            $"api/branches?PageNumber={pageNumber}&PageSize={pageSize}";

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

        return await response.Content.ReadFromJsonAsync<BranchPage>(
            cancellationToken: cancellationToken)
            ?? throw new JsonException("Empty branch response.");
    }

    public async Task SaveAsync(
        string? sessionKey,
        Guid? branchId,
        SaveBranchRequest body,
        CancellationToken cancellationToken = default)
    {
        var method = branchId.HasValue
            ? HttpMethod.Put
            : HttpMethod.Post;

        var path = branchId.HasValue
            ? $"api/branches/{branchId.Value}"
            : "api/branches";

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
        SaveBranchRequest? body,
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