using System.Security.Claims;
using MarketApp.Application.Common.Security;

namespace MarketApp.Web.Services;

// Sidebar of the redesigned admin web app (Claude Design "Admin Web App").
// Display only: every link is filtered through PortalNavigation, whose role lists match the pages' [Authorize].
public static class AdminNavigation
{
    public sealed record Link(string Url, string Label, string Icon, string? Short = null);
    public sealed record Section(string Label, IReadOnlyList<Link> Items);
    public sealed record Persona(string Key, string Label, IReadOnlyList<Section> Sections);

    // Screens of the design mapped to the closest page that exists today. Later batches replace the targets.
    private static Link Dash => new("", "الرئيسية", "space_dashboard");
    private static Link Approvals => new("approvals", "صندوق الموافقات", "inbox", "الموافقات");
    private static Link Branches => new("branches", "الفروع", "storefront", "الفروع");
    private static Link BranchMonitor => new("branch-monitor", "متابعة الفروع", "storefront", "الفروع");
    private static Link Sales => new("sales", "المبيعات", "receipt_long", "الفواتير");
    private static Link Products => new("price-board", "المنتجات والأسعار", "sell", "المنتجات");
    private static Link Stock => new("stock", "المخزون", "inventory_2");
    private static Link Transfers => new("stock-transfers", "التوزيع", "local_shipping");
    private static Link PurchaseInvoices => new("purchase-invoices", "فواتير الشراء", "request_quote", "المشتريات");
    private static Link Suppliers => new("supplier-accounts", "الموردون", "handshake");
    private static Link Rate => new("exchange-rates", "سعر الصرف", "currency_exchange", "الصرف");
    private static Link Users => new("users", "المستخدمون", "group");
    private static Link Audit => new("audit", "سجل التدقيق", "policy", "السجل");

    public static Persona For(ClaimsPrincipal user)
    {
        user = OwnerAccess.Effective(user);
        var persona = Choose(user);
        var allowed = PortalNavigation.For(user).Select(i => i.Url).ToHashSet(StringComparer.Ordinal);
        bool Allowed(Link l) => l.Url.Length == 0 || allowed.Contains(l.Url);

        var sections = persona.Sections
            .Select(s => new Section(s.Label, s.Items.Where(Allowed).ToArray()))
            .Where(s => s.Items.Count > 0)
            .ToList();

        // Nothing that works today is hidden: pages without a designed screen yet stay reachable.
        var shown = sections.SelectMany(s => s.Items).Select(i => i.Url).ToHashSet(StringComparer.Ordinal);
        var rest = PortalNavigation.For(user)
            .Where(i => !shown.Contains(i.Url) && i.Url is not ("account" or "notifications"))
            .Select(i => new Link(i.Url, i.Label, IconFor(i.Url)))
            .ToArray();
        if (rest.Length > 0) sections.Add(new Section("أقسام أخرى", rest));
        return persona with { Sections = sections };
    }

    private static Persona Choose(ClaimsPrincipal user)
    {
        if (user.IsInRole(AppRoles.Stakeholder))
            return new("owner", "المالك", [
                new("الإدارة", [Dash, Approvals, BranchMonitor, Sales]),
                new("المخزون", [Products, Stock, Transfers]),
                new("المشتريات", [PurchaseInvoices, Suppliers]),
                new("الإعدادات والرقابة", [Rate, Users, Audit])]);
        if (user.IsInRole(AppRoles.BranchManager))
            return new("manager", "مدير الفرع", [
                new("فرعي", [Dash, new("my-requests", "طلباتي", "assignment", "طلباتي"), new("branch-stock", "مخزون الفرع", "inventory_2", "المخزون"), new("sales", "فواتير الفرع", "receipt_long", "الفواتير")])]);
        if (user.IsInRole(AppRoles.FinanceManager))
            return new("accountant", "المحاسب", [
                new("المالية", [Dash, new("closings", "الإقفالات والتوريد", "account_balance_wallet", "الإقفالات"), new("branch-expenses", "المصروفات", "payments"), Sales]),
                new("الإعدادات", [Rate])]);
        if (user.IsInRole(AppRoles.WarehouseOperator))
            return new("keeper", "أمين المخزن", [
                new("المخزن المركزي", [Dash, Stock, Transfers, new("purchase-receiving", "استلام المشتريات", "move_to_inbox", "الاستلام")])]);
        if (user.IsInRole(AppRoles.PurchasingManager))
            return new("purchasing", "مدير المشتريات", [new("المشتريات", [Dash, PurchaseInvoices, Suppliers, Stock])]);
        if (user.IsInRole(AppRoles.SystemAuditor))
            return new("auditor", "مراقب النظام", [new("الرقابة", [Dash, Audit, Branches, Users])]);
        return new("admin", "مسؤول النظام", [new("الإدارة", [Dash, Users, Branches])]);
    }

    public static (string Section, string Page) Crumb(Persona persona, string relativePath)
    {
        var path = relativePath.Split('?', '#')[0].Trim('/');
        foreach (var section in persona.Sections)
            foreach (var item in section.Items)
                if (item.Url.Length == 0 ? path.Length == 0 : path == item.Url || path.StartsWith(item.Url + "/", StringComparison.Ordinal))
                    return (section.Label, item.Label);
        var other = PortalNavigation.Items.FirstOrDefault(i => path == i.Url || path.StartsWith(i.Url + "/", StringComparison.Ordinal));
        return ("", other?.Label ?? "");
    }

    public static IReadOnlyList<Link> Bottom(Persona persona) =>
        persona.Sections.SelectMany(s => s.Items).Take(3).ToArray();

    public static string Initial(string? name)
    {
        var n = (name ?? "").Trim();
        return n.Length == 0 ? "؟" : n[..1];
    }

    public static string IconFor(string url) => url switch
    {
        "products" => "sell",
        "categories" => "category",
        "suppliers" => "handshake",
        "purchase-invoices" => "request_quote",
        "approvals" => "inbox",
        "branch-monitor" => "storefront",
        "branch-requests" => "assignment_late",
        "transfer-reviews" => "fact_check",
        "stock-transfers" => "local_shipping",
        "stock-balances" => "inventory_2",
        "stock" => "inventory_2",
        "price-board" => "sell",
        "supplier-accounts" => "handshake",
        "my-requests" => "assignment",
        "closings" => "account_balance_wallet",
        "purchase-receiving" => "move_to_inbox",
        "branch-stock" => "inventory_2",
        "stock-movements" => "swap_vert",
        "pricing" => "price_change",
        "sales" => "receipt_long",
        "branch-expenses" => "payments",
        "stakeholder-expenses" => "account_balance",
        "sales-reports" => "bar_chart",
        "product-reports" => "pie_chart",
        "reports" => "trending_up",
        "stock-adjustments" => "tune",
        "accounting" => "calculate",
        "branches" => "storefront",
        "inventory-locations" => "warehouse",
        "users" => "group",
        "notifications" => "notifications",
        "audit" => "policy",
        "manager-ledger" => "account_balance_wallet",
        "purchase-costs" => "fact_check",
        "bulk-pricing" => "sell",
        "usd-pricing" => "attach_money",
        "exchange-rates" => "currency_exchange",
        "finance-reports" => "summarize",
        "admin/stakeholders" => "manage_accounts",
        _ => "chevron_left"
    };
}
