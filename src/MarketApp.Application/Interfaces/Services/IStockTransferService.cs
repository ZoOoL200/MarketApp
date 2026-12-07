using MarketApp.Application.Common.Results;
using MarketApp.Application.DTOs.StockTransfers;

namespace MarketApp.Application.Interfaces.Services;

public interface IStockTransferService
{
    Task<MarketApp.Application.Common.PagedResult<StockTransferDto>> GetPageAsync(MarketApp.Application.DTOs.Sales.PageQuery page, CancellationToken ct = default);

    Task<StockTransferResult> CreateAsync(
        CreateStockTransferDto request,
        CancellationToken cancellationToken = default);

    Task<StockTransferDto?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<StockTransferResult> ShipAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<StockTransferResult> ReceiveAsync(
        Guid id,
        Guid actorUserId,
        CancellationToken cancellationToken = default);

    Task<StockTransferResult> ReceiveAsync(
        Guid id,
        Guid actorUserId,
        ReceiveStockTransferDto? receipt,
        CancellationToken cancellationToken = default);

    Task<StockTransferResult> CancelAsync(
        Guid id,
        CancellationToken cancellationToken = default);
    Task<StockTransferResult> RequestReturnAsync(
        Guid id,
        RequestStockTransferReturnDto request,
        CancellationToken cancellationToken = default);

    Task<StockTransferResult> ConfirmReturnAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
