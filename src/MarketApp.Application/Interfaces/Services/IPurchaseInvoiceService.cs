using MarketApp.Application.Common;
using MarketApp.Application.Common.Results;
using MarketApp.Application.DTOs.Purchases;

namespace MarketApp.Application.Interfaces.Services;

public interface IPurchaseInvoiceService
{
    Task<PagedResult<PurchaseInvoiceDto>> GetPageAsync(
        PurchaseInvoiceQueryDto query,
        CancellationToken ct = default);

    Task<PurchaseInvoiceResult> CreateAsync(
        CreatePurchaseInvoiceDto request,
        CancellationToken cancellationToken = default,
        Guid? financeCreatorId = null);

    Task<PurchaseInvoiceDto?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<PurchaseInvoiceResult> ReceiveAsync(Guid id, Guid actorUserId, CancellationToken cancellationToken = default)
        => ReceiveAsync(id, actorUserId, null, cancellationToken);

    Task<PurchaseInvoiceResult> ReceiveAsync(Guid id, Guid actorUserId, ReceivePurchaseInvoiceDto? request, CancellationToken cancellationToken = default);

    Task<PurchaseInvoiceResult> CloseShortageAsync(Guid id, Guid actorUserId, ClosePurchaseShortageDto request, CancellationToken cancellationToken = default);

    Task<PurchaseInvoiceResult> PostAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}