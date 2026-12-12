using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Application.Persistence.Contracts;
using MarketApp.Domain.Entity.Inventory;
using MarketApp.Domain.Entity.Sales;
namespace MarketApp.Application.Services;
public sealed class AccountingService(IUnitOfWork work, ISalesQueries sales, IManagerLedgerPosting ledger) : IAccountingService
{
    private static void Validate(object request)
    {
        var errors = new List<ValidationResult>();
        if (!Validator.TryValidateObject(request, new ValidationContext(request), errors, true))
            throw new RequestException(400, string.Join(" ", errors.Select(e => e.ErrorMessage)));
    }
    private static void Scale(decimal value, int digits)
    {
        if (decimal.Round(value, digits) != value) throw new RequestException(400, $"Use at most {digits} decimal places.");
    }
    private static void Reason(string value)
    {
        if (value.Trim().Length < 3) throw new RequestException(400, "Provide a meaningful reason or description.");
    }
    private static string Hash(object value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    private static void Replay(string? actual, string expected)
    {
        if (actual != expected) throw new ConflictException("This identifier was already used with different data or a different user.");
    }
    public static ExpenseDto ToDto(BranchExpense e) => new(e.Id, e.BranchId, e.ClientExpenseId, e.Category, e.EmployeeUserId,
        e.Amount, e.OccurredAtUtc, e.Description, e.CreatedByUserId, e.CreatedAtUtc, e.VoidedByUserId, e.VoidedAtUtc, e.VoidReason)
        { PaidFromDrawer = e.PaidFromDrawer, PaymentMethod = e.PaymentMethod, DailyClosingId = e.DailyClosingId, ConvertedToWithdrawalId = e.ConvertedToWithdrawalId, Number = e.Number };
    public async Task<StockCostDto> InitializeCostAsync(Guid actorId, InitializeStockCostDto request, CancellationToken ct)
    {
        Validate(request); Scale(request.UnitCostUsd!.Value, 6); Scale(request.ExpectedQuantity, 3); Reason(request.Reason);
        if (request.ClientChangeId == Guid.Empty || request.ProductId == Guid.Empty || request.InventoryLocationId == Guid.Empty)
            throw new RequestException(400, "ClientChangeId, ProductId and InventoryLocationId are required.");
        var hash = Hash(new { actorId, request });
        await using var transaction = await work.BeginSerializableAsync(ct);
        var previous = await work.StockCostHistories.FindAsync(h => h.ClientChangeId == request.ClientChangeId, cancellationToken: ct);
        if (previous is not null)
        {
            Replay(previous.RequestHash, hash);
            return new(previous.ProductId, previous.InventoryLocationId, previous.QuantityAtChange, previous.AverageUnitCostUsd);
        }
        var balance = await work.StockBalances.FindAsync(b => b.ProductId == request.ProductId && b.InventoryLocationId == request.InventoryLocationId,
            trackChanges: true, cancellationToken: ct) ?? throw new RequestException(404, "Stock balance not found.");
        if (balance.AverageUnitCostUsd is not null) throw new ConflictException("Purchase cost is already known; it cannot be overwritten by initialization.");
        if (balance.Quantity != request.ExpectedQuantity) throw new ConflictException("Stock quantity changed. Verify the current stock before initializing its cost.");
        balance.AverageUnitCostUsd = request.UnitCostUsd;
        await work.StockCostHistories.AddAsync(new StockCostHistory { ProductId = balance.ProductId, InventoryLocationId = balance.InventoryLocationId,
            AverageUnitCostUsd = balance.AverageUnitCostUsd, QuantityAtChange = balance.Quantity, Reason = request.Reason.Trim(),
            RecordedByUserId = actorId, ClientChangeId = request.ClientChangeId, RequestHash = hash }, ct);
        await work.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return new(balance.ProductId, balance.InventoryLocationId, balance.Quantity, balance.AverageUnitCostUsd);
    }
    public async Task RecordHistoricalCostAsync(Guid branchId, Guid saleId, Guid lineId, Guid actorId, RecordHistoricalCostDto request, CancellationToken ct)
    {
        Validate(request); Scale(request.UnitCostUsd!.Value, 6); Reason(request.Reason);
        var hash = Hash(new { branchId, saleId, lineId, actorId, request });
        await using var transaction = await work.BeginSerializableAsync(ct);
        var invoice = await work.SalesInvoices.FindAsync(s => s.Id == saleId && s.BranchId == branchId,
            includes: [s => s.Lines], trackChanges: true, cancellationToken: ct) ?? throw new RequestException(404, "Sale not found.");
        var line = invoice.Lines.SingleOrDefault(l => l.Id == lineId) ?? throw new RequestException(404, "Sale line not found.");
        if (line.PurchaseCostRecordHash == hash) return;
        if (line.UnitCostUsdSnapshot is not null) throw new ConflictException("This sale already has a fixed purchase cost; it cannot be repriced.");
        line.UnitCostUsdSnapshot = request.UnitCostUsd;
        line.PurchaseCostRecordedByUserId = actorId; line.PurchaseCostRecordedAtUtc = DateTime.UtcNow;
        line.PurchaseCostRecordHash = hash; line.PurchaseCostReason = request.Reason.Trim();
        await work.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
    }
    public async Task<ExpenseDto> CreateExpenseAsync(Guid branchId, Guid actorId, CreateExpenseDto request, CancellationToken ct)
    {
        Validate(request); Scale(request.Amount, 4); Reason(request.Description);
        if (request.ClientExpenseId == Guid.Empty || request.OccurredAtUtc.Kind != DateTimeKind.Utc ||
            request.OccurredAtUtc < new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc) || request.OccurredAtUtc > DateTime.UtcNow.AddMinutes(5))
            throw new RequestException(400, "Provide ClientExpenseId and a UTC expense date (Z), from year 2000 through now.");
        var hash = Hash(new { branchId, actorId, request });
        await using var transaction = await work.BeginSerializableAsync(ct);
        var previous = await work.BranchExpenses.FindAsync(e => e.BranchId == branchId && e.ClientExpenseId == request.ClientExpenseId, cancellationToken: ct);
        if (previous is not null) { Replay(previous.RequestHash, hash); return ToDto(previous); }
        var expenseBranch = await work.Branches.FindAsync(b => b.Id == branchId && b.IsActive, cancellationToken: ct)
            ?? throw new ConflictException("Branch is missing or inactive.");
        await MonthLock.EnsureOpenAsync(work, request.OccurredAtUtc, ct);
        // BR-EXP-01: the branch manager records one kind only, «مصروفات عامة», with an amount and a note.
        var byManager = await sales.IsAssignedUserAsync(branchId, actorId, AppRoles.BranchManager, ct);
        if (byManager && (request.Category != "Other" || request.EmployeeUserId.HasValue))
            throw new RequestException(400, "مدير الفرع يسجل «مصروفات عامة» فقط. الرواتب والإيجار تسجلها المالية.");
        if (request.Category == "Salary" && !request.EmployeeUserId.HasValue) throw new RequestException(400, "Select an active seller assigned to this branch for a salary expense.");
        if (request.EmployeeUserId is Guid employee && !await sales.IsAssignedUserAsync(branchId, employee, AppRoles.Seller, ct))
            throw new RequestException(400, "Employee must be an active seller assigned to this branch.");
        if (request.Category == "Salary" && request.EmployeeUserId is Guid salaryUser && await sales.IsAssignedUserAsync(branchId, salaryUser, AppRoles.BranchManager, ct))
            throw new RequestException(400, "المدير ليس له راتب. استخدم سجل صرف المستحقات المالية للمدير.");
        var method = request.PaymentMethod ?? MarketApp.Domain.Enums.PaymentMethod.Cash;
        if (method is not (MarketApp.Domain.Enums.PaymentMethod.Cash or MarketApp.Domain.Enums.PaymentMethod.Bankak))
            throw new RequestException(400, "اختر طريقة الدفع: نقدًا أو بنكك.");
        var expense = new BranchExpense { BranchId = branchId, PaymentMethod = method, ClientExpenseId = request.ClientExpenseId, RequestHash = hash,
            Category = request.Category, EmployeeUserId = request.EmployeeUserId, Amount = request.Amount,
            OccurredAtUtc = request.OccurredAtUtc, Description = request.Description.Trim(), CreatedByUserId = actorId,
            PaidFromDrawer = request.PaidFromDrawer ?? byManager };
        expense.Number = await work.NextDocumentNumberAsync(DocumentNumber.Expense, expenseBranch.Code, expense.CreatedAtUtc, ct);
        await work.BranchExpenses.AddAsync(expense, ct); await work.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return ToDto(expense);
    }
    // BR-EXP-02/09: the owner turns a manager's expense into the manager's personal withdrawal.
    // The cash already left (or stays out of) the drawer exactly as before, so the closing totals do not move:
    // the voided expense leaves the closing and the drawer withdrawal takes its place.
    public async Task<ExpenseDto> ConvertExpenseAsync(Guid branchId, Guid expenseId, Guid actorId, ConvertExpenseDto request, CancellationToken ct)
    {
        Validate(request); Reason(request.Reason);
        var reason = request.Reason.Trim();
        await using var transaction = await work.BeginSerializableAsync(ct);
        var expense = await work.BranchExpenses.FindAsync(e => e.Id == expenseId && e.BranchId == branchId,
            trackChanges: true, cancellationToken: ct) ?? throw new RequestException(404, "Expense not found.");
        if (expense.ConvertedToWithdrawalId is not null)
        {
            if (expense.VoidedByUserId != actorId || expense.VoidReason != reason) throw new ConflictException("تم تحويل هذا المصروف من قبل.");
            return ToDto(expense);
        }
        if (expense.VoidedAtUtc is not null) throw new ConflictException("هذا المصروف ملغى.");
        if (!await sales.IsAssignedUserAsync(branchId, expense.CreatedByUserId, AppRoles.BranchManager, ct))
            throw new ConflictException("يُحوَّل إلى سحب فقط مصروف سجله مدير الفرع.");
        var branch = await work.Branches.FindAsync(b => b.Id == branchId, cancellationToken: ct) ?? throw new RequestException(404, "Branch not found.");
        var available = await ledger.AvailableAsync(branchId, ct);
        var bankak = expense.PaymentMethod == MarketApp.Domain.Enums.PaymentMethod.Bankak;
        var now = DateTime.UtcNow;
        var withdrawal = new MarketApp.Domain.Entity.Finance.WithdrawalRequest
        {
            ClientRequestId = expense.Id, RequestHash = Hash(new { expense.Id, kind = "ExpenseConversion" }), BranchId = branchId,
            // A Bankak expense left the Bankak takings, not the drawer: it stays in its closing (see DailyClosingService) and
            // the withdrawal only charges the manager.
            ManagerUserId = expense.CreatedByUserId, AmountSdg = expense.Amount, PaidFromDrawer = expense.PaidFromDrawer && !bankak,
            Note = $"مصروف محوَّل: {expense.Description}", RequestedAtUtc = now,
            Number = await work.NextDocumentNumberAsync(DocumentNumber.Withdrawal, branch.Code, now, ct),
            Status = MarketApp.Domain.Enums.WithdrawalStatus.Approved, DecidedByUserId = actorId, DecidedAtUtc = now,
            DecisionNote = reason, IsAdvance = expense.Amount > available,
            // Already inside a closing: that closing counted it as an expense, so it must not be counted again.
            DailyClosingId = expense.PaidFromDrawer && !bankak ? expense.DailyClosingId : null
        };
        withdrawal.LedgerEntryId = await ledger.DeductAsync(branchId, expense.CreatedByUserId, "Withdrawal", expense.Amount,
            withdrawal.Id, actorId, $"سحب {withdrawal.Number} من مصروف مرفوض: {reason}", withdrawal.Number, ct);
        await work.WithdrawalRequests.AddAsync(withdrawal, ct);
        expense.ConvertedToWithdrawalId = withdrawal.Id;
        expense.VoidedByUserId = actorId; expense.VoidedAtUtc = now; expense.VoidReason = reason;
        await work.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return ToDto(expense);
    }
    public async Task<ExpenseDto> VoidExpenseAsync(Guid branchId, Guid expenseId, Guid actorId, VoidExpenseDto request, CancellationToken ct)
    {
        Validate(request); Reason(request.Reason);
        await using var transaction = await work.BeginSerializableAsync(ct);
        var expense = await work.BranchExpenses.FindAsync(e => e.Id == expenseId && e.BranchId == branchId,
            trackChanges: true, cancellationToken: ct) ?? throw new RequestException(404, "Expense not found.");
        if (expense.VoidedAtUtc is null) await MonthLock.EnsureOpenAsync(work, expense.OccurredAtUtc, ct);
        if (expense.VoidedAtUtc is not null)
        {
            if (expense.VoidedByUserId != actorId || expense.VoidReason != request.Reason.Trim()) throw new ConflictException("Expense was already voided with different details.");
            return ToDto(expense);
        }
        // BR-EXP-09: money that left the drawer cannot simply disappear; it becomes the manager's withdrawal.
        if (expense.PaidFromDrawer && await sales.IsAssignedUserAsync(branchId, expense.CreatedByUserId, AppRoles.BranchManager, ct))
            throw new ConflictException("هذا المصروف دُفع من درج الفرع. حوّله إلى سحب على المدير بدل إلغائه.");
        // A closed drawer expense is part of a remittance the owner already counted.
        if (expense.DailyClosingId is not null)
            throw new ConflictException("هذا المصروف دخل في إقفال يومي سابق، فلا يمكن إلغاؤه.");
        expense.VoidedByUserId = actorId; expense.VoidedAtUtc = DateTime.UtcNow; expense.VoidReason = request.Reason.Trim();
        await work.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return ToDto(expense);
    }
}
