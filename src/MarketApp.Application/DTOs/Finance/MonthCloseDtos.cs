using System.ComponentModel.DataAnnotations;
namespace MarketApp.Application.DTOs.Finance;

public sealed class CloseMonthDto
{
    [Range(2000, 2099)] public int Year { get; set; }
    [Range(1, 12)] public int Month { get; set; }
    [StringLength(500)] public string? Note { get; set; }
}
public record MonthCloseDto(Guid Id, int Year, int Month, DateTime PeriodEndUtc, Guid ClosedByUserId, DateTime ClosedAtUtc, string Note)
{
    // The 1/3 and 2/3 split fixed for every branch when the month was closed.
    public IReadOnlyList<MonthShareDto>? Shares { get; init; }
}
// NextYear/NextMonth: the month that can be closed next; CanCloseNext is false until one full day after it ends.
public record MonthCloseStatusDto(IReadOnlyList<MonthCloseDto> Closed, DateTime? LockedBeforeUtc, int NextYear, int NextMonth, bool CanCloseNext, DateTime NextClosableAtUtc);
