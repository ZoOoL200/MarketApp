using System.ComponentModel.DataAnnotations;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Results;
using MarketApp.Application.DTOs.Purchases;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Application.Persistence.Contracts;
using MarketApp.Domain.Entity.Inventory;
using MarketApp.Domain.Entity.Purchasing;
using MarketApp.Domain.Enums;

namespace MarketApp.Application.Services;

public class PurchaseInvoiceService : IPurchaseInvoiceService
{
    private const decimal MaximumStockQuantity =
        999999999999999.999m;

    private readonly IUnitOfWork _unitOfWork;

    public PurchaseInvoiceService(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

    public async Task<PagedResult<PurchaseInvoiceDto>> GetPageAsync(
    PurchaseInvoiceQueryDto query,
    CancellationToken ct = default)
    {
        var search = query.Search?.Trim().ToLowerInvariant()
            ?? string.Empty;

        PurchaseInvoiceStatus? status = query.Status switch
        {
            "Draft" => PurchaseInvoiceStatus.Draft,
            "Posted" => PurchaseInvoiceStatus.Posted,
            "Received" => PurchaseInvoiceStatus.Received,
            "PartiallyReceived" => PurchaseInvoiceStatus.PartiallyReceived,
            _ => null
        };
        // "Receivable": submitted invoices and those still waiting for a shortage, i.e. what the warehouse can receive.
        var receivable = query.Status == "Receivable";
        // A receipt number (GR-...) finds the invoice it was received on.
        var upperSearch = search.ToUpperInvariant();
        var receiptInvoiceIds = search.StartsWith("gr-", StringComparison.Ordinal)
            ? (await _unitOfWork.PurchaseReceipts.GetAllAsync(r => r.Number.Contains(upperSearch), cancellationToken: ct))
                .Select(r => r.PurchaseInvoiceId).Distinct().ToList()
            : [];

        var page = await _unitOfWork.PurchaseInvoices.GetPageAsync(
            pageNumber: query.PageNumber,
            pageSize: query.PageSize,
            orderBy: invoices => invoices
                .OrderByDescending(i => i.CreatedAtUtc)
                .ThenBy(i => i.Id),
            predicate: i =>
                (!query.CentralOnly || i.InventoryLocation.BranchId == null) && (!status.HasValue || i.Status == status.Value)
                && (!receivable || i.Status == PurchaseInvoiceStatus.Posted || i.Status == PurchaseInvoiceStatus.PartiallyReceived)
                &&
                (search == string.Empty ||
                    receiptInvoiceIds.Contains(i.Id) ||
                    i.Number.ToLower().Contains(search) ||
                    (i.SupplierInvoiceNumber != null &&
                        i.SupplierInvoiceNumber.ToLower().Contains(search)) ||
                    (i.Supplier != null &&
                        i.Supplier.Name.ToLower().Contains(search))),
            includes:
            [
                i => i.Lines,
            i => i.Supplier,
            i => i.InventoryLocation
            ],
            cancellationToken: ct);

        var items = await AddDisplayNamesAsync(page.Items, ct);
        var ids = page.Items.Select(i => i.Id).ToList();
        var receipts = (ids.Count == 0 ? [] : await _unitOfWork.PurchaseReceipts.GetAllAsync(r => ids.Contains(r.PurchaseInvoiceId),
            includes: [r => r.Lines], cancellationToken: ct)).ToLookup(r => r.PurchaseInvoiceId);
        items = items.Select(i => i with { Receipts = receipts[i.Id].OrderBy(r => r.ReceivedAtUtc).ThenBy(r => r.Number)
            .Select(r => new PurchaseReceiptSummaryDto(r.Id, r.Number, r.ReceivedAtUtc, r.Lines.Sum(l => l.Quantity))).ToList() }).ToList();

        return new PagedResult<PurchaseInvoiceDto>(
            items,
            page.TotalCount,
            page.PageNumber,
            page.PageSize);
    }

    public async Task<PurchaseInvoiceResult> CreateAsync(
        CreatePurchaseInvoiceDto request,
        CancellationToken cancellationToken = default,
        Guid? financeCreatorId = null)
    {
        var validationError = ValidateRequest(request);

        if (validationError is not null)
        {
            return Failure(
                PurchaseInvoiceResultStatus.InvalidRequest,
                validationError);
        }

        var currency = request.InputCurrency;
        var currencyPerUsd = currency == PurchaseCurrency.Usd ? 1m : request.CurrencyPerUsd!.Value;
        if (request.Lines.Any(l => ToUsd(l.UnitCost, currencyPerUsd) is null))
            return Failure(PurchaseInvoiceResultStatus.InvalidRequest, "سعر الوحدة أصغر من دقة الدولار المدعومة بعد التحويل.");

        await using var transaction = await _unitOfWork.BeginSerializableAsync(cancellationToken);
        var now = DateTime.UtcNow;
        // UAT BUG-05: "today" is the Sudan business day, so an invoice dated today is accepted after local midnight.
        var today = SaleReceiptNumber.BusinessDay(now);
        if (request.InvoiceDate > today)
            return Failure(PurchaseInvoiceResultStatus.InvalidRequest, "تاريخ الفاتورة لا يمكن أن يكون مستقبلياً.");
        var id = Guid.NewGuid();
        var total = request.Lines.Sum(l => l.Quantity * l.UnitCost);
        if (!request.PaidInFull && (request.PaidAmount is not decimal paid || paid < 0 || paid >= total || decimal.Round(paid, 4) != paid))
            return Failure(PurchaseInvoiceResultStatus.InvalidRequest, "أدخل المبلغ المدفوع الآن: من صفر حتى أقل من إجمالي الفاتورة.");

        var invoice = new PurchaseInvoice
        {
            Id = id,
            Number = await _unitOfWork.NextDocumentNumberAsync(DocumentNumber.Purchase, null, now, cancellationToken),
            SupplierId = request.SupplierId,
            InventoryLocationId = request.InventoryLocationId,
            InvoiceDate = request.InvoiceDate,
            SupplierInvoiceNumber =
                NormalizeOptional(request.SupplierInvoiceNumber),
            Notes = NormalizeOptional(request.Notes),
            Currency = currency,
            CurrencyPerUsd = currencyPerUsd,
            Status = PurchaseInvoiceStatus.Draft,
            PaidInFull = request.PaidInFull,
            PaidUpfrontAmount = request.PaidInFull ? 0 : request.PaidAmount!.Value,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        // BR-PUR-02: a purchase created by someone who also holds the finance role is approved at once.
        if (financeCreatorId is Guid financeActor)
        {
            invoice.FinanceApproved = true;
            invoice.FinanceReviewerId = financeActor;
            invoice.FinanceReviewedAtUtc = now;
            invoice.FinanceReviewReason = "اعتماد تلقائي: المنشئ يحمل دور المالية.";
        }

        for (var index = 0; index < request.Lines.Count; index++)
        {
            var line = request.Lines[index];

            invoice.Lines.Add(new PurchaseInvoiceLine
            {
                PurchaseInvoiceId = invoice.Id,
                LineNumber = index + 1,
                ProductId = line.ProductId,
                Quantity = line.Quantity,
                UnitPrice = line.UnitCost,
                UnitCostUsd = ToUsd(line.UnitCost, currencyPerUsd)!.Value
            });
        }

        var referenceError = await ValidateReferencesAsync(
            invoice,
            cancellationToken);

        if (referenceError is not null)
        {
            return referenceError;
        }

        if (!await _unitOfWork.PurchaseCurrencies.AnyAsync(c => c.Code == currency && c.IsActive, cancellationToken))
            return Failure(PurchaseInvoiceResultStatus.InvalidRequest, "عملة الفاتورة غير موجودة في قائمة عملات الشراء أو موقوفة.");

        await _unitOfWork.PurchaseInvoices.AddAsync(
            invoice,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new(
            PurchaseInvoiceResultStatus.Success,
            ToDto(invoice));
    }

    public async Task<PurchaseInvoiceDto?> GetByIdAsync(
    Guid id,
    CancellationToken cancellationToken = default)
    {
        var invoice = await _unitOfWork.PurchaseInvoices.FindAsync(
            predicate: i => i.Id == id,
            includes:
            [
                i => i.Lines,
            i => i.Supplier,
            i => i.InventoryLocation
            ],
            cancellationToken: cancellationToken);

        if (invoice is null)
        {
            return null;
        }

        var items = await AddDisplayNamesAsync(
            [invoice],
            cancellationToken);

        return items[0] with { Receipts = await ReceiptsAsync(invoice.Id, cancellationToken) };
    }

    private async Task<IReadOnlyList<PurchaseReceiptSummaryDto>> ReceiptsAsync(Guid invoiceId, CancellationToken ct) =>
        (await _unitOfWork.PurchaseReceipts.GetAllAsync(r => r.PurchaseInvoiceId == invoiceId, includes: [r => r.Lines], cancellationToken: ct))
        .OrderBy(r => r.ReceivedAtUtc).ThenBy(r => r.Number)
        .Select(r => new PurchaseReceiptSummaryDto(r.Id, r.Number, r.ReceivedAtUtc, r.Lines.Sum(l => l.Quantity))).ToList();

    public async Task<PurchaseInvoiceResult> PostAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var transaction = await _unitOfWork.BeginSerializableAsync(cancellationToken);
        var invoice = await _unitOfWork.PurchaseInvoices.FindAsync(i => i.Id == id, includes: [i => i.Lines], trackChanges: true, cancellationToken: cancellationToken);
        if (invoice is null) return Failure(PurchaseInvoiceResultStatus.NotFound, "Purchase invoice was not found.");
        if (invoice.Status is PurchaseInvoiceStatus.Posted or PurchaseInvoiceStatus.Received) return new(PurchaseInvoiceResultStatus.Success, ToDto(invoice));
        if (invoice.Status != PurchaseInvoiceStatus.Draft || invoice.Lines.Count == 0) return Failure(PurchaseInvoiceResultStatus.Conflict, "Only nonempty drafts may be submitted.");
        if (invoice.FinanceApproved != true)
            return Failure(PurchaseInvoiceResultStatus.Conflict, invoice.FinanceApproved == false
                ? "أعادت المالية هذه الفاتورة. سجّل فاتورة مصححة بعد مراجعة السبب." : "تنتظر الفاتورة موافقة مسؤول المالية.");
        var error = await ValidateReferencesAsync(invoice, cancellationToken);
        if (error is not null) return error;
        invoice.Status = PurchaseInvoiceStatus.Posted;
        invoice.PostedAtUtc = DateTime.UtcNow;
        // Approved 2026-12-11: what was paid at purchase is recorded as a supplier payment when the invoice is posted.
        var paid = invoice.PaidInFull ? invoice.Lines.Sum(l => l.Quantity * l.UnitPrice) : invoice.PaidUpfrontAmount;
        if (paid > 0 && invoice.UpfrontPaymentId is null)
        {
            var payment = new MarketApp.Domain.Entity.Purchasing.SupplierPayment
            {
                ClientPaymentId = new Guid(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"purchase-upfront:{invoice.Id:N}")).AsSpan(0, 16)),
                RequestHash = $"purchase-upfront:{invoice.Id:N}", SupplierId = invoice.SupplierId, Currency = invoice.Currency, Amount = paid,
                PaidOn = invoice.InvoiceDate, Reference = invoice.SupplierInvoiceNumber,
                Note = invoice.PaidInFull ? $"مدفوعة كاملة عند الشراء — {invoice.Number}" : $"دفعة عند الشراء — {invoice.Number}",
                CreatedByUserId = invoice.FinanceReviewerId ?? Guid.Empty
            };
            await _unitOfWork.SupplierPayments.AddAsync(payment, cancellationToken);
            invoice.UpfrontPaymentId = payment.Id;
        }
        invoice.UpdatedAtUtc = invoice.PostedAtUtc.Value;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(PurchaseInvoiceResultStatus.Success, ToDto(invoice));
    }

