using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MarketApp.Web.Models.Products;
using Microsoft.AspNetCore.Components.Forms;

namespace MarketApp.Web.Services;

public sealed class ProductPhotosApiClient(
    HttpClient httpClient,
    AuthApiClient authApi,
    WebSessionStore sessions)
{
    public const long MaximumUploadBytes = 5 * 1024 * 1024;

    public async Task<IReadOnlyList<ProductPhotoItem>> GetListAsync(
        string? sessionKey,
        Guid productId,
        CancellationToken cancellationToken = default)
    {
        using var request = await CreateRequestAsync(
            HttpMethod.Get,
            $"api/products/{productId}/photos",
            sessionKey,
            cancellationToken);

        using var response = await SendAsync(
            request,
            sessionKey,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.Content
            .ReadFromJsonAsync<List<ProductPhotoItem>>(
                cancellationToken: cancellationToken)
            ?? throw new HttpRequestException(
                "The photo list response was empty.");
    }

    public async Task UploadAsync(
        string? sessionKey,
        Guid productId,
        IBrowserFile file,
        int sortOrder,
        CancellationToken cancellationToken = default)
    {
        if (file.Size <= 0 || file.Size > MaximumUploadBytes)
        {
            throw new IOException("Invalid upload size.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(sortOrder);

        // Obtain a current token before opening the browser file stream.
        using var request = await CreateRequestAsync(
            HttpMethod.Post,
            $"api/products/{productId}/photos",
            sessionKey,
            cancellationToken);

        await using var stream = file.OpenReadStream(
            maxAllowedSize: MaximumUploadBytes,
            cancellationToken: cancellationToken);

        using var content = new MultipartFormDataContent();

        var fileContent = new StreamContent(stream);

        fileContent.Headers.ContentType =
            new MediaTypeHeaderValue("application/octet-stream");

        // The API checks the actual image bytes.
        content.Add(fileContent, "File", "photo.bin");

        content.Add(
            new StringContent(
                sortOrder.ToString(CultureInfo.InvariantCulture)),
            "SortOrder");

        request.Content = content;

        using var response = await SendAsync(
            request,
            sessionKey,
            cancellationToken);

        response.EnsureSuccessStatusCode();
    }

    public async Task SetOrderAsync(
        string? sessionKey,
        Guid productId,
        Guid photoId,
        int sortOrder,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sortOrder);

        using var request = await CreateRequestAsync(
            HttpMethod.Put,
            $"api/products/{productId}/photos/{photoId}/order",
            sessionKey,
            cancellationToken);

        request.Content = JsonContent.Create(new
        {
            SortOrder = sortOrder
        });

        using var response = await SendAsync(
            request,
            sessionKey,
            cancellationToken);

        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteAsync(
        string? sessionKey,
        Guid productId,
        Guid photoId,
        CancellationToken cancellationToken = default)
    {
        using var request = await CreateRequestAsync(
            HttpMethod.Delete,
            $"api/products/{productId}/photos/{photoId}",
            sessionKey,
            cancellationToken);

        using var response = await SendAsync(
            request,
            sessionKey,
            cancellationToken);

        response.EnsureSuccessStatusCode();
    }

    private async Task<HttpRequestMessage> CreateRequestAsync(
        HttpMethod method,
        string path,
        string? sessionKey,
        CancellationToken cancellationToken)
    {
        var token = await sessions.GetAccessTokenAsync(
            sessionKey,
            authApi,
            cancellationToken);

        if (token is null)
        {
            throw new HttpRequestException(
                "The session has expired.",
                inner: null,
                statusCode: HttpStatusCode.Unauthorized);
        }

        var request = new HttpRequestMessage(method, path);

        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        return request;
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        string? sessionKey,
        CancellationToken cancellationToken)
    {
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
