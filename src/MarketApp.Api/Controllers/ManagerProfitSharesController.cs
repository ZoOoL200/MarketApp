using MarketApp.Application.Common.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace MarketApp.Api.Controllers;
[ApiController, Route("api/branches/{branchId:guid}/manager-profit-shares"), Authorize(Policy="AuthenticatedUser", Roles=AppRoles.FinanceManager)]
public sealed class ManagerProfitSharesController : ControllerBase
{
    [HttpGet, HttpPost, ProducesResponseType(typeof(ProblemDetails), 410)]
    public IActionResult Retired() => Problem(statusCode: 410,
        detail: "Custom percentage sharing is retired. Use /api/manager-ledger for the fixed one-third entitlement and manager payments.");
}
