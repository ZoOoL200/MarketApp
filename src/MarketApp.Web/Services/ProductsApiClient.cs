using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MarketApp.Web.Models.Products;

namespace MarketApp.Web.Services;

public sealed class ProductsApiClient(
    HttpClient httpClient,
    AuthApiClient authApi,
    WebSessionStore sessions)
{
    public async Task<ProductPage> GetPageAsync(
        string? sessionKey,
        int pageNumber,
        int pageSize,
        bool? isActive,
        string? search,
        CancellationToken cancellationToken = default)
    {
        var path =
            $"api/products?PageNumber={pageNumber}&PageSize={pageSize}";

        if (isActive.HasValue)
        {
            path += isActive.Value
                ? "&IsActive=true"
                : "&IsActive=false";
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            path += "&Search=" + Uri.EscapeDataString(search.Trim());
        }

        using var response = await SendAsync(
            path,
            sessionKey,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<ProductPage>(
            cancellationToken: cancellationToken)
            ?? throw new HttpRequestException(
                "The products response was empty.");
    }

    public async Task<ProductItem?> GetByIdAsync(
        string? sessionKey,
        Guid productId,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            $"api/products/{productId}",
            sessionKey,
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<ProductItem>(
            cancellationToken: cancellationToken)
            ?? throw new HttpRequestException(
                "The product response was empty.");
    }

    public async Task<IReadOnlyList<CategoryItem>> GetCategoriesAsync(
        string? sessionKey,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            "api/categories",
            sessionKey,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.Content
            .ReadFromJsonAsync<List<CategoryItem>>(
                cancellationToken: cancellationToken)
            ?? throw new HttpRequestException(
                "The categories response was empty.");
    }

    public async Task<ProductItem> SaveAsync(
        string? sessionKey,
        Guid? productId,
        SaveProductRequest request,
        CancellationToken cancellationToken = default)
    {
        var path = productId.HasValue
            ? $"api/products/{productId.Value}"
            : "api/products";

        var method = productId.HasValue
            ? HttpMethod.Put
            : HttpMethod.Post;

        using var response = await SendAsync(
            path,
            sessionKey,
            cancellationToken,
            method,
            request);

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<ProductItem>(
            cancellationToken: cancellationToken)
            ?? throw new HttpRequestException(
                "The save response was empty.");
    }

    public async Task<ProductImageContent?> GetPhotoAsync(
        string? sessionKey,
        Guid productId,
        Guid photoId,
        CancellationToken cancellationToken = default)
    {
        var path =
            $"api/products/{productId}/photos/{photoId}/content";

        using var response = await SendAsync(
            path,
            sessionKey,
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        var contentType = response.Content.Headers.ContentType?
            .MediaType?
            .ToLowerInvariant();

        if (contentType is not (
            "image/webp" or "image/jpeg" or "image/png"))
        {
            throw new HttpRequestException(
                "The API returned an unsupported image type.");
        }

        var bytes = await response.Content.ReadAsByteArrayAsync(
            cancellationToken);

        if (bytes.Length == 0 || bytes.Length > 150 * 1024)
        {
            throw new HttpRequestException(
                "The API returned an invalid image size.");
        }

        return new ProductImageContent(bytes, contentType);
    }

    private async Task<HttpResponseMessage> SendAsync(
        string path,
        string? sessionKey,
        CancellationToken cancellationToken,
        HttpMethod? method = null,
        SaveProductRequest? body = null)
    {
        var accessToken = await sessions.GetAccessTokenAsync(
            sessionKey,
            authApi,
            cancellationToken);

        if (accessToken is null)
        {
            throw new HttpRequestException(
                "The web session has expired.",
                inner: null,
                statusCode: HttpStatusCode.Unauthorized);
        }

        using var request = new HttpRequestMessage(
            method ?? HttpMethod.Get,
            path);

        request.Headers.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                accessToken);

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
                "The API session is no longer valid.",
                inner: null,
                statusCode: HttpStatusCode.Unauthorized);
        }

        return response;
    }
}