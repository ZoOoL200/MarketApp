namespace MarketApp.Web.Services;
public static class PortalRoles
{
    public const string All="SystemAdmin,Stakeholder,PurchasingManager,WarehouseOperator,BranchManager,FinanceManager,SystemAuditor";
    public static bool CanEnter(IEnumerable<string> roles)=>roles.Any(r=>All.Split(',').Contains(r,StringComparer.Ordinal));
}
