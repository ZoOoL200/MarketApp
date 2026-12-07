using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketApp.Api.Controllers;

// Finance overview across branches: held offline sales and cashier registers.
[ApiController]
[Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PendingSalesController(PendingSaleService pending, CashierRegisterService registers) : ControllerBase
{
    [HttpGet("api/pending-sales"), ProducesResponseType(typeof(IReadOnlyList<PendingOfflineSaleDto>), 200)]
    public async Task<IActionResult> List([FromQuery] string? status, CancellationToken ct) => Ok(await pending.ListAsync(null, status, ct));

    [HttpGet("api/registers"), ProducesResponseType(typeof(IReadOnlyList<CashierRegisterDto>), 200)]
    public async Task<IActionResult> Registers(CancellationToken ct) => Ok(await registers.ListAsync(null, ct));
}