    public Task<PurchaseInvoiceResult> ReceiveAsync(Guid id, Guid actorUserId, CancellationToken cancellationToken = default)
        => ReceiveAsync(id, actorUserId, null, cancellationToken);

    // Ahmed 2026-12-08: the warehouse receives what actually arrived. A short line stays outstanding; the supplier either
    // sends it later (received on this invoice at the same price) or confirms the shortage and finance closes it.
    // The supplier is owed only for what was received.
    public async Task<PurchaseInvoiceResult> ReceiveAsync(
        Guid id, Guid actorUserId, ReceivePurchaseInvoiceDto? request,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == Guid.Empty) return Failure(PurchaseInvoiceResultStatus.InvalidRequest, "Receiving user is required.");
        var requested = request?.Lines;
        if (requested is not null)
        {
            if (requested.Any(l => l is null)) return Failure(PurchaseInvoiceResultStatus.InvalidRequest, "Invalid receipt line.");
            if (requested.Select(l => l.LineId).Distinct().Count() != requested.Count)
                return Failure(PurchaseInvoiceResultStatus.InvalidRequest, "كل بند يُكتب مرة واحدة في الاستلام.");
            if (requested.Any(l => l.Quantity < 0 || decimal.Round(l.Quantity, 3) != l.Quantity))
                return Failure(PurchaseInvoiceResultStatus.InvalidRequest, "الكمية المستلمة يجب أن تكون صفراً أو أكثر وبثلاث خانات عشرية على الأكثر.");
        }
        var clientReceiptId = request?.ClientReceiptId;
        if (clientReceiptId == Guid.Empty) return Failure(PurchaseInvoiceResultStatus.InvalidRequest, "ClientReceiptId must not be empty.");
        var hash = clientReceiptId is null ? null : Hash(new
        {
            id, actorUserId, clientReceiptId,
            lines = requested?.OrderBy(l => l.LineId).Select(l => new { l.LineId, l.Quantity })
        });

