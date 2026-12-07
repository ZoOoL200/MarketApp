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
    Task<DailyClosingDto> ReturnAsync(Guid closingId, Guid actorId, ReturnDailyClosingDto request, CancellationToken ct = default);
    Task<HeldCashMovementDto> ReleaseHeldCashAsync(Guid branchId, Guid actorId, ReleaseHeldCashDto request, CancellationToken ct = default);
    Task<PagedResult<HeldCashMovementDto>> HeldCashAsync(Guid branchId, PageQuery page, CancellationToken ct = default);
    Task<decimal> SetCashFloatAsync(Guid branchId, SetCashFloatDto request, CancellationToken ct = default);
}
