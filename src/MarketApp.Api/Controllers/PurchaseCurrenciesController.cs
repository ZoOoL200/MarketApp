using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Purchases;
using MarketApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketApp.Api.Controllers;

// BR-FIN-02: the list of supplier invoice currencies is data, so new currencies need no code change.
[ApiController, Route("api/purchase-currencies")]
[Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.Stakeholder + "," + AppRoles.PurchasingManager + "," + AppRoles.FinanceManager)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PurchaseCurrenciesController(PurchaseCurrencyService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PurchaseCurrencyDto>>> List([FromQuery] bool includeInactive, CancellationToken ct)
        => Ok(await service.CurrenciesAsync(!includeInactive, ct));

    // Add a currency, rename it, or pause / resume it. Finance owns exchange decisions.
    [HttpPut, Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
    public async Task<ActionResult<PurchaseCurrencyDto>> Save(SavePurchaseCurrencyDto request, CancellationToken ct)
        => Ok(await service.SaveCurrencyAsync(request, ct));
}
