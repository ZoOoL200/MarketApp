using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Results;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Purchases;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketApp.Api.Controllers;

[ApiController]
[Route("api/purchase-invoices")]
[Authorize(
    Policy = "AuthenticatedUser",
    Roles = AppRoles.Stakeholder + "," + AppRoles.PurchasingManager + "," + AppRoles.WarehouseOperator)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class PurchaseInvoicesController : ControllerBase
{
    private readonly IPurchaseInvoiceService _purchaseService;
    private readonly IInventoryLocationService _locations;

    public PurchaseInvoicesController(
        IPurchaseInvoiceService purchaseService, IInventoryLocationService locations)
    {
        _purchaseService = purchaseService; _locations = locations;
    }

    [HttpGet]
    [ProducesResponseType(
        typeof(PagedResult<PurchaseInvoiceDto>),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PurchaseInvoiceDto>>> List(
        [FromQuery] PurchaseInvoiceQueryDto query,
        CancellationToken ct)
    {
        if (!User.IsInRole(AppRoles.Stakeholder)) query.CentralOnly = true;
        var p=await _purchaseService.GetPageAsync(query,ct);
        return Ok(HideCosts?p with {Items=p.Items.Select(Observer).ToList()}:p);
    }

    // BR-FIN-02: the last rate used for this currency, to prefill a new invoice.
    [HttpGet("rate-suggestion")]
    [Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.PurchasingManager)]
    public async Task<ActionResult<PurchaseRateSuggestion>> SuggestRate(
        [FromQuery] string currency,
        [FromServices] MarketApp.Infrastructure.Services.PurchaseCurrencyService rates,
        CancellationToken cancellationToken)
        => Ok(await rates.SuggestRateAsync(currency, cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<PurchaseInvoiceDto>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var invoice = await _purchaseService.GetByIdAsync(
            id,
            cancellationToken);

        if (invoice is null || (!User.IsInRole(AppRoles.Stakeholder) && (await _locations.GetByIdAsync(invoice.InventoryLocationId, cancellationToken))?.BranchId is not null))
        {
            return NotFound();
        }

        return Ok(HideCosts?Observer(invoice):invoice);
    }

    private bool HideCosts => !User.IsInRole(AppRoles.PurchasingManager) && !User.IsInRole(AppRoles.FinanceManager);
    private static PurchaseInvoiceDto Observer(PurchaseInvoiceDto i)=>i with { TotalAmount=null, TotalUsd=null, CurrencyPerUsd=null, FinanceReviewReason=null,
        Lines=i.Lines.Select(l=>l with {UnitCost=null,LineAmount=null,UnitCostUsd=null,LineAmountUsd=null}).ToList() };
    [HttpPost]
    [Authorize(
        Policy = "AuthenticatedUser",
        Roles = AppRoles.PurchasingManager)]
    public async Task<ActionResult<PurchaseInvoiceDto>> Create(
        [FromBody] CreatePurchaseInvoiceDto request,
        CancellationToken cancellationToken)
    {
        Guid? financeCreator = User.IsInRole(AppRoles.FinanceManager)
            && Guid.TryParse(User.FindFirstValue(System.Security.Claims.ClaimTypes.NameIdentifier), out var actor) ? actor : null;
        var result = await _purchaseService.CreateAsync(
            request,
            cancellationToken,
            financeCreator);

        if (result.Status != PurchaseInvoiceResultStatus.Success)
        {
            return Failure(result);
        }

        var invoice = result.Invoice!;

        return CreatedAtAction(
            nameof(GetById),
            new { id = invoice.Id },
            invoice);
    }

    [HttpPost("{id:guid}/post")]
    [Authorize(
        Policy = "AuthenticatedUser",
        Roles = AppRoles.PurchasingManager)]
    public async Task<ActionResult<PurchaseInvoiceDto>> PostInvoice(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await _purchaseService.PostAsync(
            id,
            cancellationToken);

        if (result.Status != PurchaseInvoiceResultStatus.Success)
        {
            return Failure(result);
        }

        return Ok(HideCosts ? Observer(result.Invoice!) : result.Invoice);
    }

    [HttpPost("{id:guid}/receive")]
    [Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.WarehouseOperator)]
    public async Task<ActionResult<PurchaseInvoiceDto>> Receive(Guid id, [FromBody] ReceivePurchaseInvoiceDto? request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var actor)) return Unauthorized();
        var invoice = await _purchaseService.GetByIdAsync(id, cancellationToken);
        if (invoice is null || (await _locations.GetByIdAsync(invoice.InventoryLocationId, cancellationToken))?.BranchId is not null) return NotFound();
        var result = await _purchaseService.ReceiveAsync(id, actor, request, cancellationToken);
        return result.Status == PurchaseInvoiceResultStatus.Success ? Ok(HideCosts ? Observer(result.Invoice!) : result.Invoice) : Failure(result);
    }

    private ObjectResult Failure(PurchaseInvoiceResult result)
    {
        var statusCode = result.Status switch
        {
            PurchaseInvoiceResultStatus.NotFound =>
                StatusCodes.Status404NotFound,

            PurchaseInvoiceResultStatus.InvalidRequest =>
                StatusCodes.Status400BadRequest,

            PurchaseInvoiceResultStatus.Conflict =>
                StatusCodes.Status409Conflict,

            _ => throw new InvalidOperationException(
                "Unexpected purchase invoice result.")
        };

        return Problem(
            statusCode: statusCode,
            title: "Purchase operation could not be completed.",
            detail: result.Error);
    }
}