using System.Security.Claims;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Purchases;
using MarketApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketApp.Api.Controllers;

// BR-PUR-07/08/09/11: corrections are finance only; supplier balances are visible to finance and purchasing.
[ApiController]
[Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager + "," + AppRoles.PurchasingManager)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PurchaseSettlementController(PurchaseSettlementService service) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpPost("api/purchase-invoices/{invoiceId:guid}/corrections"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
    [ProducesResponseType(typeof(PurchaseCorrectionDto), 201), ProducesResponseType(typeof(PurchaseCorrectionDto), 200)]
    public async Task<IActionResult> Correct(Guid invoiceId, CreatePurchaseCorrectionDto request, CancellationToken ct)
    {
        var (replayed, value) = await service.CorrectAsync(invoiceId, Actor, request, ct);
        return replayed ? Ok(value) : StatusCode(201, value);
    }

    // Ahmed 2026-12-08: the supplier confirmed it will not send the rest of a short delivery, so finance closes it and the
    // invoice counts only what arrived. Lives with the corrections because it is the same finance decision on a received invoice.
    [HttpPost("api/purchase-invoices/{invoiceId:guid}/close-shortage"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
    [ProducesResponseType(typeof(PurchaseInvoiceDto), 200)]
    public async Task<IActionResult> CloseShortage(Guid invoiceId, ClosePurchaseShortageDto request,
        [FromServices] MarketApp.Application.Interfaces.Services.IPurchaseInvoiceService purchases, CancellationToken ct)
    {
        var result = await purchases.CloseShortageAsync(invoiceId, Actor, request, ct);
        return result.Status switch
        {
            MarketApp.Application.Common.Results.PurchaseInvoiceResultStatus.Success => Ok(result.Invoice),
            MarketApp.Application.Common.Results.PurchaseInvoiceResultStatus.NotFound => Problem(statusCode: 404, detail: result.Error),
            MarketApp.Application.Common.Results.PurchaseInvoiceResultStatus.InvalidRequest => Problem(statusCode: 400, detail: result.Error),
            _ => Problem(statusCode: 409, detail: result.Error)
        };
    }

    [HttpGet("api/purchase-invoices/{invoiceId:guid}/corrections"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
    [ProducesResponseType(typeof(IReadOnlyList<PurchaseCorrectionDto>), 200)]
    public async Task<IActionResult> Corrections(Guid invoiceId, CancellationToken ct) => Ok(await service.CorrectionsAsync(invoiceId, ct));

    [HttpGet("api/suppliers/{supplierId:guid}/balance"), ProducesResponseType(typeof(SupplierBalanceDto), 200)]
    public async Task<IActionResult> Balance(Guid supplierId, CancellationToken ct) => Ok(await service.BalanceAsync(supplierId, ct));

    [HttpGet("api/suppliers/{supplierId:guid}/payments"), ProducesResponseType(typeof(IReadOnlyList<SupplierPaymentDto>), 200)]
    public async Task<IActionResult> Payments(Guid supplierId, CancellationToken ct) => Ok(await service.PaymentsAsync(supplierId, ct));

    [HttpPost("api/suppliers/{supplierId:guid}/payments"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
    [ProducesResponseType(typeof(SupplierPaymentDto), 201), ProducesResponseType(typeof(SupplierPaymentDto), 200)]
    public async Task<IActionResult> Pay(Guid supplierId, CreateSupplierPaymentDto request, CancellationToken ct)
    {
        var (replayed, value) = await service.PayAsync(supplierId, Actor, request, ct);
        return replayed ? Ok(value) : StatusCode(201, value);
    }

    [HttpPost("api/suppliers/{supplierId:guid}/payments/{paymentId:guid}/void"), Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.FinanceManager)]
    [ProducesResponseType(typeof(SupplierPaymentDto), 200)]
    public async Task<IActionResult> Void(Guid supplierId, Guid paymentId, VoidSupplierPaymentDto request, CancellationToken ct)
        => Ok(await service.VoidPaymentAsync(supplierId, paymentId, Actor, request, ct));
}
