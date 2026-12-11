using System.Security.Claims;
namespace MarketApp.Web.Services;

// Display metadata only. Access rules remain in PortalNavigation and the API.
public static class PortalPresentation
{
    public static string GroupFor(string url) => url switch
    {
        "products" or "categories" or "suppliers" or "purchase-invoices" => "المنتجات والمشتريات",
        "branch-requests" or "transfer-reviews" or "stock-transfers" or "stock-balances" or "stock-movements" or "stock-adjustments" or "inventory-locations" => "المخزون والتوزيع",
        "sales" or "product-reports" or "reports" or "reports/owner-net" or "reports/branches" or "reports/stock-value" or "reports/stock-cover" or "reports/closings" or "reports/product-profit" or "reports/dead-stock" or "reports/item-card" or "reports/transfers" or "reports/purchases" or "reports/expenses" or "reports/losses" => "المبيعات والتقارير",
        "pricing" or "bulk-pricing" or "usd-pricing" or "exchange-rates" => "الأسعار والصرف",
        "purchase-costs" or "manager-ledger" or "branch-expenses" or "stakeholder-expenses" or "accounting" => "المالية والمصروفات",
        _ => "الإدارة والحساب"
    };
    public static string IconFor(string url) => url switch
    {
        "products" => "box",
        "categories" => "grid",
        "suppliers" => "truck",
        "purchase-invoices" => "receipt",
        "branch-requests" or "transfer-reviews" => "checklist",
        "stock-transfers" => "transfer",
        "stock-balances" => "layers",
        "stock-movements" => "activity",
        "pricing" => "tag",
        "sales" => "cart",
        "branch-expenses" => "wallet",
        "stakeholder-expenses" => "bank",
        "product-reports" => "pie",
        "reports" => "trend",
        "stock-adjustments" => "sliders",
        "accounting" => "calculator",
        "branches" => "building",
        "inventory-locations" => "warehouse",
        "users" => "users",
        "notifications" => "bell",
        "audit" => "audit",
        "manager-ledger" => "ledger",
        "purchase-costs" => "clipboard",
        "bulk-pricing" => "tags",
        "usd-pricing" => "dollar",
        "exchange-rates" => "exchange",
        "account" => "user",
        "admin/stakeholders" => "users",
        _ => "home"
    };
    public static IEnumerable<string> RolesFor(ClaimsPrincipal user)
    {
        (string Role, string Label)[] roles = [
            ("SystemAdmin", "مسؤول النظام"), ("FinanceManager", "مسؤول المالية"), ("SystemAuditor", "مراقب النظام"), ("Stakeholder", "مالك"),
            ("PurchasingManager", "مسؤول المشتريات"), ("WarehouseOperator", "مسؤول المخزن المركزي"),
            ("BranchManager", "مدير فرع")];
        return roles.Where(x => user.IsInRole(x.Role)).Select(x => x.Label);
    }
    public static IEnumerable<PortalNavigation.Item> FeaturedFor(ClaimsPrincipal user)
    {
        string[] order = ["reports", "purchase-invoices", "stock-transfers", "sales", "stock-balances", "products", "admin/stakeholders", "users", "audit", "notifications", "account"];
        var allowed = PortalNavigation.For(user).ToDictionary(x => x.Url);
        return order.Where(allowed.ContainsKey).Take(4).Select(x => allowed[x]);
    }
}
