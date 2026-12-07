using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace MarketApp.Api.Controllers;
[ApiController, Route("api/branches/{branchId:guid}/expenses")]
[Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager + "," + AppRoles.BranchManager)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class BranchExpensesController(IAccountingService service, IAccountingQueries queries, IBranchAccessService access, ISalesQueries sales) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private async Task<bool> IsBranchManagerAsync(Guid branchId, CancellationToken ct)
        => User.IsInRole(AppRoles.BranchManager) && await sales.IsAssignedUserAsync(branchId, Actor, AppRoles.BranchManager, ct)
           && await access.CanAccessAsync(User, branchId, ct);
    [HttpGet, ProducesResponseType(typeof(PagedResult<ExpenseDto>), 200)]
    public async Task<IActionResult> List(Guid branchId, [FromQuery] PageQuery page, CancellationToken ct)
    {
        var finance = User.IsInRole(AppRoles.FinanceManager);
        if (!finance && !await IsBranchManagerAsync(branchId, ct)) return Forbid();
        return Ok(await queries.ExpensesAsync(branchId, page, finance, ct));
    }
    // BR-EXP-01: the branch manager records branch expenses directly, without approval (web or cashier app).
    [HttpPost, ProducesResponseType(typeof(ExpenseDto), 200)]
    public async Task<IActionResult> Create(Guid branchId, CreateExpenseDto request, CancellationToken ct)
    {
        if (!User.IsInRole(AppRoles.FinanceManager) && !await IsBranchManagerAsync(branchId, ct)) return Forbid();
        return Ok(await service.CreateExpenseAsync(branchId, Actor, request, ct));
    }
    // BR-EXP-02/09: the owner turns a manager's expense into his personal withdrawal.
    [HttpPost("{expenseId:guid}/convert-to-withdrawal"), Authorize(Roles = AppRoles.FinanceManager), ProducesResponseType(typeof(ExpenseDto), 200)]
    public async Task<IActionResult> Convert(Guid branchId, Guid expenseId, ConvertExpenseDto request, CancellationToken ct)
        => Ok(await service.ConvertExpenseAsync(branchId, expenseId, Actor, request, ct));
    [HttpPost("{expenseId:guid}/void"), Authorize(Roles = AppRoles.FinanceManager), ProducesResponseType(typeof(ExpenseDto), 200)]
    public async Task<IActionResult> Void(Guid branchId, Guid expenseId, VoidExpenseDto request, CancellationToken ct)
    {
        if (!User.IsInRole(AppRoles.FinanceManager) && !await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        var db = HttpContext.RequestServices.GetRequiredService<MarketApp.Infrastructure.Persistence.AppDbContext>();
        if (db.BranchExpenses.Any(e => e.Id == expenseId && e.BranchId == branchId &&
            db.BranchRequests.Any(r => r.Id == e.ClientExpenseId && r.Kind == "Damage")))
            return Conflict();
        return Ok(await service.VoidExpenseAsync(branchId, expenseId, Actor, request, ct));
    }
}

// BR-EXP-08: one register of every expense, branch-charged and owner-charged together.
[ApiController, Route("api/expenses")]
[Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ExpenseRegisterController(IAccountingQueries queries) : ControllerBase
{
    [HttpGet, ProducesResponseType(typeof(PagedResult<ExpenseRegisterRowDto>), 200)]
    public async Task<IActionResult> List([FromQuery] ExpenseRegisterQuery query, CancellationToken ct) => Ok(await queries.ExpenseRegisterAsync(query, ct));
}