        await using var transaction = await _unitOfWork.BeginSerializableAsync(cancellationToken);
        if (clientReceiptId is Guid receiptKey)
        {
            var previous = await _unitOfWork.PurchaseReceipts.FindAsync(r => r.ClientReceiptId == receiptKey, cancellationToken: cancellationToken);
            if (previous is not null)
            {
                if (previous.RequestHash != hash)
                    return Failure(PurchaseInvoiceResultStatus.Conflict, "This client identifier was already used with different data or a different user.");
                var replayed = await _unitOfWork.PurchaseInvoices.FindAsync(i => i.Id == id, includes: [i => i.Lines], cancellationToken: cancellationToken);
                return replayed is null
                    ? Failure(PurchaseInvoiceResultStatus.NotFound, "Purchase invoice was not found.")
                    : new(PurchaseInvoiceResultStatus.Success, ToDto(replayed));
            }
        }

        var invoice = await _unitOfWork.PurchaseInvoices.FindAsync(
            predicate: i => i.Id == id,
            includes: [i => i.Lines],
            trackChanges: true,
            cancellationToken: cancellationToken);

        if (invoice is null)
        {
            return Failure(
                PurchaseInvoiceResultStatus.NotFound,
                "Purchase invoice was not found.");
        }

        // A repeated whole-invoice receipt must not credit stock twice.
        if (invoice.Status == PurchaseInvoiceStatus.Received && requested is null && clientReceiptId is null)
        {
            return new(
                PurchaseInvoiceResultStatus.Success,
                ToDto(invoice));
        }

