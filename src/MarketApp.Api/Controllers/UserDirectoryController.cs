using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.DTOs.Users;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace MarketApp.Api.Controllers;
[ApiController,Route("api"),ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class UserDirectoryController(IPortalQueries queries,IBranchAccessService access):ControllerBase
{
    [HttpGet("admin/stakeholders"),Authorize(Policy="AuthenticatedUser",Roles=AppRoles.SystemAdmin)]
    public async Task<ActionResult<PagedResult<UserDetailsDto>>> Stakeholders([FromQuery]PageQuery page,CancellationToken ct)=>Ok(await queries.UsersAsync(page,true,ct));
    [HttpGet("branches/{branchId:guid}/staff"),Authorize(Policy="AuthenticatedUser",Roles=AppRoles.FinanceManager+","+AppRoles.BranchManager)]
    public async Task<ActionResult<IReadOnlyList<StaffLookupDto>>> Staff(Guid branchId,CancellationToken ct){if(!User.IsInRole(AppRoles.FinanceManager)&&!await access.CanAccessAsync(User,branchId,ct))return Forbid();return Ok(await queries.StaffAsync(branchId,ct));}
    // Finance screens (approvals, branch monitoring, sales) name the manager of each branch.
    [HttpGet("finance/branch-managers"),Authorize(Policy="AuthenticatedUser",Roles=AppRoles.FinanceManager)]
    public async Task<ActionResult<IReadOnlyList<BranchManagerDto>>> BranchManagers(CancellationToken ct)=>Ok(await queries.BranchManagersAsync(ct));
}
