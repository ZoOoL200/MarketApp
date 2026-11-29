using MarketApp.Application.Common.Security;

namespace MarketApp.Web.Services;

public sealed class StaffBranchSelection
{
    private readonly HashSet<string> roles = [];
    private readonly HashSet<Guid> branches = [];

    public IReadOnlySet<string> Roles => roles;
    public IReadOnlySet<Guid> Branches => branches;
    public bool NeedsBranches => HasBranchRole(roles);

    public static bool HasBranchRole(IEnumerable<string> roles) =>
        roles.Any(r => r is AppRoles.BranchManager or AppRoles.Seller);

    public void SelectRole(string role, bool selected)
    {
        if (selected) roles.Add(role);
        else roles.Remove(role);

        if (!NeedsBranches) branches.Clear();
    }

    public void SelectBranch(Guid id, bool selected)
    {
        if (NeedsBranches && selected) branches.Add(id);
        else branches.Remove(id);
    }
}
