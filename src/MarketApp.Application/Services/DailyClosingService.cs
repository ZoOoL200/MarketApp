using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Application.Persistence.Contracts;
using MarketApp.Domain.Entity.Finance;
using MarketApp.Domain.Entity.Sales;
using MarketApp.Domain.Enums;

namespace MarketApp.Application.Services;

// BR-CLS-01..10. The branch manager counts the drawer and sends the day's money; the owner
// confirms receipt. A closing takes every record of the branch that no earlier closing took.
public sealed class DailyClosingService(IUnitOfWork work, IManagerLedgerPosting ledger) : IDailyClosingService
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
        IReadOnlyList<BranchExpense> Expenses, IReadOnlyList<WithdrawalRequest> Withdrawals, DailyClosingPreviewDto Amounts);

    private async Task<Open> OpenRecordsAsync(Guid branchId, bool track, CancellationToken ct)
    {
        var branch = await work.Branches.FindAsync(b => b.Id == branchId, cancellationToken: ct)
            ?? throw new RequestException(404, "Branch not found.");
        var sales = await work.SalesInvoices.GetAllAsync(i => i.BranchId == branchId && i.DailyClosingId == null,
            trackChanges: track, cancellationToken: ct);
        var returns = await work.SalesReturns.GetAllAsync(r => r.BranchId == branchId && r.DailyClosingId == null,
            trackChanges: track, cancellationToken: ct);
        // A voided expense never left the drawer, so it stays out of every closing. A Bankak expense turned into a
        // withdrawal did leave the Bankak takings, so it still lowers the Bankak remittance.
        var expenses = await work.BranchExpenses.GetAllAsync(e => e.BranchId == branchId && e.PaidFromDrawer &&
            e.DailyClosingId == null && (e.VoidedAtUtc == null ||
                (e.ConvertedToWithdrawalId != null && e.PaymentMethod == PaymentMethod.Bankak)), trackChanges: track, cancellationToken: ct);
        var cashSales = sales.Sum(s => s.CashAmountSdg);
        var bankakSales = sales.Sum(s => s.BankakAmountSdg);
        var cashRefunds = returns.Where(r => r.RefundMethod == PaymentMethod.Cash).Sum(r => r.RefundSdg);
        var bankakRefunds = returns.Where(r => r.RefundMethod == PaymentMethod.Bankak).Sum(r => r.RefundSdg);
        var drawerExpenses = expenses.Where(e => e.PaymentMethod != PaymentMethod.Bankak).Sum(e => e.Amount);
        var bankakExpenses = expenses.Where(e => e.PaymentMethod == PaymentMethod.Bankak).Sum(e => e.Amount);
        // BR-CLS-02: approved withdrawals the manager took in cash from the drawer.
        var withdrawals = await work.WithdrawalRequests.GetAllAsync(w => w.BranchId == branchId && w.PaidFromDrawer &&
            w.Status == WithdrawalStatus.Approved && w.DailyClosingId == null, trackChanges: track, cancellationToken: ct);
        var drawerWithdrawals = withdrawals.Sum(w => w.AmountSdg);
        var pending = await work.PendingOfflineSales.GetAllAsync(p => p.BranchId == branchId && p.Status == PendingOfflineSale.Pending, cancellationToken: ct);
        var times = sales.Select(s => s.SoldAtUtc).Concat(returns.Select(r => r.CreatedAtUtc))
            .Concat(expenses.Select(e => e.OccurredAtUtc)).Concat(withdrawals.Select(w => w.DecidedAtUtc!.Value)).ToList();
        var amounts = new DailyClosingPreviewDto(branchId,
            times.Count == 0 ? null : times.Min(), times.Count == 0 ? null : times.Max(),
            sales.Count, returns.Count, expenses.Count,
            cashSales, bankakSales, cashRefunds, bankakRefunds, drawerExpenses, drawerWithdrawals, branch.CashFloatSdg,
            // BR-CLS-02: sales − refunds − drawer expenses − drawer withdrawals, split by where the money is.
            cashSales - cashRefunds - drawerExpenses - drawerWithdrawals,
            bankakSales - bankakRefunds - bankakExpenses) { BankakExpenses = bankakExpenses, HeldCash = branch.HeldCashSdg, WithdrawalsCount = withdrawals.Count,
              PendingOfflineCash = pending.Sum(p => p.CashSdg), PendingOfflineSales = pending.Count };
        return new(sales, returns, expenses, withdrawals, amounts);
    }

    private static DailyClosingPreviewDto Amounts(DailyClosing c) => new(c.BranchId, c.FirstRecordAtUtc, c.LastRecordAtUtc,
        c.SalesCount, c.ReturnsCount, c.ExpensesCount, c.CashSalesSdg, c.BankakSalesSdg, c.CashRefundsSdg, c.BankakRefundsSdg,
        c.DrawerExpensesSdg, c.DrawerWithdrawalsSdg, c.CashFloatSdg, c.ExpectedCashSdg, c.ExpectedBankakSdg) { BankakExpenses = c.BankakExpensesSdg, HeldCash = c.HeldCashSdg, PendingOfflineCash = c.PendingOfflineCashSdg };

    public static DailyClosingDto ToDto(DailyClosing c) => new(c.Id, c.Number, c.ClientClosingId, c.BranchId,
        c.SubmittedByUserId, c.SubmittedAtUtc, Amounts(c), c.CountedCashSdg, c.CashDifferenceSdg, c.ManagerNote, c.Status,
        c.ConfirmedByUserId, c.ConfirmedAtUtc, c.ConfirmationNote)
        { ShortageLedgerEntryId = c.ShortageLedgerEntryId, ReturnedByUserId = c.ReturnedByUserId,
          ReturnedAtUtc = c.ReturnedAtUtc, ReturnReason = c.ReturnReason };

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
        var closing = new DailyClosing
        {
            ClientClosingId = request.ClientClosingId, RequestHash = hash, BranchId = branchId,
            Number = await work.NextDocumentNumberAsync(DocumentNumber.Closing, branch.Code, now, ct),
            SubmittedByUserId = actorId, SubmittedAtUtc = now,
            FirstRecordAtUtc = a.FirstRecordAtUtc, LastRecordAtUtc = a.LastRecordAtUtc,
            SalesCount = a.SalesCount, ReturnsCount = a.ReturnsCount, ExpensesCount = a.ExpensesCount,
            CashSalesSdg = a.CashSales, BankakSalesSdg = a.BankakSales, CashRefundsSdg = a.CashRefunds,
            BankakRefundsSdg = a.BankakRefunds, DrawerExpensesSdg = a.DrawerExpenses, BankakExpensesSdg = a.BankakExpenses, DrawerWithdrawalsSdg = a.DrawerWithdrawals,
            CashFloatSdg = a.CashFloat, HeldCashSdg = a.HeldCash, PendingOfflineCashSdg = a.PendingOfflineCash, ExpectedCashSdg = a.ExpectedCash, ExpectedBankakSdg = a.ExpectedBankak,
            CountedCashSdg = request.CountedCash,
            // BR-CLS-09: the float and the held surpluses stay in the drawer, so they come out before comparing.
            CashDifferenceSdg = request.CountedCash - a.CashFloat - a.HeldCash - a.PendingOfflineCash - a.ExpectedCash,
            ManagerNote = note
        };
        foreach (var sale in open.Sales) sale.DailyClosingId = closing.Id;
        foreach (var value in open.Returns) value.DailyClosingId = closing.Id;
        foreach (var expense in open.Expenses) expense.DailyClosingId = closing.Id;
        foreach (var withdrawal in open.Withdrawals) withdrawal.DailyClosingId = closing.Id;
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
        if (closing.Status != DailyClosingStatus.Submitted) throw new ConflictException("هذا الإقفال أُعيد للمدير، فلا يمكن تأكيده.");
        if (closing.CashDifferenceSdg < 0)
        {
            // BR-CLS-04: the whole cash shortage comes off the manager's balance.
            var number = closing.Number;
            closing.ShortageLedgerEntryId = await ledger.DeductAsync(closing.BranchId, closing.SubmittedByUserId,
                "CashShortage", -closing.CashDifferenceSdg, closing.Id, actorId, $"عجز صندوق في الإقفال {number}", number, ct);
        }
        else if (closing.CashDifferenceSdg > 0)
        {
            // Ahmed 2026-12-07: a surplus stays in the drawer as أمانة until finance releases it.
            var branch = await work.Branches.FindAsync(b => b.Id == closing.BranchId, trackChanges: true, cancellationToken: ct)
                ?? throw new RequestException(404, "Branch not found.");
            branch.HeldCashSdg += closing.CashDifferenceSdg;
            await work.HeldCashMovements.AddAsync(new HeldCashMovement { ClientOperationId = closing.Id, BranchId = branch.Id,
                Kind = HeldCashMovement.Surplus, ChangeSdg = closing.CashDifferenceSdg, BalanceAfterSdg = branch.HeldCashSdg,
                DailyClosingId = closing.Id, Reason = $"زيادة نقدية في الإقفال {closing.Number}", CreatedByUserId = actorId }, ct);
        }
        closing.Status = DailyClosingStatus.Confirmed;
        closing.ConfirmedByUserId = actorId;
        closing.ConfirmedAtUtc = DateTime.UtcNow;
        closing.ConfirmationNote = note;
        await work.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return ToDto(closing);
    }

    public async Task<DailyClosingDto> ReturnAsync(Guid closingId, Guid actorId, ReturnDailyClosingDto request, CancellationToken ct = default)
    {
        Validate(request);
        var reason = request.Reason.Trim();
        if (reason.Length < 3) throw Invalid("اكتب سبب الإرجاع.");
        await using var transaction = await work.BeginSerializableAsync(ct);
        var closing = await work.DailyClosings.FindAsync(c => c.Id == closingId, trackChanges: true, cancellationToken: ct)
            ?? throw new RequestException(404, "Closing not found.");
        if (closing.Status == DailyClosingStatus.Returned)
        {
            if (closing.ReturnedByUserId != actorId || closing.ReturnReason != reason) throw new ConflictException("أُعيد هذا الإقفال من قبل.");
            return ToDto(closing);
        }
        if (closing.Status != DailyClosingStatus.Submitted) throw new ConflictException("الإقفال المؤكد لا يُعاد.");
        // Open the records again so the manager's next closing takes them; the returned closing keeps its numbers as history.
        var id = closing.Id;
        foreach (var sale in await work.SalesInvoices.GetAllAsync(x => x.DailyClosingId == id, trackChanges: true, cancellationToken: ct)) sale.DailyClosingId = null;
        foreach (var value in await work.SalesReturns.GetAllAsync(x => x.DailyClosingId == id, trackChanges: true, cancellationToken: ct)) value.DailyClosingId = null;
        foreach (var expense in await work.BranchExpenses.GetAllAsync(x => x.DailyClosingId == id, trackChanges: true, cancellationToken: ct)) expense.DailyClosingId = null;
        foreach (var withdrawal in await work.WithdrawalRequests.GetAllAsync(x => x.DailyClosingId == id, trackChanges: true, cancellationToken: ct)) withdrawal.DailyClosingId = null;
        closing.Status = DailyClosingStatus.Returned;
        closing.ReturnedByUserId = actorId;
        closing.ReturnedAtUtc = DateTime.UtcNow;
        closing.ReturnReason = reason;
        await work.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return ToDto(closing);
    }

    private static HeldCashMovementDto ToDto(HeldCashMovement m) => new(m.Id, m.BranchId, m.Kind, m.ChangeSdg, m.BalanceAfterSdg,
        m.DailyClosingId, m.Reason, m.CreatedByUserId, m.CreatedAtUtc);

    public async Task<HeldCashMovementDto> ReleaseHeldCashAsync(Guid branchId, Guid actorId, ReleaseHeldCashDto request, CancellationToken ct = default)
    {
        Validate(request); Scale(request.Amount, 2);
        if (request.ClientOperationId == Guid.Empty) throw Invalid("ClientOperationId is required.");
        var reason = request.Reason.Trim();
        await using var transaction = await work.BeginSerializableAsync(ct);
        var previous = await work.HeldCashMovements.FindAsync(m => m.ClientOperationId == request.ClientOperationId, cancellationToken: ct);
        if (previous is not null)
        {
            if (previous.BranchId != branchId || previous.CreatedByUserId != actorId || previous.ChangeSdg != -request.Amount || previous.Reason != reason)
                throw new ConflictException("This client identifier was already used with different data or a different user.");
            return ToDto(previous);
        }
        var branch = await work.Branches.FindAsync(b => b.Id == branchId, trackChanges: true, cancellationToken: ct)
            ?? throw new RequestException(404, "Branch not found.");
        if (request.Amount > branch.HeldCashSdg) throw new ConflictException("المبلغ أكبر من الأمانة المحفوظة في درج الفرع.");
        branch.HeldCashSdg -= request.Amount;
        var movement = new HeldCashMovement { ClientOperationId = request.ClientOperationId, BranchId = branchId,
            Kind = HeldCashMovement.Release, ChangeSdg = -request.Amount, BalanceAfterSdg = branch.HeldCashSdg,
            Reason = reason, CreatedByUserId = actorId };
        await work.HeldCashMovements.AddAsync(movement, ct);
        await work.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return ToDto(movement);
    }

    public async Task<PagedResult<HeldCashMovementDto>> HeldCashAsync(Guid branchId, PageQuery page, CancellationToken ct = default)
    {
        Validate(page);
        var result = await work.HeldCashMovements.GetPageAsync(page.PageNumber, page.PageSize,
            q => q.OrderByDescending(m => m.CreatedAtUtc).ThenByDescending(m => m.Id), m => m.BranchId == branchId, cancellationToken: ct);
        return new(result.Items.Select(ToDto).ToList(), result.TotalCount, result.PageNumber, result.PageSize);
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
        var search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim().ToUpperInvariant();
        var page = await work.DailyClosings.GetPageAsync(query.PageNumber, query.PageSize,
            q => q.OrderByDescending(c => c.SubmittedAtUtc).ThenByDescending(c => c.Id),
            c => (branchId == null || c.BranchId == branchId) && (status == null || c.Status == status) && (search == null || c.Number.Contains(search)),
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
