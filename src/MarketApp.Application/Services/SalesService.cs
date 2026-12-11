using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Application.Persistence.Contracts;
using MarketApp.Domain.Entity.Sales;
using MarketApp.Domain.Enums;

namespace MarketApp.Application.Services;

public sealed class SalesService(IUnitOfWork work) : ISalesService
{
    private static RequestException Invalid(string message) => new(400, message);
    private static ConflictException Conflict(string message) => new(message);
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
    private static void CheckReplay(string existing, string requested)
    {
        if (existing != requested) throw Conflict("This client identifier was already used with different data or a different user.");
    }
    public static SaleDto ToDto(SalesInvoice invoice) => new(invoice.Id, invoice.Number, invoice.ClientSaleId,
        invoice.BranchId, invoice.InventoryLocationId, invoice.SoldByUserId, invoice.SoldAtUtc, invoice.CreatedAtUtc, invoice.Notes,
        invoice.Lines.Sum(l => l.Quantity * l.SellingUnitPrice), invoice.Lines.OrderBy(l => l.LineNumber)
            .Select(l => new SaleLineDto(l.Id, l.ProductId, l.ProductNameSnapshot, l.ProductSkuSnapshot,
                l.Quantity, l.SellingUnitPrice, l.Quantity * l.SellingUnitPrice) { ReturnedQuantity = l.ReturnedQuantity,
                    SourceLocationId = l.SourceLocationId, SourceLocationName = l.SourceLocationName,
                    BelowRecommendedPrice = l.SellingUnitPrice < l.MinimumSellingPriceSnapshot }).ToList())
        { IsOffline = invoice.IsOffline, ReconciledByUserId = invoice.ReconciledByUserId, ReconciledAtUtc = invoice.ReconciledAtUtc,
          PaymentMethod = invoice.PaymentMethod, CashAmount = invoice.CashAmountSdg, BankakAmount = invoice.BankakAmountSdg,
          BankakReference = invoice.BankakReference, DailyClosingId = invoice.DailyClosingId };

    // BR-FIN-07: split the total between the drawer and Bankak. No credit, so the two parts
    // always add up to the whole invoice.
    private static (decimal Cash, decimal Bankak, string? Reference) Split(SalePaymentDto payment, decimal total)
    {
        Validate(payment);
        var reference = string.IsNullOrWhiteSpace(payment.BankakReference) ? null : payment.BankakReference.Trim();
        if (payment.CashAmount is decimal given) Scale(given, 4);
        var split = payment.Method switch
        {
            PaymentMethod.Cash when payment.CashAmount is null => (total, 0m),
            PaymentMethod.Bankak when payment.CashAmount is null => (0m, total),
            PaymentMethod.Mixed when payment.CashAmount is decimal cash && cash < total => (cash, total - cash),
            PaymentMethod.Mixed => throw Invalid("في الدفع المختلط أدخل المبلغ النقدي، ويجب أن يكون أقل من إجمالي الفاتورة."),
            PaymentMethod.Cash or PaymentMethod.Bankak => throw Invalid("المبلغ النقدي يُرسل في الدفع المختلط فقط."),
            _ => throw Invalid("اختر طريقة الدفع: نقدًا أو بنكك أو مختلط.")
        };
        if (reference is not null && split.Item2 == 0) throw Invalid("رقم عملية بنكك يُسجَّل فقط عند الدفع ببنكك.");
        return (split.Item1, split.Item2, reference);
    }
    public Task<PostedSaleDto> SellAsync(Guid branchId, Guid actorId, CreateSaleDto request, CancellationToken ct = default)
        => PostAsync(branchId, actorId, request, null, null, ct);

    public Task<PostedSaleDto> SyncAsync(Guid branchId, Guid actorId, SyncSaleDto submission,
        CancellationToken ct = default, Guid? reconciledBy = null)
    {
        Validate(submission);
        return PostAsync(branchId, actorId, submission.Sale, submission.SoldAtUtc, reconciledBy, ct);
    }

