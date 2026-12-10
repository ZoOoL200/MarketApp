using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MarketApp.Web.Models.Stock;
using MarketApp.Web.Models.StockTransfers;

namespace MarketApp.Web.Services;

public sealed class StockTransfersApiClient(
    HttpClient httpClient,
    AuthApiClient authApi,
    WebSessionStore sessions)
{
    public async Task<StockTransferPage> GetPageAsync(
        string? sessionKey,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var path =
            $"api/stock-transfers?PageNumber={pageNumber}"
            + $"&PageSize={pageSize}";

        using var response = await SendAsync(
            HttpMethod.Get,
            path,
            sessionKey,
            null,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.Content
            .ReadFromJsonAsync<StockTransferPage>(
                cancellationToken: cancellationToken)
            ?? throw new JsonException("Empty stock transfer response.");
    }

    public async Task<StockTransferItem?> GetByIdAsync(
        string? sessionKey,
        Guid transferId,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            HttpMethod.Get,
            $"api/stock-transfers/{transferId}",
            sessionKey,
            null,
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        var transfer = await response.Content
            .ReadFromJsonAsync<StockTransferItem>(
                cancellationToken: cancellationToken)
            ?? throw new JsonException("Empty transfer details response.");

        if (transfer.Id != transferId)
        {
            throw new JsonException("Unexpected transfer response.");
        }

        return transfer;
    }

    public async Task<StockTransferItem> CreateAsync(
        string? sessionKey,
        CreateStockTransferRequest body,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            HttpMethod.Post,
            "api/stock-transfers",
            sessionKey,
            JsonContent.Create(body),
            cancellationToken);

        await EnsureWriteSuccessAsync(response, cancellationToken);

        return await response.Content
            .ReadFromJsonAsync<StockTransferItem>(
                cancellationToken: cancellationToken)
            ?? throw new JsonException("Empty create transfer response.");
    }

    public async Task ExecuteAsync(
        string? sessionKey,
        Guid transferId,
        StockTransferAction action,
        CancellationToken cancellationToken = default,
        string? returnReason = null,
        MarketApp.Application.DTOs.StockTransfers.ReceiveStockTransferDto? receipt = null)
    {
        var actionPath = action switch
        {
            StockTransferAction.Ship => "ship",
            StockTransferAction.Receive => "receive",
            StockTransferAction.Cancel => "cancel",
            StockTransferAction.RequestReturn => "request-return",
            StockTransferAction.ConfirmReturn => "confirm-return",
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };

        HttpContent? content = null;

        if (action == StockTransferAction.RequestReturn)
        {
            var reason = returnReason?.Trim();

            if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
            {
                throw new StockTransferRequestException(
                    "أدخل سبب الإرجاع من 1 إلى 500 حرف.");
            }

            content = JsonContent.Create(new ReturnTransferRequest(reason));
        }

        if (action == StockTransferAction.Receive && receipt is not null)
            content = JsonContent.Create(receipt);

        using var response = await SendAsync(
            HttpMethod.Post,
            $"api/stock-transfers/{transferId}/{actionPath}",
            sessionKey,
            content,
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
            .ReadFromJsonAsync<StockBalancePage>(
                cancellationToken: cancellationToken)
            ?? throw new JsonException("Empty stock balance response.");

        var balance = page.Items.FirstOrDefault();

        if (balance is null)
        {
            return 0m;
        }

        if (balance.ProductId != productId
            || balance.InventoryLocationId != locationId)
        {
            throw new JsonException("Unexpected stock balance response.");
        }

        return balance.Quantity;
    }

    public async Task<decimal?> GetSuggestedBaselineAsync(
        string? sessionKey,
        Guid branchId,
        Guid productId,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            HttpMethod.Get,
            $"api/transfer-preparation/branches/{branchId}/products/{productId}",
            sessionKey,
            null,
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        var price = await response.Content
            .ReadFromJsonAsync<BranchBaselineResponse>(
                cancellationToken: cancellationToken)
            ?? throw new JsonException("Empty branch price response.");

        if (price.BranchId != branchId || price.ProductId != productId)
        {
            throw new JsonException("Unexpected branch price response.");
        }

        return price.BaselineUnitPrice;
    }

    public async Task<IReadOnlyDictionary<Guid, decimal?>>
        GetSourcePurchaseCostsAsync(
            string? sessionKey,
            Guid sourceLocationId,
            CancellationToken cancellationToken = default)
    {
        const int pageSize = 100;

        var costs = new Dictionary<Guid, decimal?>();
        var pageNumber = 1;

        while (true)
        {
            var path =
                $"api/transfer-preparation/source-costs?locationId={sourceLocationId}"
                + $"&PageNumber={pageNumber}&PageSize={pageSize}";

            using var response = await SendAsync(
                HttpMethod.Get,
                path,
                sessionKey,
                null,
                cancellationToken);

            response.EnsureSuccessStatusCode();

            var page = await response.Content
                .ReadFromJsonAsync<SourceCostPage>(
                    cancellationToken: cancellationToken)
                ?? throw new JsonException("Empty stock cost response.");

            if (page.PageSize <= 0
                || page.TotalCount < 0
                || page.PageNumber != pageNumber)
            {
                throw new JsonException("Invalid stock cost pagination.");
            }

            foreach (var item in page.Items)
            {
                if (item.InventoryLocationId != sourceLocationId
                    || item.ProductId == Guid.Empty)
                {
                    throw new JsonException("Unexpected stock cost location.");
                }

                costs[item.ProductId] = item.AverageUnitCostUsd;
            }

            if ((long)page.PageNumber * page.PageSize >= page.TotalCount)
            {
                break;
            }

            pageNumber++;
        }

        return costs;
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        string? sessionKey,
        HttpContent? content,
        CancellationToken cancellationToken)
    {
        // The request owns and disposes its content, including when
        // obtaining the access token fails.
        using var request = new HttpRequestMessage(method, path)
        {
            Content = content
        };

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
                // Use the Arabic fallback below.
            }

            var message = detail switch
            {
                "Source or destination location does not exist." =>
                    "موقع المصدر أو الوجهة غير موجود.",

                "This workflow requires a central source location." =>
                    "يجب أن يكون المصدر موقع مخزون مركزي.",

                "This workflow requires a branch destination location." =>
                    "يجب أن تكون الوجهة موقعاً تابعاً لفرع.",

                "Source, destination, and destination branch must be active before dispatch." =>
                    "يجب أن يكون المصدر والوجهة والفرع المستلم نشطين قبل الشحن.",

                "All lines for the same product must use the same baseline price." =>
                    "يجب استخدام سعر أساسي واحد لكل منتج داخل التحويل.",

                "Only a draft transfer can be shipped." =>
                    "يمكن شحن التحويل الذي بحالة مسودة فقط.",

                "Only an in-transit transfer can be received." =>
                    "يمكن استلام التحويل الذي بحالة قيد النقل فقط.",

                "Only a draft transfer can be cancelled." =>
                    "يمكن إلغاء المسودة فقط. التحويل المشحون يحتاج إلى إجراء إرجاع.",

                "Only an in-transit transfer can be requested for return." =>
                    "يمكن طلب الإرجاع للتحويل الذي بحالة قيد النقل فقط.",

                "A return must be requested before it can be confirmed." =>
                    "يجب تسجيل طلب الإرجاع قبل تأكيد عودة البضائع.",

                "A return reason between 1 and 500 characters is required." =>
                    "أدخل سبب الإرجاع من 1 إلى 500 حرف.",

                "The transfer must contain at least one line." =>
                    "يجب أن يحتوي التحويل على بند واحد على الأقل.",

                "The destination must belong to a branch to receive this transfer." =>
                    "يجب أن تكون وجهة الاستلام تابعة لفرع.",

                _ when detail?.StartsWith(
                    "Insufficient source stock for product '") == true =>
                    "كمية أحد المنتجات في المصدر غير كافية للشحن. راجع الأرصدة.",

                _ when detail?.StartsWith("Product '") == true
                    && detail.EndsWith(" does not exist.") =>
                    "أحد المنتجات لم يعد موجوداً.",

                _ when detail?.StartsWith("Product '") == true
                    && detail.EndsWith(" is inactive.") =>
                    "أحد المنتجات غير نشط.",

                _ when detail?.Contains(
                    "supported stock quantity",
                    StringComparison.Ordinal) == true =>
                    "ستتجاوز العملية الحد المسموح لكمية المخزون.",

                _ when detail?.Contains(
                    "inconsistent pricing",
                    StringComparison.Ordinal) == true =>
                    "توجد أسعار أساسية غير متطابقة للمنتج نفسه داخل التحويل.",

                _ when detail?.Contains(
                    "maximum price revision",
                    StringComparison.OrdinalIgnoreCase) == true =>
                    "وصل سجل أسعار أحد المنتجات إلى الحد الأقصى للتحديثات.",

                _ => response.StatusCode == HttpStatusCode.BadRequest
                    ? "راجع بيانات التحويل والمواقع والكميات والأسعار."
                    : "حدث تعارض في البيانات. حدّث التحويل قبل المحاولة مرة أخرى."
            };

            throw new StockTransferRequestException(message);
        }

        response.EnsureSuccessStatusCode();
    }

    private sealed record ReturnTransferRequest(string Reason);

    private sealed record BranchBaselineResponse(
        Guid BranchId,
        Guid ProductId,
        decimal? BaselineUnitPrice);

    private sealed record SourceCostItem(
        Guid ProductId,
        Guid InventoryLocationId,
        decimal Quantity,
        decimal? AverageUnitCostUsd);

    private sealed record SourceCostPage(
        IReadOnlyList<SourceCostItem> Items,
        int TotalCount,
        int PageNumber,
        int PageSize);
}

public enum StockTransferAction
{
    Ship,
    Receive,
    Cancel,
    RequestReturn,
    ConfirmReturn
}

public sealed class StockTransferRequestException(string message)
    : Exception(message)
{
}