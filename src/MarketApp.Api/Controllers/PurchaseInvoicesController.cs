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
    Roles = AppRoles.Stakeholder + "," + AppRoles.PurchasingManager)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class PurchaseInvoicesController : ControllerBase
{
    private readonly IPurchaseInvoiceService _purchaseService;

    public PurchaseInvoicesController(
        IPurchaseInvoiceService purchaseService)
    {
        _purchaseService = purchaseService;
    }

    [HttpGet]
    [ProducesResponseType(
        typeof(PagedResult<PurchaseInvoiceDto>),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PurchaseInvoiceDto>>> List(
        [FromQuery] PurchaseInvoiceQueryDto query,
        CancellationToken ct)
    {
        return Ok(await _purchaseService.GetPageAsync(query, ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<PurchaseInvoiceDto>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var invoice = await _purchaseService.GetByIdAsync(
            id,
            cancellationToken);

        if (invoice is null)
        {
            return NotFound();
        }

        return Ok(invoice);
    }

    [HttpPost]
    [Authorize(
        Policy = "AuthenticatedUser",
        Roles = AppRoles.PurchasingManager)]
    public async Task<ActionResult<PurchaseInvoiceDto>> Create(
        [FromBody] CreatePurchaseInvoiceDto request,
        CancellationToken cancellationToken)
    {
        var result = await _purchaseService.CreateAsync(
            request,
            cancellationToken);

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

        return Ok(result.Invoice);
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