        if (invoice.Status is not (PurchaseInvoiceStatus.Posted or PurchaseInvoiceStatus.PartiallyReceived))
        {
            return Failure(
                PurchaseInvoiceResultStatus.Conflict,
                invoice.Status == PurchaseInvoiceStatus.Received
                    ? "استُلمت هذه الفاتورة بالكامل أو أُغلق نقصها."
                    : "Only submitted purchase invoices can be received.");
        }

        if (invoice.Lines.Count == 0)
        {
            return Failure(
                PurchaseInvoiceResultStatus.InvalidRequest,
                "The invoice must contain at least one line.");
        }

        // References may have been deactivated since draft creation.
        var referenceError = await ValidateReferencesAsync(
            invoice,
            cancellationToken);

        if (referenceError is not null)
        {
            return referenceError;
        }

        var byId = invoice.Lines.ToDictionary(l => l.Id);
        var quantities = new Dictionary<Guid, decimal>();
        if (requested is null)
        {
            foreach (var line in invoice.Lines) quantities[line.Id] = line.OutstandingQuantity;
        }
        else
        {
            foreach (var item in requested)
            {
                if (!byId.TryGetValue(item.LineId, out var line))
                    return Failure(PurchaseInvoiceResultStatus.InvalidRequest, "البند لا يتبع هذه الفاتورة.");
                // A surplus is not part of this invoice; the supplier and purchasing settle it separately.
                if (item.Quantity > line.OutstandingQuantity)
                    return Failure(PurchaseInvoiceResultStatus.InvalidRequest,
                        $"البند {line.LineNumber}: المستلم أكثر من المتبقي ({line.OutstandingQuantity:0.###}).");
                quantities[line.Id] = item.Quantity;
            }
        }
        if (quantities.Values.Sum() <= 0)
            return Failure(PurchaseInvoiceResultStatus.InvalidRequest, "لم يُستلم أي صنف. إذا لم يصل شيء فلا تسجّل استلاماً.");

