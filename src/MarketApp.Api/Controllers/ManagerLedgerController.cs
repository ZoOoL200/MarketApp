using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Infrastructure.Persistence;
using MarketApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Controllers;
[ApiController,Route("api/manager-ledger")]
[Authorize(Policy="AuthenticatedUser",Roles=AppRoles.FinanceManager+","+AppRoles.BranchManager)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class ManagerLedgerController(AppDbContext db,ManagerLedgerService ledger):ControllerBase
{
    private Guid Actor=>Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private bool Manage=>User.IsInRole(AppRoles.FinanceManager);
    // BR-PRF-08: the branch manager sees his balance at any time, also before the first settlement.
    private IQueryable<MarketApp.Domain.Entity.Main.Branch> OwnBranches=>db.Branches.Where(b=>
        db.UserBranchAssignments.Any(a=>a.BranchId==b.Id&&a.UserId==Actor)&&User.IsInRole(AppRoles.BranchManager)&&
        (db.BranchFinanceAccounts.Any(a=>a.BranchId==b.Id&&a.ManagerUserId==Actor)||!db.BranchFinanceAccounts.Any(a=>a.BranchId==b.Id)));
    private async Task<bool> Read(Guid id,CancellationToken ct)=>Manage||await OwnBranches.AnyAsync(b=>b.Id==id,ct);
    [HttpGet("branches")]
    public async Task<IActionResult> Branches(CancellationToken ct)=>Ok(await (Manage?db.Branches:OwnBranches).AsNoTracking()
        .OrderBy(b=>b.Name).Select(b=>new FinanceChoice(b.Id,b.Name)).ToListAsync(ct));
    [HttpGet("{branchId:guid}")]
    public async Task<IActionResult> Account(Guid branchId,CancellationToken ct)=>await Read(branchId,ct)?Ok(await ledger.AccountAsync(branchId,ct)):Forbid();
    [HttpGet("{branchId:guid}/operations/{operationId:guid}")]
    public async Task<IActionResult> Operation(Guid branchId,Guid operationId,CancellationToken ct)
    {
        if(!await Read(branchId,ct))return Forbid();
        var entry=await db.ManagerLedgerEntries.AsNoTracking().SingleOrDefaultAsync(x=>x.BranchId==branchId&&x.ClientOperationId==operationId,ct);
        return Ok(new ManagerOperationStatusDto(entry is null?null:ManagerLedgerService.ToDto(entry)));
    }
    [HttpGet("{branchId:guid}/managers")]
    public async Task<IActionResult> Managers(Guid branchId,CancellationToken ct)=>Manage?Ok(await ledger.ManagersAsync(branchId,ct)):Forbid();
    [HttpGet("{branchId:guid}/entries")]
    public async Task<IActionResult> Entries(Guid branchId,[FromQuery]PageQuery page,CancellationToken ct)=>await Read(branchId,ct)?Ok(await ledger.EntriesAsync(branchId,page,ct)):Forbid();
    [HttpPost("{branchId:guid}/preview")]
    public async Task<IActionResult> Preview(Guid branchId,SettlementRequest r,CancellationToken ct)=>Manage?Ok(await ledger.PreviewAsync(branchId,r,ct)):Forbid();
    [HttpPost("{branchId:guid}/settlements")]
    public async Task<IActionResult> Settle(Guid branchId,SettlementRequest r,CancellationToken ct)=>Manage?Ok(await ledger.SettleAsync(branchId,Actor,r,ct)):Forbid();
    [HttpPost("{branchId:guid}/payments")]
    public async Task<IActionResult> Pay(Guid branchId,ManagerPaymentRequest r,CancellationToken ct)=>Manage?Ok(await ledger.PayAsync(branchId,Actor,r,ct)):Forbid();
    [HttpPost("{branchId:guid}/payments/{entryId:guid}/reverse")]
    public async Task<IActionResult> Reverse(Guid branchId,Guid entryId,ReversePaymentRequest r,CancellationToken ct)=>Manage?Ok(await ledger.ReverseAsync(branchId,entryId,Actor,r,ct)):Forbid();
}
