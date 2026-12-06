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

        using var response = await SendAsync(
            HttpMethod.Get,
            path,
            sessionKey,
            null,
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
        using var response = await SendAsync(
            HttpMethod.Get,
            $"api/purchase-invoices/{invoiceId}",
            sessionKey,
            null,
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

    public async Task<PurchaseInvoiceItem> CreateAsync(
        string? sessionKey,
        CreatePurchaseRequest body,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            HttpMethod.Post,
            "api/purchase-invoices",
            sessionKey,
            body,
            cancellationToken);

        await EnsureWriteSuccessAsync(response, cancellationToken);

        return await response.Content
            .ReadFromJsonAsync<PurchaseInvoiceItem>(
                cancellationToken: cancellationToken)
            ?? throw new JsonException("Empty create response.");
    }

    public async Task PostAsync(
        string? sessionKey,
        Guid invoiceId,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            HttpMethod.Post,
            $"api/purchase-invoices/{invoiceId}/post",
            sessionKey,
            null,
            cancellationToken);

        await EnsureWriteSuccessAsync(response, cancellationToken);
    }

    public async Task<decimal> GetStockQuantityAsync(
        string? sessionKey,
        Guid productId,
        Guid locationId,
        CancellationToken cancellationToken = default)
    {
        var path =
            $"api/stock/balances?ProductId={productId}"
            + $"&InventoryLocationId={locationId}"
            + "&PageNumber=1&PageSize=1";

        using var response = await SendAsync(
            HttpMethod.Get,
            path,
            sessionKey,
            null,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        var page = await response.Content
            .ReadFromJsonAsync<PurchaseStockPage>(
                cancellationToken: cancellationToken)
            ?? throw new JsonException("Empty stock response.");

        return page.Items.FirstOrDefault()?.Quantity ?? 0m;
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        string? sessionKey,
        CreatePurchaseRequest? body,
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

    private static async Task EnsureWriteSuccessAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.StatusCode is HttpStatusCode.BadRequest
            or HttpStatusCode.Conflict)
        {
            string? detail = null;

            var json = await response.Content.ReadAsStringAsync(
                cancellationToken);

            try
            {
                using var document = JsonDocument.Parse(json);

                if (document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty(
                        "detail",
                        out var value)
                    && value.ValueKind == JsonValueKind.String)
                {
                    detail = value.GetString();
                }
            }
            catch (JsonException)
            {
            }

            var message = detail switch
            {
                "Supplier does not exist." =>
                    "المورد غير موجود.",

                "Supplier is inactive." =>
                    "المورد غير نشط.",

                "Inventory location does not exist." =>
                    "موقع الاستلام غير موجود.",

                "Inventory location is inactive." =>
                    "موقع الاستلام غير نشط.",

                "The location's branch is inactive." =>
                    "الفرع المرتبط بموقع الاستلام غير نشط.",

                "Only draft purchase invoices can be posted." =>
                    "يمكن ترحيل الفواتير التي بحالة مسودة فقط.",

                _ when detail?.StartsWith("Product '") == true
                    && detail.EndsWith(" is inactive.") =>
                    "أحد المنتجات غير نشط.",

                _ when detail?.StartsWith("Product '") == true
                    && detail.EndsWith(" does not exist.") =>
                    "أحد المنتجات لم يعد موجوداً.",

                _ when detail?.Contains(
                    "supported stock quantity",
                    StringComparison.Ordinal) == true =>
                    "الاستلام سيتجاوز الحد المسموح لكمية المخزون.",

                _ when detail?.Any(c => c >= '\u0600' && c <= '\u06FF') == true => detail!,

                _ => response.StatusCode == HttpStatusCode.BadRequest
                    ? "راجع بيانات الفاتورة والكميات والتكاليف."
                    : "حدث تعارض في البيانات. حدّث الفاتورة قبل المحاولة."
            };

            throw new PurchaseRequestException(message);
        }

        response.EnsureSuccessStatusCode();
    }
}

public sealed class PurchaseRequestException(string message)
    : Exception(message)
{
}