        var runningQuantities = new Dictionary<Guid, decimal>();
        var arriving = invoice.Lines.Where(l => quantities.GetValueOrDefault(l.Id) > 0).ToList();
        // Group repeated products so each balance is updated once.
        foreach (var group in arriving.GroupBy(l => l.ProductId))
        {
            var productId = group.Key;
            var receivedQuantity = group.Sum(l => quantities[l.Id]);

            var balance = await _unitOfWork.StockBalances.FindAsync(
                predicate: s =>
                    s.ProductId == productId &&
                    s.InventoryLocationId == invoice.InventoryLocationId,
                trackChanges: true,
                cancellationToken: cancellationToken);

            var currentQuantity = balance?.Quantity ?? 0m;
            runningQuantities[productId] = currentQuantity;

            if (receivedQuantity > MaximumStockQuantity - currentQuantity)
            {
                return Failure(
                    PurchaseInvoiceResultStatus.Conflict,
                    $"Receiving product '{productId}' would exceed " +
                    "the supported stock quantity.");
            }

            if (balance is null)
            {
                balance = new StockBalance
                {
                    ProductId = productId,
                    InventoryLocationId = invoice.InventoryLocationId,
                    Quantity = 0
                };

                await _unitOfWork.StockBalances.AddAsync(
                    balance,
                    cancellationToken);
            }
            // BR-FIN-01: inventory cost enters in USD at the invoice's own rate.
            await StockCostAccounting.ReceiveAsync(_unitOfWork, balance, receivedQuantity,
                group.Sum(l => quantities[l.Id] * l.UnitCostUsd) / receivedQuantity,
                $"Purchase receipt {invoice.Number}", cancellationToken);
        }

        var now = DateTime.UtcNow;
        var receipt = new PurchaseReceipt
        {
            Number = await _unitOfWork.NextDocumentNumberAsync(DocumentNumber.Receipt, null, now, cancellationToken),
            ClientReceiptId = clientReceiptId ?? Guid.NewGuid(),
            RequestHash = hash ?? string.Empty,
            PurchaseInvoiceId = invoice.Id,
            ReceivedByUserId = actorUserId,
            ReceivedAtUtc = now
        };

        foreach (var line in arriving.OrderBy(l => l.LineNumber))
        {
            var quantity = quantities[line.Id];
            var before = runningQuantities[line.ProductId];
            runningQuantities[line.ProductId] = before + quantity;
            var movement = new StockMovement
            {
                ProductId = line.ProductId,
                InventoryLocationId = invoice.InventoryLocationId,
                MovementType = StockMovementType.PurchaseReceipt,
                QuantityBefore = before, QuantityAfter = before + quantity,
                QuantityChange = quantity,
                PurchaseInvoiceLineId = line.Id,
                OccurredAtUtc = now
            };

            await _unitOfWork.StockMovements.AddAsync(
                movement,
                cancellationToken);
            line.ReceivedQuantity += quantity;
            receipt.Lines.Add(new PurchaseReceiptLine { PurchaseReceiptId = receipt.Id, PurchaseInvoiceLineId = line.Id, Quantity = quantity });
        }
        await _unitOfWork.PurchaseReceipts.AddAsync(receipt, cancellationToken);

        invoice.Status = invoice.Lines.All(l => l.OutstandingQuantity == 0)
            ? PurchaseInvoiceStatus.Received
            : PurchaseInvoiceStatus.PartiallyReceived;
        invoice.ReceivedAtUtc = now;
        invoice.ReceivedByUserId = actorUserId;
        invoice.UpdatedAtUtc = now;

