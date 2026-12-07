using MarketApp.Web.Components.Layout;
using MarketApp.Web.Components.Pages;
using MarketApp.Web.Components.Shared;
using MarketApp.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace MarketApp.Web.Tests;

public sealed partial class PortalWebTests
{
    private static readonly Guid Bahri = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Souq = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Manager = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static object Paged(params object[] items) => new { items, totalCount = items.Length, pageNumber = 1, pageSize = 100 };

    // A realistic owner morning: two branches, one offline, five kinds of pending decisions.
    private static object OwnerApi(HttpRequestMessage r, string? fail = null)
    {
        var path = r.RequestUri!.AbsolutePath;
        if (fail is not null && path.StartsWith(fail)) throw new HttpRequestException("down", null, System.Net.HttpStatusCode.ServiceUnavailable);
        var now = DateTime.UtcNow;
        var today = WaFormat.Today(now);
        object Amounts(decimal cash, decimal bankak) => new
        {
            branchId = Bahri, salesCount = 10, returnsCount = 0, expensesCount = 1, cashSales = cash, bankakSales = bankak,
            cashRefunds = 0m, bankakRefunds = 0m, drawerExpenses = 35000m, drawerWithdrawals = 50000m, cashFloat = 100000m,
            expectedCash = cash - 85000m, expectedBankak = bankak
        };
        return path switch
        {
            "/api/branches" => Paged(new { id = Bahri, name = "بحري", code = "BH", isActive = true }, new { id = Souq, name = "السوق العربي", code = "SQ", isActive = true }),
            "/api/withdrawals" => Paged(new
            {
                id = Guid.NewGuid(), number = "WD-120", clientRequestId = Guid.NewGuid(), branchId = Bahri, managerUserId = Manager,
                amount = 40000m, paidFromDrawer = true, note = "مصاريف مدرسة", requestedAtUtc = now.AddMinutes(-12), status = 1,
                isAdvance = false, availableBeforeSdg = 25000m
            }),
            "/api/daily-closings" => Paged(new
            {
                id = Guid.NewGuid(), number = "CL-BH-0512", clientClosingId = Guid.NewGuid(), branchId = Bahri, submittedByUserId = Manager,
                submittedAtUtc = now.AddHours(-12), amounts = Amounts(820000m, 410000m), countedCash = 831000m, cashDifference = -4000m, status = 1
            }),
            "/api/goods-requests" => new[] { new { id = Guid.NewGuid(), number = "REQ-0019", branchId = Souq, branchName = "السوق العربي", status = "Open", note = "نفد الشاحن",
                createdByUserId = Manager, createdAtUtc = now.AddHours(-2), lines = new[] { new { productId = Guid.NewGuid(), productName = "شاحن USB مزدوج", quantity = 20m }, new { productId = Guid.NewGuid(), productName = "كاميرا داش", quantity = 3m } } } },
            "/api/transfer-reviews/finance" => new { items = Array.Empty<object>(), totalCount = 0, pageNumber = 1, pageSize = 10 },
            "/api/finance/purchase-costs" => Paged(new { id = Guid.NewGuid(), number = "PI-24-0031", supplierName = "Guangzhou AutoParts Co.", invoiceDate = today.ToString("yyyy-MM-dd"),
                status = "Draft", currency = "CNY", currencyPerUsd = 7.2m, totalAmount = 3794.4m, totalUsd = 527m }),
            "/api/registers" => new object[] {
                new { id = Guid.NewGuid(), branchId = Bahri, name = "كاشير 1", lastUserId = Manager, lastSeenAtUtc = now.AddMinutes(-2), pendingSales = 0, online = true },
                new { id = Guid.NewGuid(), branchId = Souq, name = "كاشير 1", lastUserId = Manager, lastSeenAtUtc = now.AddHours(-1).AddMinutes(-5), pendingSales = 3, online = false } },
            "/api/finance/exchange-rates/current" => new { version = 3, rate = new { id = Guid.NewGuid(), clientOperationId = Guid.NewGuid(), version = 3, sdgPerUsd = 2450m, approvedAtUtc = now, approvedByUserId = Manager, approvedByName = "المالك", reason = "x" } },
            _ when path == "/api/finance/branch-managers" => new[] { new { branchId = Bahri, userId = Manager, fullName = "أحمد عثمان" } },
            _ when path.StartsWith("/api/sales-reports/") => SalesMonth(path.Contains(Bahri.ToString()) ? 1_240_000m : 980_000m, r.RequestUri.Query, today),
            _ => Paged()
        };
    }

    private static object SalesMonth(decimal todayGross, string query, DateOnly today)
    {
        var first = DateOnly.Parse(System.Web.HttpUtility.ParseQueryString(query)["date"]!);
        var days = Enumerable.Range(0, DateTime.DaysInMonth(first.Year, first.Month)).Select(i => first.AddDays(i))
            .Select(d => new { day = d.ToString("yyyy-MM-dd"), salesCount = d == today ? 20 : d < today ? 10 : 0, grossSdg = d == today ? todayGross : d < today ? 500_000m : 0m, returnsCount = 0, refundsSdg = 0m })
            .ToArray();
        return new { branchName = "فرع", from = first.ToString("yyyy-MM-dd"), through = first.AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd"), days };
    }

