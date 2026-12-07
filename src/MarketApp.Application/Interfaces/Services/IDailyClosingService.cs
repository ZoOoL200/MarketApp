using MarketApp.Application.Common;
using MarketApp.Application.DTOs.Sales;

namespace MarketApp.Application.Interfaces.Services;

public interface IDailyClosingService
{
    Task<DailyClosingPreviewDto> PreviewAsync(Guid branchId, CancellationToken ct = default);
    Task<(bool AlreadyProcessed, DailyClosingDto Closing)> SubmitAsync(Guid branchId, Guid actorId, SubmitDailyClosingDto request, CancellationToken ct = default);
    Task<DailyClosingDto> ConfirmAsync(Guid closingId, Guid actorId, ConfirmDailyClosingDto request, CancellationToken ct = default);
    Task<DailyClosingDto?> GetAsync(Guid closingId, CancellationToken ct = default);
    Task<PagedResult<DailyClosingDto>> ListAsync(Guid? branchId, DailyClosingQuery query, CancellationToken ct = default);
    Task<decimal> SetCashFloatAsync(Guid branchId, SetCashFloatDto request, CancellationToken ct = default);
}