        // Save the invoice, balances, movements and the receipt together.
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new(
            PurchaseInvoiceResultStatus.Success,
            ToDto(invoice) with { Receipts = await ReceiptsAsync(invoice.Id, cancellationToken) });
    }

    // The supplier confirmed it will not send the rest: finance writes the outstanding quantity off the invoice.
    // No stock moves (it never arrived) and the supplier is owed only for what was received.
    public async Task<PurchaseInvoiceResult> CloseShortageAsync(
        Guid id, Guid actorUserId, ClosePurchaseShortageDto request,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == Guid.Empty) return Failure(PurchaseInvoiceResultStatus.InvalidRequest, "User is required.");
        var reason = request?.Reason?.Trim() ?? string.Empty;
        if (reason.Length < 3 || reason.Length > 1000)
            return Failure(PurchaseInvoiceResultStatus.InvalidRequest, "اكتب ما أكّده المورّد عن النقص.");

        await using var transaction = await _unitOfWork.BeginSerializableAsync(cancellationToken);
        var invoice = await _unitOfWork.PurchaseInvoices.FindAsync(
            predicate: i => i.Id == id,
            includes: [i => i.Lines],
            trackChanges: true,
            cancellationToken: cancellationToken);
        if (invoice is null) return Failure(PurchaseInvoiceResultStatus.NotFound, "Purchase invoice was not found.");
        if (invoice.ShortageClosedAtUtc is not null)
        {
            return invoice.ShortageClosedByUserId == actorUserId && invoice.ShortageCloseReason == reason
                ? new(PurchaseInvoiceResultStatus.Success, ToDto(invoice))
                : Failure(PurchaseInvoiceResultStatus.Conflict, "أُغلق نقص هذه الفاتورة من قبل.");
        }
        if (invoice.Status != PurchaseInvoiceStatus.PartiallyReceived)
            return Failure(PurchaseInvoiceResultStatus.Conflict, "لا يوجد نقص مفتوح في هذه الفاتورة.");

        foreach (var line in invoice.Lines) line.ShortageClosedQuantity += line.OutstandingQuantity;
        var now = DateTime.UtcNow;
        invoice.Status = PurchaseInvoiceStatus.Received;
        invoice.ShortageClosedAtUtc = now;
        invoice.ShortageClosedByUserId = actorUserId;
        invoice.ShortageCloseReason = reason;
        invoice.UpdatedAtUtc = now;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(PurchaseInvoiceResultStatus.Success, ToDto(invoice));
    }

    private static string Hash(object value) => Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(value)));

    private async Task<PurchaseInvoiceResult?> ValidateReferencesAsync(
        PurchaseInvoice invoice,
        CancellationToken cancellationToken)
    {
        var supplier = await _unitOfWork.Suppliers.FindAsync(
            predicate: s => s.Id == invoice.SupplierId,
            cancellationToken: cancellationToken);

        if (supplier is null)
        {
            return Failure(
                PurchaseInvoiceResultStatus.InvalidRequest,
                "Supplier does not exist.");
        }

        if (!supplier.IsActive)
        {
            return Failure(
                PurchaseInvoiceResultStatus.Conflict,
                "Supplier is inactive.");
        }

        var location = await _unitOfWork.InventoryLocations.FindAsync(
            predicate: l => l.Id == invoice.InventoryLocationId,
            includes: [l => l.Branch!],
            cancellationToken: cancellationToken);

        if (location is null)
        {
            return Failure(
                PurchaseInvoiceResultStatus.InvalidRequest,
                "Inventory location does not exist.");
        }

        if (location.BranchId.HasValue) return Failure(PurchaseInvoiceResultStatus.InvalidRequest, "Purchases must be received into a central warehouse.");
        if (!location.IsActive)
        {
            return Failure(
                PurchaseInvoiceResultStatus.Conflict,
                "Inventory location is inactive.");
        }

        if (location.BranchId.HasValue &&
            location.Branch?.IsActive != true)
        {
            return Failure(
                PurchaseInvoiceResultStatus.Conflict,
                "The location's branch is inactive.");
        }

        foreach (var productId in invoice.Lines
                     .Select(l => l.ProductId)
                     .Distinct())
        {
            var product = await _unitOfWork.Products.FindAsync(
                predicate: p => p.Id == productId,
                cancellationToken: cancellationToken);

            if (product is null)
            {
                return Failure(
                    PurchaseInvoiceResultStatus.InvalidRequest,
                    $"Product '{productId}' does not exist.");
            }

            if (!product.IsActive)
            {
                return Failure(
                    PurchaseInvoiceResultStatus.Conflict,
                    $"Product '{productId}' is inactive.");
            }
        }

        return null;
    }

    private static string? ValidateRequest(
        CreatePurchaseInvoiceDto request)
    {
        var results = new List<ValidationResult>();

        if (!Validator.TryValidateObject(
                request,
                new ValidationContext(request),
                results,
                validateAllProperties: true))
        {
            return results[0].ErrorMessage ?? "Invalid invoice.";
        }

        // TryValidateObject does not recursively validate child objects.
        foreach (var line in request.Lines)
        {
            results.Clear();

            if (!Validator.TryValidateObject(
                    line,
                    new ValidationContext(line),
                    results,
                    validateAllProperties: true))
            {
                return results[0].ErrorMessage ?? "Invalid invoice line.";
            }
        }

        return null;
    }

    // Converts an invoice-currency amount to USD; null when it would round to zero.
    internal static decimal? ToUsd(decimal amount, decimal currencyPerUsd)
    {
        var usd = decimal.Round(amount / currencyPerUsd, 6, MidpointRounding.AwayFromZero);
        return amount > 0 && usd == 0 ? null : usd;
    }

    private static PurchaseInvoiceDto ToDto(PurchaseInvoice invoice)
    {
        var lines = invoice.Lines
            .OrderBy(l => l.LineNumber)
            .Select(l => new PurchaseInvoiceLineDto(
                l.Id,
                l.LineNumber,
                l.ProductId,
                l.Quantity,
                l.UnitPrice,
                (l.Quantity - l.ShortageClosedQuantity) * l.UnitPrice)
            {
                UnitCostUsd = l.UnitCostUsd,
                LineAmountUsd = decimal.Round((l.Quantity - l.ShortageClosedQuantity) * l.UnitCostUsd, 6, MidpointRounding.AwayFromZero),
                ReceivedQuantity = l.ReceivedQuantity,
                ShortageClosedQuantity = l.ShortageClosedQuantity,
                OutstandingQuantity = invoice.Status is PurchaseInvoiceStatus.Posted or PurchaseInvoiceStatus.PartiallyReceived ? l.OutstandingQuantity : 0
            })
            .ToList();

        return new PurchaseInvoiceDto(
            invoice.Id,
            invoice.Number,
            invoice.SupplierInvoiceNumber,
            invoice.SupplierId,
            invoice.InventoryLocationId,
            invoice.InvoiceDate,
            invoice.Status.ToString(),
            invoice.Notes,
            invoice.CreatedAtUtc,
            invoice.PostedAtUtc,
            lines.Sum(l => l.LineAmount),
            lines) { ReceivedAtUtc = invoice.ReceivedAtUtc, ReceivedByUserId = invoice.ReceivedByUserId,
            FinanceApproved = invoice.FinanceApproved, FinanceReviewReason = invoice.FinanceReviewReason,
            Currency = invoice.Currency, CurrencyPerUsd = invoice.CurrencyPerUsd,
            ShortageClosedAtUtc = invoice.ShortageClosedAtUtc, ShortageCloseReason = invoice.ShortageCloseReason,
            TotalUsd = lines.Sum(l => l.LineAmountUsd), PaidInFull = invoice.PaidInFull, PaidUpfrontAmount = invoice.PaidUpfrontAmount };
    }

    private static PurchaseInvoiceResult Failure(
        PurchaseInvoiceResultStatus status,
        string error)
    {
        return new(status, Error: error);
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();
    }

    private async Task<IReadOnlyList<PurchaseInvoiceDto>>
    AddDisplayNamesAsync(
        IReadOnlyList<PurchaseInvoice> invoices,
        CancellationToken cancellationToken)
    {
        if (invoices.Count == 0)
        {
            return [];
        }

        var productIds = invoices
            .SelectMany(i => i.Lines)
            .Select(l => l.ProductId)
            .Distinct()
            .ToArray();

        var products = await _unitOfWork.Products.GetAllAsync(
            predicate: p => productIds.Contains(p.Id),
            cancellationToken: cancellationToken);

        var productsById = products.ToDictionary(p => p.Id);

        return invoices.Select(invoice =>
        {
            var dto = ToDto(invoice);

            var lines = dto.Lines.Select(line =>
            {
                productsById.TryGetValue(
                    line.ProductId,
                    out var product);

                return line with
                {
                    ProductName = product?.Name,
                    ProductSku = product?.Sku
                };
            }).ToList();

            return dto with
            {
                SupplierName = invoice.Supplier?.Name,
                InventoryLocationName = invoice.InventoryLocation?.Name,
                Lines = lines
            };
        }).ToList();
    }

}