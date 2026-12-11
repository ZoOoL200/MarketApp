using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Application.Persistence.Contracts;
using MarketApp.Domain.Entity.Finance;
namespace MarketApp.Application.Services;

// BR-PRF-11 month close. Months follow Sudan time, like receipts and reports.
public static class MonthLock
{
    public static DateTime MonthStartUtc(int year, int month) =>
        TimeZoneInfo.ConvertTimeToUtc(new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Unspecified), SaleReceiptNumber.BranchZone);

    public static async Task<DateTime?> LockedBeforeAsync(IUnitOfWork work, CancellationToken ct)
    {
        var all = await work.MonthCloses.GetAllAsync(cancellationToken: ct);
        return all.Count == 0 ? null : all.Max(m => m.PeriodEndUtc);
    }

    // Refuses anything dated inside a closed month.
    public static async Task EnsureOpenAsync(IUnitOfWork work, DateTime atUtc, CancellationToken ct)
    {
        if (await LockedBeforeAsync(work, ct) is DateTime locked && atUtc < locked)
            throw new ConflictException(Closed(atUtc));
    }

    public static string Closed(DateTime atUtc)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(atUtc, SaleReceiptNumber.BranchZone);
        return $"شهر {local:MM/yyyy} مقفل. سجّل التصحيح في الشهر الحالي.";
    }

    public static MonthCloseDto ToDto(MonthClose m) => new(m.Id, m.Year, m.Month, m.PeriodEndUtc, m.ClosedByUserId, m.ClosedAtUtc, m.Note);

    public static async Task<MonthCloseStatusDto> StatusAsync(IUnitOfWork work, DateTime nowUtc, CancellationToken ct)
    {
        var closed = (await work.MonthCloses.GetAllAsync(cancellationToken: ct)).OrderBy(m => m.Year).ThenBy(m => m.Month).ToList();
        var (year, month) = Next(closed, nowUtc);
        var end = MonthEnd(year, month);
        var closableAt = end.AddDays(1);
        return new(closed.Select(ToDto).ToList(), closed.Count == 0 ? null : closed.Max(m => m.PeriodEndUtc), year, month, nowUtc >= closableAt, closableAt);
    }

    private static DateTime MonthEnd(int year, int month) => month == 12 ? MonthStartUtc(year + 1, 1) : MonthStartUtc(year, month + 1);

    // After the last closed month; with none yet, the month before the current one.
    private static (int Year, int Month) Next(List<MonthClose> closed, DateTime nowUtc)
    {
        if (closed.Count > 0) { var last = closed[^1]; return last.Month == 12 ? (last.Year + 1, 1) : (last.Year, last.Month + 1); }
        var local = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, SaleReceiptNumber.BranchZone);
        return local.Month == 1 ? (local.Year - 1, 12) : (local.Year, local.Month - 1);
    }

    public static async Task<MonthCloseDto> CloseAsync(IUnitOfWork work, Guid actorId, CloseMonthDto request, CancellationToken ct)
    {
        if (actorId == Guid.Empty || request.Year is < 2000 or > 2099 || request.Month is < 1 or > 12)
            throw new RequestException(400, "اختر شهراً صحيحاً.");
        await using var transaction = await work.BeginSerializableAsync(ct);
        var now = DateTime.UtcNow;
        var existing = await work.MonthCloses.FindAsync(m => m.Year == request.Year && m.Month == request.Month, cancellationToken: ct);
        if (existing is not null) return ToDto(existing); // A retry of the same close.
        var closed = (await work.MonthCloses.GetAllAsync(cancellationToken: ct)).OrderBy(m => m.Year).ThenBy(m => m.Month).ToList();
        if (closed.Count > 0)
        {
            var (y, m) = Next(closed, now);
            if ((request.Year, request.Month) != (y, m))
                throw new ConflictException($"أقفل الأشهر بالترتيب: الشهر التالي هو {m:D2}/{y}.");
        }
        var end = MonthEnd(request.Year, request.Month);
        if (now < end.AddDays(1)) throw new ConflictException("يُقفل الشهر بعد انتهائه بيوم كامل على الأقل.");
        var row = new MonthClose { Year = request.Year, Month = request.Month, PeriodEndUtc = end, ClosedByUserId = actorId,
            ClosedAtUtc = now, Note = request.Note?.Trim() ?? "" };
        await work.MonthCloses.AddAsync(row, ct);
        await work.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return ToDto(row);
    }
}
