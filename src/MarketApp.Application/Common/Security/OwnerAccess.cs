using System.Security.Claims;

namespace MarketApp.Application.Common.Security;

public static class OwnerAccess
{
    public static readonly IReadOnlyList<string> OperationalRoles = Array.AsReadOnly(new[]
    {
        AppRoles.PurchasingManager, AppRoles.WarehouseOperator,
        AppRoles.FinanceManager, AppRoles.SystemAuditor
    });

    // Ahmed 2026-12-08: the owner may also hold SystemAdmin to manage users. It is granted
    // separately (PUT api/admin/stakeholders/{id}/system-admin), never as an operational role.
    public static ClaimsPrincipal Effective(ClaimsPrincipal user)
    {
        if (!user.IsInRole(AppRoles.Stakeholder)) return user;
        // An unsupported mix from a legacy token is never an administrative credential.
        if (user.Identities.SelectMany(i => i.FindAll(i.RoleClaimType)).Any(c =>
            c.Value != AppRoles.Stakeholder && c.Value != AppRoles.SystemAdmin && !OperationalRoles.Contains(c.Value)))
            return Keep(user, r => r == AppRoles.Stakeholder);
        return user;
    }

    public static ClaimsPrincipal WithoutObserver(ClaimsPrincipal user) =>
        Keep(user, role => role != AppRoles.Stakeholder);

    private static ClaimsPrincipal Keep(ClaimsPrincipal user, Func<string, bool> keep) =>
        new(user.Identities.Select(source =>
        {
            var identity = source.Clone();
            foreach (var claim in identity.FindAll(identity.RoleClaimType).Where(c => !keep(c.Value)).ToArray())
                identity.RemoveClaim(claim);
            return identity;
        }));
}
