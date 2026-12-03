using System.Security.Claims;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketApp.Api.Controllers;

[ApiController, Route("api/sales-reports")]
[Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.BranchManager + "," + AppRoles.FinanceManager)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SalesReportsController(SalesActivityReports reports) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private bool Finance => User.IsInRole(AppRoles.FinanceManager);
    [HttpGet("branches")]
    public Task<List<ReportChoice>> Branches(CancellationToken ct) => reports.OptionsAsync(Actor, Finance, ct);
    [HttpGet("{branchId:guid}")]
    public Task<SalesActivityReport> Read(Guid branchId, [FromQuery] DateOnly date,
        [FromQuery] string period, CancellationToken ct) => reports.ReadAsync(Actor, Finance, branchId, date, period, ct);
}
