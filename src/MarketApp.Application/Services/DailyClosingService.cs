using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Application.Persistence.Contracts;
using MarketApp.Domain.Entity.Sales;
using MarketApp.Domain.Enums;

namespace MarketApp.Application.Services;

// BR-CLS-01..10. The branch manager counts the drawer and sends the day's money; the owner
// confirms receipt. A closing takes every record of the branch that no earlier closing took.
public sealed class DailyClosingService(IUnitOfWork work) : IDailyClosingService
{
    private static RequestException Invalid(string message) => new(400, message);
    private static void Validate(object value)
    {
        var errors = new List<ValidationResult>();
        if (!Validator.TryValidateObject(value, new ValidationContext(value), errors, true))
            throw Invalid(string.Join(" ", errors.Select(e => e.ErrorMessage)));
    }
    private static void Scale(decimal value, int digits)
    {
        if (decimal.Round(value, digits) != value) throw Invalid($"Use at most {digits} decimal places.");
    }
    private static string Hash(object value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    private sealed record Open(IReadOnlyList<SalesInvoice> Sales, IReadOnlyList<SalesReturn> Returns,
        IReadOnlyList<BranchExpense> Expenses, DailyClosingPreviewDto Amounts);

    private async Task<Open> OpenRecordsAsync(Guid branchId, bool track, CancellationToken ct)
    {
        var branch = await work.Branches.FindAsync(b => b.Id == branchId, cancellationToken: ct)
            ?? throw new RequestException(404, "Branch not found.");
        var sales = await work.SalesInvoices.GetAllAsync(i => i.BranchId == branchId && i.DailyClosingId == null,
            trackChanges: track, cancellationToken: ct);
        var returns = await work.SalesReturns.GetAllAsync(r => r.BranchId == branchId && r.DailyClosingId == null,
            trackChanges: track, cancellationToken: ct);
        // A voided expense never left the drawer, so it stays out of every closing.
        var expenses = await work.BranchExpenses.GetAllAsync(e => e.BranchId == branchId && e.PaidFromDrawer &&
            e.DailyClosingId == null && e.VoidedAtUtc == null, trackChanges: track, cancellationToken: ct);
        var cashSales = sales.Sum(s => s.CashAmountSdg);
        var bankakSales = sales.Sum(s => s.BankakAmountSdg);
        var cashRefunds = returns.Where(r => r.RefundMethod == PaymentMethod.Cash).Sum(r => r.RefundSdg);
        var bankakRefunds = returns.Where(r => r.RefundMethod == PaymentMethod.Bankak).Sum(r => r.RefundSdg);
        var drawerExpenses = expenses.Sum(e => e.Amount);
        // Approved manager withdrawals paid from the drawer arrive with the manager ledger (batch 3).
        const decimal drawerWithdrawals = 0m;
        var times = sales.Select(s => s.SoldAtUtc).Concat(returns.Select(r => r.CreatedAtUtc))
            .Concat(expenses.Select(e => e.OccurredAtUtc)).ToList();
        var amounts = new DailyClosingPreviewDto(branchId,
            times.Count == 0 ? null : times.Min(), times.Count == 0 ? null : times.Max(),
            sales.Count, returns.Count, expenses.Count,
            cashSales, bankakSales, cashRefunds, bankakRefunds, drawerExpenses, drawerWithdrawals, branch.CashFloatSdg,
            // BR-CLS-02: sales − refunds − drawer expenses − drawer withdrawals, split by where the money is.
            cashSales - cashRefunds - drawerExpenses - drawerWithdrawals,
            bankakSales - bankakRefunds);
        return new(sales, returns, expenses, amounts);
    }

    private static DailyClosingPreviewDto Amounts(DailyClosing c) => new(c.BranchId, c.FirstRecordAtUtc, c.LastRecordAtUtc,
        c.SalesCount, c.ReturnsCount, c.ExpensesCount, c.CashSalesSdg, c.BankakSalesSdg, c.CashRefundsSdg, c.BankakRefundsSdg,
        c.DrawerExpensesSdg, c.DrawerWithdrawalsSdg, c.CashFloatSdg, c.ExpectedCashSdg, c.ExpectedBankakSdg);

    public static DailyClosingDto ToDto(DailyClosing c) => new(c.Id, c.Number, c.ClientClosingId, c.BranchId,
        c.SubmittedByUserId, c.SubmittedAtUtc, Amounts(c), c.CountedCashSdg, c.CashDifferenceSdg, c.ManagerNote, c.Status,
        c.ConfirmedByUserId, c.ConfirmedAtUtc, c.ConfirmationNote);

    public async Task<DailyClosingPreviewDto> PreviewAsync(Guid branchId, CancellationToken ct = default)
        => (await OpenRecordsAsync(branchId, false, ct)).Amounts;

    public async Task<(bool AlreadyProcessed, DailyClosingDto Closing)> SubmitAsync(Guid branchId, Guid actorId,
        SubmitDailyClosingDto request, CancellationToken ct = default)
    {
        Validate(request); Scale(request.CountedCash, 2);
        if (request.ClientClosingId == Guid.Empty || actorId == Guid.Empty) throw Invalid("ClientClosingId is required.");
        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        var hash = Hash(new { branchId, actorId, request.ClientClosingId, request.CountedCash, note });
        for (var attempt = 0; ; attempt++)
        {
            try { return await SubmitOnceAsync(branchId, actorId, request, note, hash, ct); }
            // A sale posted while the drawer was being closed: retry so it lands in this closing or the next, never both.
            catch (Exception ex) when (attempt < 4 && work.IsRetryableSaleConflict(ex))
            {
                work.ClearRolledBackSale();
                await Task.Delay(Random.Shared.Next(5, 25) * (attempt + 1), ct);
            }
        }
    }

    private async Task<(bool, DailyClosingDto)> SubmitOnceAsync(Guid branchId, Guid actorId, SubmitDailyClosingDto request,
        string? note, string hash, CancellationToken ct)
    {
        await using var transaction = await work.BeginSerializableAsync(ct);
        var previous = await work.DailyClosings.FindAsync(c => c.BranchId == branchId && c.ClientClosingId == request.ClientClosingId,
            cancellationToken: ct);
        if (previous is not null)
        {
            if (previous.RequestHash != hash) throw new ConflictException("This client identifier was already used with different data or a different user.");
            return (true, ToDto(previous));
        }
        var branch = await work.Branches.FindAsync(b => b.Id == branchId && b.IsActive, cancellationToken: ct)
            ?? throw new ConflictException("Branch is missing or inactive.");
        var open = await OpenRecordsAsync(branchId, true, ct);
        var a = open.Amounts;
        var now = DateTime.UtcNow;
        var sequence = (await work.DailyClosings.GetAllAsync(c => c.BranchId == branchId, cancellationToken: ct)).Count + 1;
        var closing = new DailyClosing
        {
            ClientClosingId = request.ClientClosingId, RequestHash = hash, BranchId = branchId,
            Number = $"DC-{branch.Code}-{sequence:D5}",
            SubmittedByUserId = actorId, SubmittedAtUtc = now,
            FirstRecordAtUtc = a.FirstRecordAtUtc, LastRecordAtUtc = a.LastRecordAtUtc,
            SalesCount = a.SalesCount, ReturnsCount = a.ReturnsCount, ExpensesCount = a.ExpensesCount,
            CashSalesSdg = a.CashSales, BankakSalesSdg = a.BankakSales, CashRefundsSdg = a.CashRefunds,
            BankakRefundsSdg = a.BankakRefunds, DrawerExpensesSdg = a.DrawerExpenses, DrawerWithdrawalsSdg = a.DrawerWithdrawals,
            CashFloatSdg = a.CashFloat, ExpectedCashSdg = a.ExpectedCash, ExpectedBankakSdg = a.ExpectedBankak,
            CountedCashSdg = request.CountedCash,
            // BR-CLS-09: the float stays in the drawer, so it is taken out before comparing.
            CashDifferenceSdg = request.CountedCash - a.CashFloat - a.ExpectedCash,
            ManagerNote = note
        };
        foreach (var sale in open.Sales) sale.DailyClosingId = closing.Id;
        foreach (var value in open.Returns) value.DailyClosingId = closing.Id;
        foreach (var expense in open.Expenses) expense.DailyClosingId = closing.Id;
        await work.DailyClosings.AddAsync(closing, ct);
        await work.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (false, ToDto(closing));
    }

    public async Task<DailyClosingDto> ConfirmAsync(Guid closingId, Guid actorId, ConfirmDailyClosingDto request, CancellationToken ct = default)
    {
        Validate(request);
        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        await using var transaction = await work.BeginSerializableAsync(ct);
        var closing = await work.DailyClosings.FindAsync(c => c.Id == closingId, trackChanges: true, cancellationToken: ct)
            ?? throw new RequestException(404, "Closing not found.");
        if (closing.Status == DailyClosingStatus.Confirmed)
        {
            if (closing.ConfirmedByUserId != actorId || closing.ConfirmationNote != note)
                throw new ConflictException("تم تأكيد هذا الإقفال من قبل.");
            return ToDto(closing);
        }
        // BR-CLS-07: a surplus is held for review, so the owner records what he decided.
        if (closing.CashDifferenceSdg > 0 && note is null)
            throw Invalid("في الإقفال زيادة نقدية. اكتب ملاحظة المراجعة قبل التأكيد.");
        closing.Status = DailyClosingStatus.Confirmed;
        closing.ConfirmedByUserId = actorId;
        closing.ConfirmedAtUtc = DateTime.UtcNow;
        closing.ConfirmationNote = note;
        await work.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return ToDto(closing);
    }

    public async Task<DailyClosingDto?> GetAsync(Guid closingId, CancellationToken ct = default)
    {
        var closing = await work.DailyClosings.FindAsync(c => c.Id == closingId, cancellationToken: ct);
        return closing is null ? null : ToDto(closing);
    }

    public async Task<PagedResult<DailyClosingDto>> ListAsync(Guid? branchId, DailyClosingQuery query, CancellationToken ct = default)
    {
        Validate(query);
        var status = query.Status;
        var page = await work.DailyClosings.GetPageAsync(query.PageNumber, query.PageSize,
            q => q.OrderByDescending(c => c.SubmittedAtUtc).ThenByDescending(c => c.Id),
            c => (branchId == null || c.BranchId == branchId) && (status == null || c.Status == status),
            cancellationToken: ct);
        return new(page.Items.Select(ToDto).ToList(), page.TotalCount, page.PageNumber, page.PageSize);
    }

    public async Task<decimal> SetCashFloatAsync(Guid branchId, SetCashFloatDto request, CancellationToken ct = default)
    {
        Validate(request); Scale(request.CashFloat, 2);
        var branch = await work.Branches.FindAsync(b => b.Id == branchId, trackChanges: true, cancellationToken: ct)
            ?? throw new RequestException(404, "Branch not found.");
        branch.CashFloatSdg = request.CashFloat;
        await work.SaveChangesAsync(ct);
        return branch.CashFloatSdg;
    }
}
