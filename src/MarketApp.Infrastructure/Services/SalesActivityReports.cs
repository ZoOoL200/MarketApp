using System.Data;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Application.Services;
using MarketApp.Domain.Entity.Main;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Infrastructure.Services;

public sealed class SalesActivityReports(AppDbContext db)
{
    private IQueryable<Branch> Branches(Guid actor, bool finance) => db.Branches.AsNoTracking()
        .Where(b => finance || (b.IsActive && db.UserBranchAssignments.Any(a =>
            a.BranchId == b.Id && a.UserId == actor && a.User.IsActive)));

    public Task<List<ReportChoice>> OptionsAsync(Guid actor, bool finance, CancellationToken ct) =>
        Branches(actor, finance).OrderBy(b => b.Name).ThenBy(b => b.Id)
            .Select(b => new ReportChoice(b.Id, b.Name)).ToListAsync(ct);

    private static DateTime StartUtc(DateOnly date) => TimeZoneInfo.ConvertTimeToUtc(
        date.ToDateTime(TimeOnly.MinValue), SaleReceiptNumber.BranchZone);

    public async Task<SalesActivityReport> ReadAsync(Guid actor, bool finance, Guid branchId,
        DateOnly date, string period, CancellationToken ct)
    {
        if (period is not ("day" or "month") || date.Year is < 2000 or > 2099)
            throw new RequestException(400, "اختر يوماً أو شهراً بين 2000 و2099.");
        var first = period == "day" ? date : new DateOnly(date.Year, date.Month, 1);
        var end = period == "day" ? first.AddDays(1) : first.AddMonths(1);
        var since = StartUtc(first);
        var until = StartUtc(end);
        await using var snapshot = await db.Database.BeginTransactionAsync(
            db.Database.IsNpgsql() ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct);
        var branch = await Branches(actor, finance).SingleOrDefaultAsync(b => b.Id == branchId, ct)
            ?? throw new RequestException(finance ? 404 : 403, "الفرع غير متاح لهذا الحساب.");
        var days = Enumerable.Range(0, end.DayNumber - first.DayNumber)
            .Select(i => new SalesDay(first.AddDays(i), 0, 0, 0, 0)).ToArray();

        // Each projected row is one document, including invoices fulfilled from two locations.
        var sales = db.SalesInvoices.Where(s => s.BranchId == branchId && s.SoldAtUtc >= since && s.SoldAtUtc < until)
            .Select(s => new { At = s.SoldAtUtc, Amount = s.Lines.Sum(l => l.Quantity * l.SellingUnitPrice) });
        await foreach (var sale in sales.AsAsyncEnumerable().WithCancellation(ct))
        {
            int i = SaleReceiptNumber.BusinessDay(sale.At).DayNumber - first.DayNumber;
            var day = days[i];
            days[i] = day with { SalesCount = day.SalesCount + 1, GrossSdg = day.GrossSdg + sale.Amount };
        }
        var refunds = db.SalesReturns.Where(r => r.BranchId == branchId && r.CreatedAtUtc >= since && r.CreatedAtUtc < until)
            .Select(r => new { At = r.CreatedAtUtc, Amount = r.Lines.Sum(l => l.Quantity * l.SalesInvoiceLine.SellingUnitPrice) });
        await foreach (var refund in refunds.AsAsyncEnumerable().WithCancellation(ct))
        {
            int i = SaleReceiptNumber.BusinessDay(refund.At).DayNumber - first.DayNumber;
            var day = days[i];
            days[i] = day with { ReturnsCount = day.ReturnsCount + 1, RefundsSdg = day.RefundsSdg + refund.Amount };
        }
        return new(branch.Name, first, end.AddDays(-1), days);
    }
}