    private async Task<PostedSaleDto> PostAsync(Guid branchId, Guid actorId, CreateSaleDto request,
        DateTime? reportedSoldAtUtc, Guid? reconciledBy, CancellationToken ct)
    {
        var receivedAtUtc = DateTime.UtcNow;
        for (int attempt = 0; ; attempt++)
        {
            try { return await PostOnceAsync(branchId, actorId, request, reportedSoldAtUtc, reconciledBy, receivedAtUtc, ct); }
            catch (Exception ex) when (attempt < 4 && work.IsRetryableSaleConflict(ex))
            {
                work.ClearRolledBackSale();
                await Task.Delay(Random.Shared.Next(5, 25) * (attempt + 1), ct);
            }
        }
    }

    private async Task<PostedSaleDto> PostOnceAsync(Guid branchId, Guid actorId, CreateSaleDto request,
        DateTime? reportedSoldAtUtc, Guid? reconciledBy, DateTime receivedAtUtc, CancellationToken ct)
    {
        Validate(request);
        if (request.ClientSaleId == Guid.Empty || request.InventoryLocationId == Guid.Empty || actorId == Guid.Empty)
            throw Invalid("ClientSaleId, InventoryLocationId and authenticated seller are required.");
        foreach (var line in request.Lines)
        {
            if (line is null) throw Invalid("A sale line cannot be null.");
            Validate(line); Scale(line.Quantity, 3); Scale(line.SellingUnitPrice, 4);
            if (line.ProductId == Guid.Empty) throw Invalid("Every line needs a product.");
        }
        if (request.Payment is null) throw Invalid("اختر طريقة الدفع.");
        var payment = Split(request.Payment, request.Lines.Sum(l => l.Quantity * l.SellingUnitPrice));
        Guid Source(CreateSaleLineDto line) => line.SourceLocationId ?? request.InventoryLocationId;
        if (request.Lines.GroupBy(l => (l.ProductId, Source(l))).Any(g => g.Count() > 1))
            throw Invalid("Combine repeated quantities for the same product and location.");
        foreach (var group in request.Lines.GroupBy(l => l.ProductId))
        {
            if (group.Select(l => (l.PriceRevision, l.SellingUnitPrice)).Distinct().Count() > 1)
                throw Invalid("Use one unit price and price revision per product.");
            if (group.Sum(l => l.Quantity) > 1000000m)
                throw Invalid("The total quantity of a product exceeds the permitted range.");
        }
        var hash = reportedSoldAtUtc is null
            ? Hash(new { branchId, actorId, request })
            : Hash(new { branchId, actorId, request, reportedSoldAtUtc });
        await using var transaction = await work.BeginSerializableAsync(ct);
        var invoices = work.SalesInvoices;
        var previous = await invoices.FindAsync(i => i.BranchId == branchId && i.ClientSaleId == request.ClientSaleId,
            includes: [i => i.Lines], cancellationToken: ct);
        if (previous is not null) { CheckReplay(previous.RequestHash, hash); return new(true, ToDto(previous)); }
        var now = receivedAtUtc;
        if (reportedSoldAtUtc is DateTime reported && (reported.Kind != DateTimeKind.Utc || reported > now.AddMinutes(5) || reported < now.AddDays(-30)))
            throw Invalid("SoldAtUtc must be UTC (Z), within the last 30 days, and no more than five minutes ahead.");
        var branch = await work.Branches.FindAsync(b => b.Id == branchId && b.IsActive, cancellationToken: ct)
            ?? throw Conflict("Branch is missing or inactive.");
        // BR-PRF-11: an offline sale dated in a closed month is held; when finance posts it, it enters the current month.
        var soldAtUtc = reportedSoldAtUtc ?? now;
        if (reportedSoldAtUtc is DateTime offlineAt && await MonthLock.LockedBeforeAsync(work, ct) is DateTime locked && offlineAt < locked)
        {
            if (reconciledBy is null) throw Conflict(MonthLock.Closed(offlineAt));
            soldAtUtc = now;
        }
        var sourceNames = new Dictionary<Guid, string>();
        foreach (var id in request.Lines.Select(Source).Append(request.InventoryLocationId).Distinct())
        {
            var source = await work.InventoryLocations.FindAsync(l => l.Id == id && l.BranchId == branchId && l.IsActive,
                cancellationToken: ct) ?? throw Conflict("اختر موقع صرف نشطًا تابعًا لهذا الفرع.");
            sourceNames.Add(id, source.Name);
        }
        var invoice = new SalesInvoice
        {
            ClientSaleId = request.ClientSaleId, BranchId = branchId, InventoryLocationId = request.InventoryLocationId,
            SoldByUserId = actorId, RequestHash = hash, SoldAtUtc = soldAtUtc,
            IsOffline = reportedSoldAtUtc.HasValue, ReconciledByUserId = reconciledBy,
            ReconciledAtUtc = reconciledBy.HasValue ? now : null,
            CreatedAtUtc = now, Notes = request.Notes?.Trim(),
            PaymentMethod = request.Payment.Method!.Value, CashAmountSdg = payment.Cash,
            BankakAmountSdg = payment.Bankak, BankakReference = payment.Reference
        };
        var day = SaleReceiptNumber.BusinessDay(invoice.SoldAtUtc);
        invoice.ReceiptBranchCode = branch.Code;
        invoice.ReceiptDay = day;
        // An offline receipt carries its final number (branch-register-day-sequence): keep it exactly as printed.
        var final = reportedSoldAtUtc is DateTime printedAt
            ? SaleReceiptNumber.FinalOfflineNumber(invoice.Notes, branch.Code, SaleReceiptNumber.BusinessDay(printedAt)) : null;
        if (final is not null)
        {
            if (await work.SalesInvoices.AnyAsync(i => i.Number == final, ct))
                throw Conflict($"رقم الإيصال {final} مستخدم لفاتورة أخرى.");
            invoice.Number = final;
            invoice.OfflineReference = final;
        }
        else
        {
            var sequence = await work.NextSaleSequenceAsync(branchId, branch.Code, day, ct);
            invoice.ReceiptSequence = sequence;
            invoice.Number = SaleReceiptNumber.Format(branch.Code, day, sequence);
            if (invoice.IsOffline)
                invoice.OfflineReference = SaleReceiptNumber.PrintedReference(invoice.Notes, invoice.ClientSaleId, day);
        }
        foreach (var line in request.Lines.OrderBy(l => l.ProductId).ThenBy(Source))
        {
            var sourceId = Source(line);
            var product = await work.Products.FindAsync(p => p.Id == line.ProductId && p.IsActive, cancellationToken: ct)
                ?? throw Conflict("A product is missing or inactive.");
            var price = await work.BranchProductPrices.FindAsync(p => p.BranchId == branchId && p.ProductId == line.ProductId,
                cancellationToken: ct) ?? throw Conflict("Product pricing is not configured.");
            if (price.Revision != line.PriceRevision && reconciledBy is null)
                throw Conflict(reportedSoldAtUtc.HasValue
                    ? "Pricing changed. Keep this offline sale unchanged for stakeholder reconciliation."
                    : "Pricing changed. Refresh the catalog and review the selling price before submitting a new sale.");
            decimal baseline, minimum;
            decimal? baselineUsd=null,minimumUsd=null,sdgPerUsd=null;Guid? exchangeRateId=null;
            if (reportedSoldAtUtc is DateTime soldAt)
            {
                var history = await work.BranchProductPriceHistories.FindAsync(h => h.BranchProductPriceId == price.Id && h.Revision == line.PriceRevision,
                    cancellationToken: ct) ?? throw Conflict("The requested price revision does not exist.");
                if (history.ChangedAtUtc > soldAt || await work.BranchProductPriceHistories.AnyAsync(
                    h => h.BranchProductPriceId == price.Id && h.Revision > line.PriceRevision && h.ChangedAtUtc <= soldAt, ct))
                    throw Conflict("This pricing revision was not effective at the reported sale time.");
                baselineUsd=history.BaselineUsd;minimumUsd=history.MinimumSellingUsd;sdgPerUsd=history.SdgPerUsd;exchangeRateId=history.ExchangeRateId;
                baseline = history.NewBaselineUnitPrice ?? throw Conflict("Baseline pricing is not configured.");
                minimum = history.NewMinimumSellingPrice ?? throw Conflict("Minimum selling price is not configured.");
            }
            else
            {
                baselineUsd=price.BaselineUsd;minimumUsd=price.MinimumSellingUsd;sdgPerUsd=price.SdgPerUsd;exchangeRateId=price.ExchangeRateId;
                baseline = price.BaselineUnitPrice ?? throw Conflict("Baseline pricing is not configured.");
                minimum = price.MinimumSellingPrice ?? throw Conflict("Minimum selling price is not configured.");
            }
            // A USD-priced sale must retain the exact rate used to produce its local price.
            // Historic SDG-only rows intentionally have no currency snapshot.
            if ((baselineUsd.HasValue || minimumUsd.HasValue) &&
                (sdgPerUsd is null or <= 0 || exchangeRateId is null || exchangeRateId == Guid.Empty))
                throw Conflict("سعر الصرف المرتبط بهذا السعر غير مكتمل. حدّث الأسعار قبل تسجيل البيع.");
            // Enforce the floor from the price revision effective for this sale.
            if (line.SellingUnitPrice < Math.Max(minimum, baseline))
                throw new PriceFloorException(branchId, product.Id, "سعر البيع أقل من الحد المسموح للصنف.");
            var balance = await work.StockBalances.FindAsync(b => b.ProductId == product.Id && b.InventoryLocationId == sourceId,
                trackChanges: true, cancellationToken: ct);
            if (balance is null || balance.Quantity < line.Quantity) throw Conflict("Insufficient stock. The sale was not posted.");
            // BR-FIN-10: a sale (offline ones too) takes the location's moving average USD cost
            // at the moment the server posts it; selling never changes the average itself.
            var purchaseCost = balance.AverageUnitCostUsd
                ?? throw Conflict("Stock purchase cost is incomplete. Contact the stakeholder before selling.");
            var quantityBefore = balance.Quantity;
            StockCostAccounting.Remove(balance, line.Quantity);
            var item = new SalesInvoiceLine
            {
                SalesInvoiceId = invoice.Id, LineNumber = request.Lines.IndexOf(line) + 1, ProductId = product.Id,
                SourceLocationId = sourceId, SourceLocationName = sourceNames[sourceId],
                ProductNameSnapshot = product.Name, ProductSkuSnapshot = product.Sku, Quantity = line.Quantity,
                UnitCostUsdSnapshot = purchaseCost,
                BaselineUsdSnapshot=baselineUsd,MinimumSellingUsdSnapshot=minimumUsd,SdgPerUsdSnapshot=sdgPerUsd,ExchangeRateIdSnapshot=exchangeRateId,
                BaselineUnitPriceSnapshot = baseline, MinimumSellingPriceSnapshot = minimum,
                SellingUnitPrice = line.SellingUnitPrice, PriceRevisionSnapshot = line.PriceRevision
            };
            invoice.Lines.Add(item);
            await work.StockMovements.AddAsync(new() { ProductId = product.Id, InventoryLocationId = sourceId,
                MovementType = StockMovementType.Sale, QuantityBefore = quantityBefore, QuantityAfter = balance.Quantity, QuantityChange = -line.Quantity, SalesInvoiceLineId = item.Id, OccurredAtUtc = now }, ct);
        }
        await invoices.AddAsync(invoice, ct);
        await work.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(false, ToDto(invoice));
    }

}