    [Fact]
    public async Task Approval_inbox_gathers_every_pending_decision_with_money_first()
    {
        using var stub = new ApiStub { Respond = r => OwnerApi(r) };
        using var services = Services(stub, Owner);
        var inbox = await ApprovalInbox.LoadAsync(services.GetRequiredService<PortalApiClient>(), await SessionKey(services), default);
        Assert.Empty(inbox.Failed);
        Assert.Equal(["wd", "close", "req", "pur"], inbox.Items.Select(i => i.Kind));
        var wd = inbox.Items[0];
        Assert.Equal("warn", wd.Tone); // 40,000 asked with 25,000 available: an advance
        Assert.Contains("أحمد عثمان", wd.Sub);
        Assert.Equal("عجز 4,000 ج.س", inbox.Items[1].AmountText);
        Assert.Equal("err", inbox.Items[1].Tone);
        Assert.Equal("صنفان · 23 وحدة", inbox.Items[2].AmountText);
        Assert.Equal("≈ $527.00", inbox.Items[3].AmountText);
        Assert.Contains(stub.Requests, q => q.Path.StartsWith("/api/withdrawals?Status=1"));
        Assert.Contains(stub.Requests, q => q.Path.StartsWith("/api/daily-closings?Status=1"));
        Assert.Contains(stub.Requests, q => q.Path == "/api/goods-requests?status=Open");
        Assert.Contains(stub.Requests, q => q.Path.Contains("PendingOnly=true"));
    }

    [Fact]
    public async Task Approval_inbox_keeps_working_when_one_source_fails()
    {
        using var stub = new ApiStub { Respond = r => OwnerApi(r, fail: "/api/daily-closings") };
        using var services = Services(stub, Owner);
        var inbox = await ApprovalInbox.LoadAsync(services.GetRequiredService<PortalApiClient>(), await SessionKey(services), default);
        Assert.Equal(["الإقفالات"], inbox.Failed);
        Assert.DoesNotContain(inbox.Items, i => i.Kind == "close");
        Assert.Contains(inbox.Items, i => i.Kind == "wd");
    }

    [Fact]
    public async Task Approvals_page_shows_the_first_request_with_its_decision()
    {
        using var stub = new ApiStub { Respond = r => OwnerApi(r) };
        var html = await RenderScope<Approvals>(stub, Owner);
        Assert.Contains("صندوق الموافقات", html);
        Assert.Contains("اعتماد السحب", html);
        Assert.Contains("رفض…", html);
        Assert.Contains("المبلغ أكبر من رصيد المدير بـ 15,000 ج.س", html);
        Assert.Contains("CL-BH-0512", html);
        Assert.Contains("REQ-0019", html);
        Assert.DoesNotContain("تعذر", html);
        Write(html, "approvals");
    }

    [Fact]
    public async Task Owner_dashboard_sums_today_across_branches_and_flags_offline_branches()
    {
        using var stub = new ApiStub { Respond = r => OwnerApi(r) };
        var html = await RenderScope<OwnerDashboard>(stub, Owner);
        Assert.Contains("2,220,000", html);            // 1,240,000 + 980,000
        Assert.Contains("1 من 2", html);
        Assert.Contains("السوق العربي غير متصل منذ ساعة", html);
        Assert.Contains("1 سحب · 1 إقفال · 1 مخزون · 1 مشتريات", html);
        Assert.Contains("مراجعة الموافقات · 4", html);
        Assert.Contains("≈ $906.12", html);             // 2,220,000 / 2,450
        Assert.DoesNotContain("تعذر", html);
        var shell = await RenderScope<MainLayout>(stub, Owner, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<OwnerDashboard>(0); b.CloseComponent(); }) } });
        Write(shell, "dashboard");
    }
}

public sealed partial class PortalWebTests
{
    [Fact]
    public async Task Approved_goods_request_prefills_a_transfer_from_the_central_store()
    {
        var central = Guid.NewGuid(); var shelf = Guid.NewGuid(); var request = Guid.NewGuid(); var charger = Guid.NewGuid();
        using var stub = new ApiStub { Respond = r => r.RequestUri!.AbsolutePath switch
        {
            "/api/transfer-preparation/locations" => new object[] { new { id = central, name = "المخزن المركزي", branchId = (Guid?)null, branchName = (string?)null, canSource = true },
                new { id = shelf, name = "رف المبيعات", branchId = (Guid?)Souq, branchName = "السوق العربي", canSource = false } },
            "/api/goods-requests" => new[] { new { id = request, number = "REQ-0019", branchId = Souq, branchName = "السوق العربي", status = "Open", createdByUserId = Manager,
                createdAtUtc = DateTime.UtcNow, lines = new[] { new { productId = charger, productName = "شاحن", quantity = 20m } } } },
            "/api/stock/balances" => new { items = new[] { new { productId = charger, quantity = 12m } }, totalCount = 1, pageNumber = 1, pageSize = 1 },
            _ when r.RequestUri.AbsolutePath == $"/api/products/{charger}" => new { id = charger, name = "شاحن USB مزدوج", sku = "CH-USB-2P" },
            _ => Paged()
        } };
        var html = await RenderScope<CreateStockTransfer>(stub, Owner, uri: $"/stock-transfers/new?goodsRequest={request}");
        Assert.Contains("REQ-0019", html);
        Assert.Contains("شاحن USB مزدوج", html);
        Assert.Contains("طلب الفرع 20 · المتاح أقل من المطلوب", html);
        Assert.Contains("value=\"12", html);
        Assert.DoesNotContain(stub.Requests, q => q.Path.Contains("/fulfil"));
    }
}
