using System.Security.Claims;
namespace MarketApp.Web.Services;

// Display metadata only. Access rules remain in PortalNavigation and the API.
public static class PortalPresentation
{
    public static string GroupFor(string url) => url switch
    {
        "products" or "categories" or "suppliers" or "purchase-invoices" => "المنتجات والمشتريات",
        "transfer-reviews" or "stock-transfers" or "stock-balances" or "stock-movements" or "stock-adjustments" or "inventory-locations" => "المخزون والتوزيع",
        "sales-reports" or "product-reports" or "bulk-pricing" or "purchase-costs" or "usd-pricing" or "exchange-rates" or "manager-ledger" or "finance-reports" or "pricing" or "sales" or "branch-expenses" or "stakeholder-expenses" or "reports" or "accounting" => "المبيعات والمالية",
        _ => "الإدارة والحساب"
    };
    public static string IconFor(string url) => url switch
    {
        "products" or "categories" => "box",
        "suppliers" or "users" or "admin/stakeholders" => "users",
        "purchase-invoices" => "receipt", "stock-transfers" => "transfer",
        "stock-balances" or "inventory-locations" => "warehouse",
        "stock-movements" or "stock-adjustments" => "activity", "pricing" => "tag", "sales" => "cart",
        "bulk-pricing" or "purchase-costs" or "usd-pricing" or "exchange-rates" or "manager-ledger" or "branch-expenses" or "stakeholder-expenses" or "accounting" => "wallet",
        "audit" => "activity", "notifications" => "activity", "finance-reports" => "wallet", "sales-reports" or "product-reports" or "reports" => "chart", "branches" => "building", "account" => "user", _ => "home"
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
        string[] order = ["reports", "purchase-invoices", "stock-transfers", "sales", "stock-balances", "products", "admin/stakeholders", "users", "audit", "finance-reports", "notifications", "account"];
        var allowed = PortalNavigation.For(user).ToDictionary(x => x.Url);
        return order.Where(allowed.ContainsKey).Take(4).Select(x => allowed[x]);
    }
}
