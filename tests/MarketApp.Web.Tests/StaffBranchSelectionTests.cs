using MarketApp.Application.Common.Security;
using MarketApp.Web.Services;

namespace MarketApp.Web.Tests;

public class StaffBranchSelectionTests
{
    [Theory]
    [InlineData(AppRoles.Seller, AppRoles.BranchManager)]
    [InlineData(AppRoles.BranchManager, AppRoles.Seller)]
    public void RemovingLastBranchRoleDiscardsSelectionEvenIfRoleIsAddedBack(string first, string second)
    {
        var form = new StaffBranchSelection();
        var id = Guid.NewGuid();
        form.SelectRole(AppRoles.SystemAuditor, true);
        form.SelectBranch(id, true);
        Assert.False(form.NeedsBranches);
        Assert.Empty(form.Branches);

        form.SelectRole(first, true);
        form.SelectBranch(id, true);
        form.SelectRole(second, true);
        form.SelectRole(first, false);
        Assert.True(form.NeedsBranches);
        Assert.Contains(id, form.Branches);

        form.SelectRole(second, false);
        Assert.False(form.NeedsBranches);
        Assert.Empty(form.Branches);
        Assert.Contains(AppRoles.SystemAuditor, form.Roles);
        form.SelectRole(first, true);
        Assert.Empty(form.Branches);
    }
}
