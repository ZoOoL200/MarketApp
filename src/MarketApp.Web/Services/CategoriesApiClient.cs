using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MarketApp.Web.Models.Categories;

namespace MarketApp.Web.Services;

public sealed class CategoriesApiClient(
    HttpClient httpClient,
    AuthApiClient authApi,
    WebSessionStore sessions)
{
    public async Task<IReadOnlyList<CategoryDetails>> GetAllAsync(
        string? sessionKey,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            HttpMethod.Get,
            "api/categories",
            sessionKey,
            null,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.Content
            .ReadFromJsonAsync<List<CategoryDetails>>(
                cancellationToken: cancellationToken)
            ?? throw new JsonException("Empty category response.");
    }

    public async Task SaveAsync(
        string? sessionKey,
        Guid? categoryId,
        SaveCategoryRequest body,
        CancellationToken cancellationToken = default)
    {
        var method = categoryId.HasValue
            ? HttpMethod.Put
            : HttpMethod.Post;

        var path = categoryId.HasValue
            ? $"api/categories/{categoryId.Value}"
            : "api/categories";

        using var response = await SendAsync(
            method,
            path,
            sessionKey,
            body,
            cancellationToken);

        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteAsync(
        string? sessionKey,
        Guid categoryId,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            HttpMethod.Delete,
            $"api/categories/{categoryId}",
            sessionKey,
            null,
            cancellationToken);

        response.EnsureSuccessStatusCode();
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        string? sessionKey,
        SaveCategoryRequest? body,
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