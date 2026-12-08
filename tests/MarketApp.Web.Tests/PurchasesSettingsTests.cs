using System.Security.Claims;
using MarketApp.Web.Components.Layout;
using MarketApp.Web.Components.Pages;
using MarketApp.Web.Services;
using Microsoft.AspNetCore.Components;

namespace MarketApp.Web.Tests;

public sealed partial class PortalWebTests
{
    private static readonly Guid Cairo = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Shenzhen = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");

    private static object PurchasesApi(HttpRequestMessage r)
    {
        var path = r.RequestUri!.AbsolutePath;
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now);
        return path switch
        {
            "/api/purchase-invoices" => Paged(
                new { id = Guid.NewGuid(), number = "PI-24-0012", supplierInvoiceNumber = "CA-881", supplierId = Cairo, supplierName = "القاهرة للإكسسوارات", inventoryLocationId = Central,
                    inventoryLocationName = "المخزن المركزي", invoiceDate = today, status = "Posted", createdAtUtc = now.AddDays(-1), totalAmount = 11080m, currency = "EGP", currencyPerUsd = 50m, totalUsd = 221.6m,
                    financeApproved = true,
                    lines = new object[] { new { id = Guid.NewGuid(), lineNumber = 1, productId = Charger, productName = "شاحن USB مزدوج", productSku = "CH-USB-2P", quantity = 40m, unitCost = 277m, lineAmount = 11080m } } },
                new { id = Guid.NewGuid(), number = "PI-24-0011", supplierId = Shenzhen, supplierName = "شنتشن للإلكترونيات", inventoryLocationId = Central, invoiceDate = today.AddDays(-3),
                    status = "Draft", createdAtUtc = now.AddDays(-3), totalAmount = 3820m, currency = "CNY", currencyPerUsd = 7.2m, lines = Array.Empty<object>() }),
            "/api/suppliers" => Paged(
                new { id = Cairo, name = "القاهرة للإكسسوارات", code = "SUP-01", phone = "+20 100 000 0000", isActive = true },
                new { id = Shenzhen, name = "شنتشن للإلكترونيات", code = "SUP-02", isActive = true }),
            _ when path == $"/api/suppliers/{Cairo}/balance" => new { supplierId = Cairo, supplierName = "القاهرة للإكسسوارات",
                currencies = new[] { new { currency = "EGP", receivedInvoices = 50000m, corrections = 0m, payments = 20000m } } },
            _ when path == $"/api/suppliers/{Shenzhen}/balance" => new { supplierId = Shenzhen, supplierName = "شنتشن للإلكترونيات", currencies = Array.Empty<object>() },
            _ when path == $"/api/suppliers/{Cairo}/payments" => new object[]
            {
                new { id = Guid.NewGuid(), clientPaymentId = Guid.NewGuid(), supplierId = Cairo, currency = "EGP", amount = 20000m, paidOn = today.AddDays(-2), reference = "TRX-77",
                    note = "تحويل بنكي عن فاتورتين", createdByUserId = Guid.NewGuid(), createdAtUtc = now.AddDays(-2) }
            },
            "/api/purchase-currencies" => new object[] { new { code = "USD", name = "US Dollar", isActive = true }, new { code = "EGP", name = "Egyptian Pound", isActive = true }, new { code = "CNY", name = "Yuan", isActive = true } },
            "/api/purchase-invoices/rate-suggestion" => new { currency = "EGP", currencyPerUsd = 50m, fromInvoiceNumber = "PI-24-0012", invoiceDate = today },
            "/api/audit/delivery-health" => new { pending = 0, retrying = 0 },
            "/api/audit" => Paged(
                new { id = Guid.NewGuid(), occurredAtUtc = now.AddMinutes(-20), actorName = "أحمد", entityType = "ExchangeRate", entityId = "1", action = "Added", severity = "Info",
                    changesJson = "{\"SdgPerUsd\":{\"before\":null,\"after\":2480}}", correlationId = "c1" },
                new { id = Guid.NewGuid(), occurredAtUtc = now.AddHours(-3), actorName = "مدير بحري", branchId = Bahri, entityType = "WithdrawalRequest", entityId = "2", action = "Modified", severity = "Info",
                    changesJson = "{\"Status\":{\"before\":\"Pending\",\"after\":\"Approved\"}}", correlationId = "c2" }),
            _ => OwnerApi(r)
        };
    }

    [Fact]
    public async Task Short_purchase_shows_what_arrived_and_finance_can_close_the_shortage()
    {
        var now = DateTime.UtcNow;
        using var stub = new ApiStub { Respond = r => r.RequestUri!.AbsolutePath == "/api/purchase-invoices" ? Paged(
            new { id = Guid.NewGuid(), number = "PI-24-0027", supplierId = Cairo, supplierName = "القاهرة للإكسسوارات", inventoryLocationId = Central, inventoryLocationName = "المخزن المركزي",
                invoiceDate = DateOnly.FromDateTime(now), status = "PartiallyReceived", createdAtUtc = now.AddDays(-4), receivedAtUtc = now.AddDays(-1), totalAmount = 11080m, currency = "EGP", currencyPerUsd = 50m,
                lines = new object[] { new { id = Guid.NewGuid(), lineNumber = 1, productId = Charger, productName = "شاحن USB مزدوج", quantity = 40m, receivedQuantity = 32m, outstandingQuantity = 8m, unitCost = 277m, lineAmount = 11080m, unitCostUsd = 5.54m, lineAmountUsd = 221.6m } }, totalUsd = 221.6m })
            : PurchasesApi(r) };
        var html = await RenderScope<PurchaseInvoices>(stub, Owner);
        Assert.Contains("استلام ناقص · بانتظار المورّد", html);
        Assert.Contains("استُلم 32 · ناقص 8", html);
        Assert.Contains("رصيد المورّد يحسب المستلم فقط", html);
        Assert.Contains("إغلاق النقص بعد تأكيد المورّد", html);
        Write(await RenderScope<MainLayout>(stub, Owner, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<PurchaseInvoices>(0); b.CloseComponent(); }) } }, uri: "/purchase-invoices"), "purchase-invoices-short");
        // Purchasing sees the shortage but only finance closes it.
        html = await RenderScope<PurchaseInvoices>(stub, ["PurchasingManager"]);
        Assert.Contains("استلام ناقص · بانتظار المورّد", html);
        Assert.DoesNotContain("إغلاق النقص بعد تأكيد المورّد", html);
    }

    [Fact]
    public async Task Purchase_invoices_show_status_and_amounts_in_the_invoice_currency()
    {
        using var stub = new ApiStub { Respond = PurchasesApi };
        var html = await RenderScope<PurchaseInvoices>(stub, Owner);
        Assert.Contains("PI-24-0012", html);
        Assert.Contains("بانتظار الاستلام في المخزن", html);
        Assert.Contains("بانتظار اعتماد المالية", html);
        Assert.Contains("11,080 ج.م", html);
        Assert.Contains("¥ 3,820", html);
        Assert.Contains("شاحن USB مزدوج", html);
        Write(await RenderScope<MainLayout>(stub, Owner, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<PurchaseInvoices>(0); b.CloseComponent(); }) } }, uri: "/purchase-invoices"), "purchase-invoices");
    }

    [Fact]
    public async Task Supplier_accounts_show_balance_per_currency_with_usd_hint_and_payments()
    {
        using var stub = new ApiStub { Respond = PurchasesApi };
        var html = await RenderScope<SupplierAccounts>(stub, Owner);
        Assert.Contains("القاهرة للإكسسوارات", html);
        Assert.Contains("30,000 ج.م", html);              // 50,000 received − 20,000 paid
        Assert.Contains("$600.00", html);                 // ≈ at 50 EGP per USD
        Assert.Contains("TRX-77", html);
        Assert.Contains("تسجيل الدفعة", html);
        Assert.DoesNotContain("تعذر", html);
        Write(await RenderScope<MainLayout>(stub, Owner, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<SupplierAccounts>(0); b.CloseComponent(); }) } }, uri: "/supplier-accounts"), "supplier-accounts");
    }

    [Theory][InlineData("FinanceManager", true)][InlineData("Stakeholder", false)][InlineData("PurchasingManager", false)][InlineData("BranchManager", false)]
    public void Supplier_accounts_are_for_finance_only(string role, bool allowed)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "Test"));
        Assert.Equal(allowed, PortalNavigation.For(user).Any(x => x.Url == "supplier-accounts"));
    }

    [Fact]
    public async Task Audit_log_reads_events_as_operations_with_before_and_after()
    {
        using var stub = new ApiStub { Respond = PurchasesApi };
        var html = await RenderScope<Audit>(stub, ["SystemAuditor"]);
        Assert.Contains("أنشأ سعر صرف", html);
        Assert.Contains("الأسعار والصرف", html);
        Assert.Contains("2,480", html);
        Assert.DoesNotContain("$2,480", html);
        Assert.Contains("عدّل طلب سحب", html);
        Assert.Contains("بانتظار الموافقة", html);
        Assert.Contains("معتمد", html);
        Write(await RenderScope<MainLayout>(stub, Owner, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<Audit>(0); b.CloseComponent(); }) } }, uri: "/audit"), "audit");
    }

    [Fact]
    public void Audit_labels_skip_numeric_status_and_fall_back_to_another_field()
    {
        var (before, after) = AuditLabels.Change("{\"Status\":{\"before\":1,\"after\":2},\"Amount\":{\"before\":100,\"after\":150}}");
        Assert.Equal("100", before);
        Assert.Equal("150", after);
        Assert.Equal((null, null), AuditLabels.Change("{\"Notes\":{\"changed\":true,\"valueOmitted\":true}}"));
        Assert.Equal("المالية", AuditLabels.CategoryOf("SupplierPayment"));
    }

    [Fact]
    public async Task Exchange_rate_shows_current_rate_and_change_against_the_previous_one()
    {
        var now = DateTime.UtcNow;
        object Rate(int v, decimal sdg, int hours) => new { id = Guid.NewGuid(), clientOperationId = Guid.NewGuid(), version = v, sdgPerUsd = sdg, approvedAtUtc = now.AddHours(-hours), approvedByUserId = Guid.NewGuid(), approvedByName = "أحمد", reason = "سعر السوق" };
        using var stub = new ApiStub { Respond = r => r.RequestUri!.AbsolutePath.EndsWith("/current")
            ? new { version = 2, rate = Rate(2, 2480m, 1), productPricingConnected = true }
            : Paged(Rate(2, 2480m, 1), Rate(1, 2400m, 30)) };
        var html = await RenderScope<ExchangeRates>(stub, ["FinanceManager"]);
        Assert.Contains("$1 = 2,480", html);
        Assert.Contains("+3.3%", html);
        Write(await RenderScope<MainLayout>(stub, Owner, new() { { "Body", (RenderFragment)(b => { b.OpenComponent<ExchangeRates>(0); b.CloseComponent(); }) } }, uri: "/exchange-rates"), "exchange-rates");
    }
}
