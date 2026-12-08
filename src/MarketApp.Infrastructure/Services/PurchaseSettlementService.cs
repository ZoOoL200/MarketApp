using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.DTOs.Purchases;
using MarketApp.Domain.Entity.Inventory;
using MarketApp.Domain.Entity.Purchasing;
using MarketApp.Domain.Enums;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Infrastructure.Services;

// BR-PUR-07/09/11: purchase corrections and supplier balances. Finance only; nothing is deleted.
public sealed class PurchaseSettlementService(AppDbContext db)
{
    private static string Hash(object value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))));
    private static RequestException Invalid(string message) => new(400, message);
    private static decimal ToUsd(decimal amount, decimal perUsd) => decimal.Round(amount / perUsd, 6, MidpointRounding.AwayFromZero);

    public static PurchaseCorrectionDto ToDto(PurchaseCorrection c) => new(c.Id, c.Number, c.ClientCorrectionId, c.PurchaseInvoiceId,
        c.Reason, c.TotalChange, c.OwnerAdjustmentUsd, c.CreatedByUserId, c.CreatedAtUtc,
        c.Lines.Select(l => new PurchaseCorrectionLineDto(l.PurchaseInvoiceLineId, l.Quantity, l.OldUnitPrice, l.NewUnitPrice,
            l.OldUnitCostUsd, l.NewUnitCostUsd, l.QuantityStillInStock, l.StockValueChangeUsd, l.OwnerAdjustmentUsd)).ToList());

    // Effective price of each invoice line: the latest correction, else the original line.
    private async Task<Dictionary<Guid, (decimal Price, decimal Usd)>> EffectiveAsync(Guid invoiceId, CancellationToken ct)
    {
        var lines = await db.PurchaseInvoiceLines.AsNoTracking().Where(l => l.PurchaseInvoiceId == invoiceId)
            .ToDictionaryAsync(l => l.Id, l => (l.UnitPrice, l.UnitCostUsd), ct);
        var corrections = await db.PurchaseCorrectionLines.AsNoTracking().Where(l => l.PurchaseCorrection.PurchaseInvoiceId == invoiceId)
            .OrderBy(l => l.PurchaseCorrection.CreatedAtUtc).ThenBy(l => l.PurchaseCorrection.Id)
            .Select(l => new { l.PurchaseInvoiceLineId, l.NewUnitPrice, l.NewUnitCostUsd }).ToListAsync(ct);
        foreach (var c in corrections) lines[c.PurchaseInvoiceLineId] = (c.NewUnitPrice, c.NewUnitCostUsd);
        return lines;
    }

    public async Task<(bool Replayed, PurchaseCorrectionDto Correction)> CorrectAsync(Guid invoiceId, Guid actor, CreatePurchaseCorrectionDto r, CancellationToken ct)
    {
        if (r.ClientCorrectionId == Guid.Empty) throw Invalid("ClientCorrectionId is required.");
        if (r.Lines.Any(l => l is null) || r.Lines.Select(l => l.PurchaseInvoiceLineId).Distinct().Count() != r.Lines.Count)
            throw Invalid("كل بند يُصحَّح مرة واحدة في المستند.");
        if (r.Lines.Any(l => decimal.Round(l.NewUnitPrice, 4) != l.NewUnitPrice)) throw Invalid("Use at most 4 decimal places.");
        var reason = r.Reason.Trim();
        var hash = Hash(new { invoiceId, actor, r.ClientCorrectionId, reason, lines = r.Lines.Select(l => new { l.PurchaseInvoiceLineId, l.NewUnitPrice }) });
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var previous = await db.PurchaseCorrections.AsNoTracking().Include(c => c.Lines).SingleOrDefaultAsync(c => c.ClientCorrectionId == r.ClientCorrectionId, ct);
        if (previous is not null)
        {
            if (previous.RequestHash != hash) throw new ConflictException("This client identifier was already used with different data or a different user.");
            return (true, ToDto(previous));
        }
        var invoice = await db.PurchaseInvoices.Include(i => i.Lines).SingleOrDefaultAsync(i => i.Id == invoiceId, ct)
            ?? throw new RequestException(404, "الفاتورة غير موجودة.");
        // Before receipt the invoice is still a draft that purchasing can fix; the document is for received invoices.
        // A partly received invoice is settled first (rest received or shortage closed) so the corrected quantity is final.
        if (invoice.Status != PurchaseInvoiceStatus.Received) throw new ConflictException(invoice.Status == PurchaseInvoiceStatus.PartiallyReceived
            ? "أكمل استلام الفاتورة أو أغلق نقصها قبل التصحيح." : "التصحيح بمستند للفواتير المستلمة فقط.");
        var effective = await EffectiveAsync(invoiceId, ct);
        var byId = invoice.Lines.ToDictionary(l => l.Id);
        var count = await db.PurchaseCorrections.CountAsync(c => c.PurchaseInvoiceId == invoiceId, ct);
        var correction = new PurchaseCorrection { ClientCorrectionId = r.ClientCorrectionId, RequestHash = hash, PurchaseInvoiceId = invoiceId,
            Reason = reason, CreatedByUserId = actor, Number = $"{invoice.Number}-C{count + 1}" };
        // BR-PUR-11 (our reading): of this invoice's units of a product, min(invoice quantity, stock now in the receiving
        // location) are taken as still there, shared across the invoice lines of that product in proportion to their quantity.
        var balances = new Dictionary<Guid, StockBalance?>(); var inStockByLine = new Dictionary<Guid, decimal>();
        foreach (var product in invoice.Lines.Select(l => l.ProductId).Distinct())
        {
            var balance = await db.StockBalances.SingleOrDefaultAsync(b => b.ProductId == product && b.InventoryLocationId == invoice.InventoryLocationId, ct);
            balances[product] = balance;
            var productLines = invoice.Lines.Where(l => l.ProductId == product).OrderBy(l => l.LineNumber).ToList();
            // Only what was received entered stock and is owed (a closed shortage never arrived).
            var invoiced = productLines.Sum(l => l.ReceivedQuantity);
            var affected = Math.Min(invoiced, Math.Max(balance?.Quantity ?? 0, 0)); var left = affected;
            // Rounded to the quantity precision; the last line takes the remainder so the shares add up exactly.
            for (var i = 0; i < productLines.Count; i++)
            {
                var share = i == productLines.Count - 1 ? left
                    : Math.Min(left, invoiced == 0 ? 0 : decimal.Round(productLines[i].ReceivedQuantity * affected / invoiced, 3, MidpointRounding.AwayFromZero));
                inStockByLine[productLines[i].Id] = share; left -= share;
            }
        }
        foreach (var request in r.Lines.OrderBy(l => byId.TryGetValue(l.PurchaseInvoiceLineId, out var x) ? x.LineNumber : int.MaxValue))
        {
            if (!byId.TryGetValue(request.PurchaseInvoiceLineId, out var line)) throw Invalid("البند لا يتبع هذه الفاتورة.");
            var (oldPrice, oldUsd) = effective[line.Id];
            if (oldPrice == request.NewUnitPrice) throw Invalid("السعر الجديد يساوي السعر الحالي.");
            var newUsd = ToUsd(request.NewUnitPrice, invoice.CurrencyPerUsd);
            if (newUsd <= 0) throw Invalid("السعر الجديد صغير جداً بعد التحويل إلى الدولار.");
            var inStock = inStockByLine[line.Id];
            var delta = newUsd - oldUsd;
            var item = new PurchaseCorrectionLine { PurchaseCorrectionId = correction.Id, PurchaseInvoiceLineId = line.Id, Quantity = line.ReceivedQuantity,
                OldUnitPrice = oldPrice, NewUnitPrice = request.NewUnitPrice, OldUnitCostUsd = oldUsd, NewUnitCostUsd = newUsd,
                QuantityStillInStock = inStock, StockValueChangeUsd = delta * inStock, OwnerAdjustmentUsd = delta * (line.ReceivedQuantity - inStock) };
            correction.Lines.Add(item);
            correction.TotalChange += (request.NewUnitPrice - oldPrice) * line.ReceivedQuantity;
            correction.OwnerAdjustmentUsd += item.OwnerAdjustmentUsd;
        }
        foreach (var group in correction.Lines.GroupBy(l => byId[l.PurchaseInvoiceLineId].ProductId))
        {
            var balance = balances[group.Key];
            var change = group.Sum(l => l.StockValueChangeUsd);
            if (balance is null || balance.Quantity == 0 || change == 0) continue;
            if (balance.AverageUnitCostUsd is not decimal average) throw new ConflictException("تكلفة الصنف في المخزن غير مكتملة.");
            var updated = decimal.Round((average * balance.Quantity + change) / balance.Quantity, 6, MidpointRounding.AwayFromZero);
            if (updated <= 0) throw new ConflictException("التصحيح يجعل متوسط التكلفة صفراً أو سالباً.");
            balance.AverageUnitCostUsd = updated;
            db.StockCostHistories.Add(new StockCostHistory { ProductId = balance.ProductId, InventoryLocationId = balance.InventoryLocationId,
                AverageUnitCostUsd = updated, QuantityAtChange = balance.Quantity, Reason = $"Purchase correction {correction.Number}",
                RecordedByUserId = actor, ClientChangeId = correction.Id });
        }
        db.PurchaseCorrections.Add(correction);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return (false, ToDto(correction));
    }

    public async Task<IReadOnlyList<PurchaseCorrectionDto>> CorrectionsAsync(Guid invoiceId, CancellationToken ct)
        => (await db.PurchaseCorrections.AsNoTracking().Include(c => c.Lines).Where(c => c.PurchaseInvoiceId == invoiceId)
            .OrderBy(c => c.CreatedAtUtc).ToListAsync(ct)).Select(ToDto).ToList();

    public static SupplierPaymentDto ToDto(SupplierPayment p) => new(p.Id, p.ClientPaymentId, p.SupplierId, p.Currency, p.Amount, p.PaidOn,
        p.Reference, p.Note, p.CreatedByUserId, p.CreatedAtUtc, p.VoidedAtUtc, p.VoidReason);

    public async Task<(bool Replayed, SupplierPaymentDto Payment)> PayAsync(Guid supplierId, Guid actor, CreateSupplierPaymentDto r, CancellationToken ct)
    {
        if (r.ClientPaymentId == Guid.Empty) throw Invalid("ClientPaymentId is required.");
        if (decimal.Round(r.Amount, 4) != r.Amount) throw Invalid("Use at most 4 decimal places.");
        if (r.PaidOn < new DateOnly(2000, 1, 1) || r.PaidOn > DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1))) throw Invalid("تاريخ الدفع غير صحيح.");
        var note = r.Note.Trim(); var reference = string.IsNullOrWhiteSpace(r.Reference) ? null : r.Reference.Trim();
        var hash = Hash(new { supplierId, actor, r.ClientPaymentId, r.Currency, r.Amount, r.PaidOn, reference, note });
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var previous = await db.SupplierPayments.AsNoTracking().SingleOrDefaultAsync(p => p.ClientPaymentId == r.ClientPaymentId, ct);
        if (previous is not null)
        {
            if (previous.RequestHash != hash) throw new ConflictException("This client identifier was already used with different data or a different user.");
            return (true, ToDto(previous));
        }
        if (!await db.Suppliers.AnyAsync(s => s.Id == supplierId, ct)) throw new RequestException(404, "المورد غير موجود.");
        if (!await db.PurchaseCurrencies.AnyAsync(c => c.Code == r.Currency, ct)) throw Invalid("عملة غير معروفة.");
        var payment = new SupplierPayment { ClientPaymentId = r.ClientPaymentId, RequestHash = hash, SupplierId = supplierId, Currency = r.Currency,
            Amount = r.Amount, PaidOn = r.PaidOn, Reference = reference, Note = note, CreatedByUserId = actor };
        db.SupplierPayments.Add(payment);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return (false, ToDto(payment));
    }

    public async Task<SupplierPaymentDto> VoidPaymentAsync(Guid supplierId, Guid paymentId, Guid actor, VoidSupplierPaymentDto r, CancellationToken ct)
    {
        var reason = r.Reason.Trim();
        if (reason.Length < 3) throw Invalid("اكتب سبب الإلغاء.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var payment = await db.SupplierPayments.SingleOrDefaultAsync(p => p.Id == paymentId && p.SupplierId == supplierId, ct)
            ?? throw new RequestException(404, "الدفعة غير موجودة.");
        if (payment.VoidedAtUtc is not null)
        {
            if (payment.VoidedByUserId != actor || payment.VoidReason != reason) throw new ConflictException("أُلغيت هذه الدفعة من قبل.");
            return ToDto(payment);
        }
        payment.VoidedAtUtc = DateTime.UtcNow; payment.VoidedByUserId = actor; payment.VoidReason = reason;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return ToDto(payment);
    }

    public async Task<IReadOnlyList<SupplierPaymentDto>> PaymentsAsync(Guid supplierId, CancellationToken ct)
        => (await db.SupplierPayments.AsNoTracking().Where(p => p.SupplierId == supplierId).OrderByDescending(p => p.PaidOn).ThenByDescending(p => p.CreatedAtUtc)
            .ToListAsync(ct)).Select(ToDto).ToList();

    public async Task<SupplierBalanceDto> BalanceAsync(Guid supplierId, CancellationToken ct)
    {
        var supplier = await db.Suppliers.AsNoTracking().SingleOrDefaultAsync(s => s.Id == supplierId, ct) ?? throw new RequestException(404, "المورد غير موجود.");
        // Only what was received is owed (BR-PUR-09; Ahmed 2026-12-08: a pending shortage is not owed until it arrives).
        var invoices = await db.PurchaseInvoiceLines.AsNoTracking()
            .Where(l => l.PurchaseInvoice.SupplierId == supplierId && l.ReceivedQuantity > 0 &&
                (l.PurchaseInvoice.Status == PurchaseInvoiceStatus.Received || l.PurchaseInvoice.Status == PurchaseInvoiceStatus.PartiallyReceived))
            .Select(l => new { l.PurchaseInvoice.Currency, Amount = l.ReceivedQuantity * l.UnitPrice }).ToListAsync(ct);
        var corrections = await db.PurchaseCorrections.AsNoTracking().Where(c => c.PurchaseInvoice.SupplierId == supplierId)
            .Select(c => new { c.PurchaseInvoice.Currency, c.TotalChange }).ToListAsync(ct);
        var payments = await db.SupplierPayments.AsNoTracking().Where(p => p.SupplierId == supplierId && p.VoidedAtUtc == null)
            .Select(p => new { p.Currency, p.Amount }).ToListAsync(ct);
        var currencies = invoices.Select(x => x.Currency).Concat(corrections.Select(x => x.Currency)).Concat(payments.Select(x => x.Currency))
            .Distinct().OrderBy(x => x).Select(c => new SupplierCurrencyBalanceDto(c,
                invoices.Where(x => x.Currency == c).Sum(x => x.Amount), corrections.Where(x => x.Currency == c).Sum(x => x.TotalChange),
                payments.Where(x => x.Currency == c).Sum(x => x.Amount))).ToList();
        return new(supplier.Id, supplier.Name, currencies);
    }
}
