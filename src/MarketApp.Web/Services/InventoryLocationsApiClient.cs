using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MarketApp.Web.Models.InventoryLocations;

namespace MarketApp.Web.Services;

public sealed class InventoryLocationsApiClient(
    HttpClient httpClient,
    AuthApiClient authApi,
    WebSessionStore sessions)
{
    public async Task<InventoryLocationPage> GetPageAsync(
        string? sessionKey,
        int pageNumber,
        int pageSize,
        bool? isActive,
        Guid? branchId,
        bool centralOnly,
        string? search,
        CancellationToken cancellationToken = default)
    {
        var path =
            $"api/inventory-locations?PageNumber={pageNumber}"
            + $"&PageSize={pageSize}";

        if (isActive.HasValue)
        {
            path += isActive.Value
                ? "&IsActive=true"
                : "&IsActive=false";
        }

        if (branchId.HasValue)
        {
            path += $"&BranchId={branchId.Value}";
        }

        if (centralOnly)
        {
            path += "&CentralOnly=true";
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            path += $"&Search={Uri.EscapeDataString(search.Trim())}";
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, path);

        using var response = await SendAsync(
            request,
            sessionKey,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.Content
            .ReadFromJsonAsync<InventoryLocationPage>(
                cancellationToken: cancellationToken)
            ?? throw new JsonException("Empty location response.");
    }

    public async Task SaveAsync(
        string? sessionKey,
        Guid? locationId,
        SaveInventoryLocationRequest body,
        Guid? branchId,
        CancellationToken cancellationToken = default)
    {
        var method = locationId.HasValue
            ? HttpMethod.Put
            : HttpMethod.Post;

        var path = locationId.HasValue
            ? $"api/inventory-locations/{locationId.Value}"
            : "api/inventory-locations";

        using var request = new HttpRequestMessage(method, path);

        if (locationId.HasValue)
        {
            // Updating a location cannot change its branch.
            request.Content = JsonContent.Create(body);
        }
        else
        {
            request.Content = JsonContent.Create(
                new CreateInventoryLocationRequest(
                    body.Name,
                    body.Code,
                    body.IsActive,
                    branchId));
        }

        using var response = await SendAsync(
            request,
            sessionKey,
            cancellationToken);

        if (response.StatusCode is HttpStatusCode.BadRequest
            or HttpStatusCode.Conflict)
        {
            var title = await ReadProblemTitleAsync(
                response,
                cancellationToken);

            var message = title switch
            {
                "Location code already exists." =>
                    "رمز الموقع مستخدم بالفعل. أدخل رمزاً مختلفاً.",

                "Branch is inactive." =>
                    "الفرع المرتبط غير نشط. فعّل الفرع قبل إضافة موقع "
                    + "إليه أو حفظ موقع نشط. يمكنك حفظ الموقع الحالي "
                    + "بحالة غير نشط.",

                "Invalid branch." =>
                    "الفرع المحدد غير موجود. ألغِ النموذج وحدّث القائمة.",

                _ => response.StatusCode == HttpStatusCode.BadRequest
                    ? "تحقق من اسم الموقع ورمزه والفرع المحدد."
                    : "تعذر الحفظ بسبب تعارض في البيانات. حدّث القائمة."
            };

            throw new InventoryLocationSaveException(message);
        }

        response.EnsureSuccessStatusCode();
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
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

    private static async Task<string?> ReadProblemTitleAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var json = await response.Content.ReadAsStringAsync(
            cancellationToken);

        try
        {
            using var document = JsonDocument.Parse(json);

            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(
                    "title",
                    out var title)
                && title.ValueKind == JsonValueKind.String)
            {
                return title.GetString();
            }
        }
        catch (JsonException)
        {
            // Fall back to the generic message for this HTTP status.
        }

        return null;
    }
}

public sealed class InventoryLocationSaveException(string message)
    : Exception(message)
{
}