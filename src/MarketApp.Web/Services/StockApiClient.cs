using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MarketApp.Web.Models.Stock;

namespace MarketApp.Web.Services;

public sealed class StockApiClient(
    HttpClient httpClient,
    AuthApiClient authApi,
    WebSessionStore sessions)
{
    public async Task<StockBalancePage> GetBalancesAsync(
        string? sessionKey,
        int pageNumber,
        int pageSize,
        Guid? locationId,
        CancellationToken cancellationToken = default)
    {
        var path =
            $"api/stock/balances?PageNumber={pageNumber}"
            + $"&PageSize={pageSize}";

        if (locationId.HasValue)
        {
            path += $"&InventoryLocationId={locationId.Value}";
        }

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

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            path);

        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        using var response = await httpClient.SendAsync(
            request,
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            await sessions.RemoveAsync(sessionKey);

            throw new HttpRequestException(
                "Session expired.",
                null,
                HttpStatusCode.Unauthorized);
        }

        response.EnsureSuccessStatusCode();

        return await response.Content
            .ReadFromJsonAsync<StockBalancePage>(
                cancellationToken: cancellationToken)
            ?? throw new JsonException("Empty stock balance response.");
    }
}