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
public sealed class BranchExpensesController(IAccountingService service, IAccountingQueries queries, IBranchAccessService access) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    [HttpGet, ProducesResponseType(typeof(PagedResult<ExpenseDto>), 200)]
    public async Task<IActionResult> List(Guid branchId, [FromQuery] PageQuery page, CancellationToken ct)
    {
        if (!User.IsInRole(AppRoles.FinanceManager) && !await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        return Ok(await queries.ExpensesAsync(branchId, page, ct));
    }
    [HttpPost, Authorize(Roles = AppRoles.FinanceManager), ProducesResponseType(typeof(ExpenseDto), 200)]
    public async Task<IActionResult> Create(Guid branchId, CreateExpenseDto request, CancellationToken ct)
    {
        if (!User.IsInRole(AppRoles.FinanceManager) && !await access.CanAccessAsync(User, branchId, ct)) return Forbid();
        return Ok(await service.CreateExpenseAsync(branchId, Actor, request, ct));
    }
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
