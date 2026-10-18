using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MarketApp.Web.Models.Purchases;

namespace MarketApp.Web.Services;

public sealed class PurchaseInvoicesApiClient(
    HttpClient httpClient,
    AuthApiClient authApi,
    WebSessionStore sessions)
{
    public async Task<PurchaseInvoicePage> GetPageAsync(
        string? sessionKey,
        int pageNumber,
        int pageSize,
        string? search,
        string? status,
        CancellationToken cancellationToken = default)
    {
        var path =
            $"api/purchase-invoices?PageNumber={pageNumber}"
            + $"&PageSize={pageSize}";

        if (!string.IsNullOrWhiteSpace(search))
        {
            path += $"&Search={Uri.EscapeDataString(search.Trim())}";
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            path += $"&Status={Uri.EscapeDataString(status)}";
        }

        using var response = await GetAsync(
            path,
            sessionKey,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.Content
            .ReadFromJsonAsync<PurchaseInvoicePage>(
                cancellationToken: cancellationToken)
            ?? throw new JsonException("Empty purchase invoice response.");
    }

    public async Task<PurchaseInvoiceItem?> GetByIdAsync(
        string? sessionKey,
        Guid invoiceId,
        CancellationToken cancellationToken = default)
    {
        using var response = await GetAsync(
            $"api/purchase-invoices/{invoiceId}",
            sessionKey,
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        return await response.Content
            .ReadFromJsonAsync<PurchaseInvoiceItem>(
                cancellationToken: cancellationToken)
            ?? throw new JsonException("Empty purchase invoice response.");
    }

    private async Task<HttpResponseMessage> GetAsync(
        string path,
        string? sessionKey,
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

        using var request = new HttpRequestMessage(HttpMethod.Get, path);

        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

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