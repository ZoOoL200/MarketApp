using System.ComponentModel.DataAnnotations;
using MarketApp.Application.Common.Results;
using MarketApp.Application.DTOs.StockTransfers;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Application.Persistence.Contracts;
using MarketApp.Domain.Entity.Inventory;
using MarketApp.Domain.Entity.Pricing;
using MarketApp.Domain.Enums;

namespace MarketApp.Application.Services;

public class StockTransferService : IStockTransferService
{
    private const decimal MaximumStockQuantity =
        999999999999999.999m;

    private readonly IUnitOfWork _unitOfWork;

    public StockTransferService(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

    public async Task<MarketApp.Application.Common.PagedResult<StockTransferDto>> GetPageAsync(MarketApp.Application.DTOs.Sales.PageQuery query, CancellationToken ct = default)
    {
        var page = await _unitOfWork.StockTransfers.GetPageAsync(query.PageNumber, query.PageSize,
            q => q.OrderByDescending(i => i.CreatedAtUtc).ThenBy(i => i.Id), includes: [i => i.Lines], cancellationToken: ct);
        return new(page.Items.Select(ToDto).ToList(), page.TotalCount, page.PageNumber, page.PageSize);
    }

    public async Task<StockTransferResult> CreateAsync(
        CreateStockTransferDto request,
        CancellationToken cancellationToken = default)
    {
        var validationError = ValidateRequest(request);

        if (validationError is not null)
        {
            return Failure(
                StockTransferResultStatus.InvalidRequest,
                validationError);
        }

        await using var transaction=await _unitOfWork.BeginSerializableAsync(cancellationToken);
        var rate=await UsdPriceMath.ActiveRateAsync(_unitOfWork,cancellationToken);
        var now = DateTime.UtcNow;
        var id = Guid.NewGuid();

        var transfer = new StockTransfer
        {
            Id = id,
            SourceLocationId = request.SourceLocationId,
            DestinationLocationId = request.DestinationLocationId,
            Notes = string.IsNullOrWhiteSpace(request.Notes)
                ? null
                : request.Notes.Trim(),
            Status = StockTransferStatus.Draft,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        for (var index = 0; index < request.Lines.Count; index++)
        {
            var line = request.Lines[index];

            transfer.Lines.Add(new StockTransferLine
            {
                StockTransferId = transfer.Id,
                LineNumber = index + 1,
                ProductId = line.ProductId,
                Quantity = line.Quantity,
                BaselineUnitPrice = 0m // Only Finance may supply destination prices.
            });
        }

        var referenceError = await ValidateDispatchReferencesAsync(
            transfer,
            cancellationToken);

        if (referenceError is not null)
        {
            return referenceError;
        }

        var destination = await _unitOfWork.InventoryLocations.FindAsync(
            predicate: l => l.Id == transfer.DestinationLocationId,
            cancellationToken: cancellationToken);

        var branchId = destination!.BranchId;
        var productIds = transfer.Lines.Select(l => l.ProductId).Distinct().ToArray();
        var prices = await _unitOfWork.BranchProductPrices.GetAllAsync(
            predicate: p => p.BranchId == branchId && productIds.Contains(p.ProductId),
            cancellationToken: cancellationToken);
        var baselineRevisions = prices.ToDictionary(p => p.ProductId, p => p.BaselineRevision);

        foreach (var line in transfer.Lines)
        {
            line.BaselineRevisionAtCreation = branchId.HasValue ? baselineRevisions.GetValueOrDefault(line.ProductId) : null;
        }

        var source = await _unitOfWork.InventoryLocations.FindAsync(predicate: l => l.Id == transfer.SourceLocationId, cancellationToken: cancellationToken);
        transfer.FinalLocationId = request.FinalLocationId;
        if (request.FinalLocationId is Guid finalId)
        {
            var final = await _unitOfWork.InventoryLocations.FindAsync(l => l.Id == finalId && l.IsActive, cancellationToken: cancellationToken);
            if (source!.BranchId is null || destination.BranchId is not null || final?.BranchId is null || final.BranchId == source.BranchId)
                return Failure(StockTransferResultStatus.InvalidRequest, "اختر مخزناً نهائياً في فرع آخر عبر المركزي.");
        }
        if (source!.BranchId is Guid sourceBranch && (destination.BranchId is null || destination.BranchId == sourceBranch))
        {
            var sourcePrices = await _unitOfWork.BranchProductPrices.GetAllAsync(predicate: p => p.BranchId == sourceBranch && productIds.Contains(p.ProductId), cancellationToken: cancellationToken);
            foreach (var line in transfer.Lines)
            {
                line.BaselineUnitPrice = sourcePrices.FirstOrDefault(p => p.ProductId == line.ProductId)?.BaselineUnitPrice ?? 0m;
                line.BaselineRevisionAtCreation = null; // Internal/return transfers never revise branch baseline.
            }
        }
        if(rate is not null && source.BranchId == destination.BranchId)
            foreach(var line in transfer.Lines){line.BaselineUsd=UsdPriceMath.ToUsd(line.BaselineUnitPrice,rate.SdgPerUsd);line.ExchangeRateId=rate.Id;}
        // TR-<source branch>-yyyyMMdd-0001; a transfer out of the central warehouse has no branch part.
        var sourceBranchCode = source.BranchId is Guid sourceBranchId
            ? (await _unitOfWork.Branches.FindAsync(b => b.Id == sourceBranchId, cancellationToken: cancellationToken))?.Code
            : null;
        transfer.Number = await _unitOfWork.NextDocumentNumberAsync(DocumentNumber.Transfer, sourceBranchCode, now, cancellationToken);
        await _unitOfWork.StockTransfers.AddAsync(
            transfer,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Success(transfer);
    }

    public async Task<StockTransferDto?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var transfer = await _unitOfWork.StockTransfers.FindAsync(
            predicate: t => t.Id == id,
            includes: [t => t.Lines],
            cancellationToken: cancellationToken);

        return transfer is null ? null : ToDto(transfer);
    }

    public Task<StockTransferResult> ShipAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return ExecuteStockActionAsync(
            id,
            receiving: false,
            actorUserId: null,
            cancellationToken: cancellationToken);
    }

    public Task<StockTransferResult> ReceiveAsync(
        Guid id,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
        => ReceiveAsync(id, actorUserId, null, cancellationToken);

    public Task<StockTransferResult> ReceiveAsync(
        Guid id,
        Guid actorUserId,
        ReceiveStockTransferDto? receipt,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == Guid.Empty)
        {
            return Task.FromResult(Failure(
                StockTransferResultStatus.InvalidRequest,
                "An authenticated user ID is required to receive a transfer."));
        }

        return ExecuteStockActionAsync(
            id,
            receiving: true,
            actorUserId: actorUserId,
            cancellationToken: cancellationToken,
            receipt: receipt);
    }

    private async Task<StockTransferResult> ExecuteStockActionAsync(
        Guid id,
        bool receiving,
        Guid? actorUserId,
        CancellationToken cancellationToken,
        ReceiveStockTransferDto? receipt = null)
    {
        await using var transaction=await _unitOfWork.BeginSerializableAsync(cancellationToken);
        var rate=await UsdPriceMath.ActiveRateAsync(_unitOfWork,cancellationToken);
        var transfer = await _unitOfWork.StockTransfers.FindAsync(
            predicate: t => t.Id == id,
            includes: [t => t.Lines],
            trackChanges: true,
            cancellationToken: cancellationToken);

        if (transfer is null)
        {
            return Failure(
                StockTransferResultStatus.NotFound,
                "Stock transfer was not found.");
        }

        // Repeated successful actions do not change stock again.
        if (receiving &&
            transfer.Status == StockTransferStatus.Received)
        {
            return Success(transfer);
        }

        if (!receiving &&
            (transfer.Status == StockTransferStatus.InTransit ||
             transfer.Status == StockTransferStatus.Received))
        {
            return Success(transfer);
        }

        var expectedStatus = receiving
            ? StockTransferStatus.InTransit
            : StockTransferStatus.Draft;

        if (transfer.Status != expectedStatus)
        {
            return Failure(
                StockTransferResultStatus.Conflict,
                receiving
                    ? "Only an in-transit transfer can be received."
                    : "Only a draft transfer can be shipped.");
        }

        if (!receiving)
        {
            var source = await _unitOfWork.InventoryLocations.FindAsync(l => l.Id == transfer.SourceLocationId, cancellationToken: cancellationToken);
            var destination = await _unitOfWork.InventoryLocations.FindAsync(l => l.Id == transfer.DestinationLocationId, cancellationToken: cancellationToken);
            if (transfer.FinalLocationId is Guid finalId &&
                !await _unitOfWork.InventoryLocations.AnyAsync(l=>l.Id==finalId && l.IsActive && l.BranchId!=null &&
                    l.Branch != null && l.Branch.IsActive,cancellationToken))
                return Failure(StockTransferResultStatus.Conflict,"المخزن النهائي غير نشط. ألغِ المسودة وأنشئ مساراً صالحاً.");
            if (source is not null && destination is not null && source.BranchId != destination.BranchId && (destination.BranchId != null || transfer.FinalLocationId != null))
            {
                if (transfer.FinanceReviewerId is null)
                    return Failure(StockTransferResultStatus.Conflict, "بانتظار موافقة المالية قبل الشحن.");
                if (destination.BranchId is null && transfer.CentralReviewerId is null)
                    return Failure(StockTransferResultStatus.Conflict, "بانتظار قبول مسؤول المخزن المركزي قبل الشحن.");
            }
        }
        if (transfer.Lines.Count == 0)
        {
            return Failure(
                StockTransferResultStatus.InvalidRequest,
                "The transfer must contain at least one line.");
        }

        // Validate the route and activity before either stock-changing action.
        {
            var referenceError = await ValidateDispatchReferencesAsync(
                transfer,
                cancellationToken);

            if (referenceError is not null)
            {
                return referenceError;
            }
        }

        if (receiving)
        {
            // BR-TRF: the receiver declares shortage and damage in the one receipt; the rest enters the stock.
            var losses = receipt?.Lines ?? [];
            var byLine = transfer.Lines.ToDictionary(l => l.Id);
            if (losses.Any(l => l is null) || losses.Select(l => l.StockTransferLineId).Distinct().Count() != losses.Count)
                return Failure(StockTransferResultStatus.InvalidRequest, "اذكر كل بند مرة واحدة.");
            foreach (var loss in losses)
            {
                if (!byLine.TryGetValue(loss.StockTransferLineId, out var line))
                    return Failure(StockTransferResultStatus.InvalidRequest, "البند لا يتبع هذا التحويل.");
                if (loss.ShortQuantity < 0 || loss.DamagedQuantity < 0 || loss.ShortQuantity + loss.DamagedQuantity > line.Quantity ||
                    decimal.Round(loss.ShortQuantity, 3) != loss.ShortQuantity || decimal.Round(loss.DamagedQuantity, 3) != loss.DamagedQuantity)
                    return Failure(StockTransferResultStatus.InvalidRequest, "النقص والتالف لا يتجاوزان كمية البند.");
                if (loss.SurplusQuantity < 0 || decimal.Round(loss.SurplusQuantity, 3) != loss.SurplusQuantity)
                    return Failure(StockTransferResultStatus.InvalidRequest, "كمية الزيادة غير صحيحة.");
                if (loss.SurplusQuantity > 0 && loss.ShortQuantity > 0)
                    return Failure(StockTransferResultStatus.InvalidRequest, "لا يجتمع نقص وزيادة في البند نفسه.");
                line.ShortQuantity = loss.ShortQuantity; line.DamagedQuantity = loss.DamagedQuantity; line.SurplusQuantity = loss.SurplusQuantity;
            }
            var note = string.IsNullOrWhiteSpace(receipt?.Note) ? null : receipt!.Note!.Trim();
            if (losses.Any(l => l.ShortQuantity + l.DamagedQuantity + l.SurplusQuantity > 0) && (note is null || note.Length < 3))
                return Failure(StockTransferResultStatus.InvalidRequest, "اكتب ملاحظة توضح النقص أو التلف أو الزيادة.");
            transfer.ReceiptNote = note; transfer.ReceivedByUserId = actorUserId;
        }

        var locationId = receiving
            ? transfer.DestinationLocationId
            : transfer.SourceLocationId;

        // First validate every balance without changing quantities.
        var changes = new List<(
            StockBalance Balance,
            decimal Quantity,
            bool IsNew)>();

        foreach (var group in transfer.Lines.GroupBy(l => l.ProductId))
        {
            var productId = group.Key;
            var quantity = group.Sum(Moved);

            var balance = await _unitOfWork.StockBalances.FindAsync(
                predicate: s =>
                    s.ProductId == productId &&
                    s.InventoryLocationId == locationId,
                trackChanges: true,
                cancellationToken: cancellationToken);

            if (!receiving &&
                (balance is null || balance.Quantity < quantity))
            {
                return Failure(
                    StockTransferResultStatus.Conflict,
                    $"Insufficient source stock for product '{productId}'.");
            }

            var isNew = balance is null;

            balance ??= new StockBalance
            {
                ProductId = productId,
                InventoryLocationId = locationId,
                Quantity = 0
            };

            if (receiving &&
                quantity > MaximumStockQuantity - balance.Quantity)
            {
                return Failure(
                    StockTransferResultStatus.Conflict,
                    $"Receiving product '{productId}' would exceed " +
                    "the supported stock quantity.");
            }

            changes.Add((balance, quantity, isNew));
        }

        // Prepare every price change before mutating any tracked entity.
        var priceChanges = new List<ReceiptPriceChange>();
        if (receiving)
        {
            var prepared = await PrepareReceiptPricesAsync(transfer, cancellationToken);
            if (prepared.Error is not null)
            {
                return prepared.Error;
            }

            priceChanges = prepared.Changes;
            if(rate is not null)
            {
                priceChanges=priceChanges.Where(c=>c.Line.BaselineUsd.HasValue).ToList();
                foreach(var c in priceChanges)
                    if(c.Line.MinimumUsd is null && c.Price.MinimumSellingUsd is decimal min&&min<c.Line.BaselineUsd)
                        throw new MarketApp.Application.Common.Exceptions.PriceFloorException(c.Price.BranchId,c.Price.ProductId);
            }
        }

        var runningQuantities = changes.ToDictionary(c => c.Balance.ProductId, c => c.Balance.Quantity);
        foreach (var change in changes)
        {
            var lines = transfer.Lines.Where(l => l.ProductId == change.Balance.ProductId).ToList();
            if (change.Quantity == 0) continue; // Everything of this product was short or damaged.
            if (receiving)
                await StockCostAccounting.ReceiveAsync(_unitOfWork, change.Balance, change.Quantity,
                    lines.Any(l => l.UnitCostUsdSnapshot is null) ? null
                        : lines.Sum(l => Moved(l) * l.UnitCostUsdSnapshot!.Value) / change.Quantity,
                    $"Transfer receipt {transfer.Number}", cancellationToken);
            else
            {
                foreach (var line in lines) line.UnitCostUsdSnapshot = change.Balance.AverageUnitCostUsd;
                change.Balance.Quantity -= change.Quantity;
            }

            if (change.IsNew)
            {
                await _unitOfWork.StockBalances.AddAsync(
                    change.Balance,
                    cancellationToken);
            }
        }

        var now = DateTime.UtcNow;

        // Preserve timestamp ordering if the system clock moved backwards.
        if (receiving &&
            transfer.ShippedAtUtc is DateTime shippedAt &&
            now < shippedAt)
        {
            now = shippedAt;
        }

        foreach (var change in priceChanges)
        {
            if (now < change.Price.UpdatedAtUtc)
            {
                now = change.Price.UpdatedAtUtc;
            }
        }

        foreach (var change in priceChanges)
        {
            var price = change.Price;
            if (change.Line.MinimumUsd.HasValue)
            {
                var reviewRate = rate;
                if (reviewRate is null && await _unitOfWork.ExchangeRateStates.FindAsync(x => x.Id == 1, cancellationToken: cancellationToken) is { } state)
                    reviewRate = await _unitOfWork.ExchangeRates.FindAsync(x => x.Id == state.CurrentRateId, cancellationToken: cancellationToken);
                var reviewed = change.Line;
                BranchProductPriceHistory h;
                if (reviewRate is not null)
                    h = UsdPriceMath.Apply(price, reviewed.BaselineUsd, reviewed.MinimumUsd, reviewRate, actorUserId,
                        $"Received transfer {transfer.Number}.", BranchPriceChangeType.TransferReceipt, now, true);
                else
                {
                    h = new() { BranchProductPrice=price, BranchProductPriceId=price.Id, Revision=price.Revision+1,
                        OldBaselineUnitPrice=price.BaselineUnitPrice, OldMinimumSellingPrice=price.MinimumSellingPrice,
                        BaselineUsd=reviewed.BaselineUsd, MinimumSellingUsd=reviewed.MinimumUsd,
                        ChangedAtUtc=now, ChangedByUserId=actorUserId, ChangeType=BranchPriceChangeType.TransferReceipt,
                        Reason=$"Received transfer {transfer.Number} before first exchange rate." };
                    price.BaselineUnitPrice=null; price.MinimumSellingPrice=null; price.ExchangeRateId=null; price.SdgPerUsd=null;
                    price.BaselineUsd=reviewed.BaselineUsd; price.MinimumSellingUsd=reviewed.MinimumUsd;
                    price.Revision++; price.BaselineRevision=price.Revision; price.UpdatedAtUtc=now;
                }
                h.StockTransferLineId=reviewed.Id; price.SuggestedUsd=reviewed.SuggestedUsd;
                if(change.IsNew) await _unitOfWork.BranchProductPrices.AddAsync(price,cancellationToken);
                await _unitOfWork.BranchProductPriceHistories.AddAsync(h,cancellationToken);
                continue;
            }
            if(rate is not null)
            {
                if(change.IsNew)price.Revision=0;
                var history=UsdPriceMath.Apply(price,change.Line.BaselineUsd,price.MinimumSellingUsd,rate,actorUserId,
                    $"Received transfer {transfer.Number}.",BranchPriceChangeType.TransferReceipt,now,true);
                history.StockTransferLineId=change.Line.Id;
                if(change.IsNew)await _unitOfWork.BranchProductPrices.AddAsync(price,cancellationToken);
                await _unitOfWork.BranchProductPriceHistories.AddAsync(history,cancellationToken);continue;
            }
            var oldBaseline = price.BaselineUnitPrice;
            price.BaselineUnitPrice = change.Line.BaselineUnitPrice;
            price.Revision++;
            price.BaselineRevision = price.Revision;
            price.UpdatedAtUtc = now;

            if (change.IsNew)
            {
                await _unitOfWork.BranchProductPrices.AddAsync(price, cancellationToken);
            }

            await _unitOfWork.BranchProductPriceHistories.AddAsync(
                new BranchProductPriceHistory
                {
                    BranchProductPriceId = price.Id,
                    BranchProductPrice = price,
                    Revision = price.Revision,
                    OldBaselineUnitPrice = oldBaseline,
                    NewBaselineUnitPrice = price.BaselineUnitPrice,
                    OldMinimumSellingPrice = price.MinimumSellingPrice,
                    NewMinimumSellingPrice = price.MinimumSellingPrice,
                    ChangeType = BranchPriceChangeType.TransferReceipt,
                    Reason = $"Received transfer {transfer.Number}.",
                    ChangedAtUtc = now,
                    ChangedByUserId = actorUserId,
                    StockTransferLineId = change.Line.Id
                },
                cancellationToken);
        }

        foreach (var line in transfer.Lines.OrderBy(l => l.LineNumber))
        {
            if (Moved(line) == 0) continue;
            var before = runningQuantities[line.ProductId];
            await _unitOfWork.StockMovements.AddAsync(
                new StockMovement
                {
                    ProductId = line.ProductId,
                    InventoryLocationId = locationId,
                    MovementType = receiving
                        ? StockMovementType.TransferIn
                        : StockMovementType.TransferOut,
                    QuantityBefore = before,
                    QuantityAfter = runningQuantities[line.ProductId] = before + (receiving ? Moved(line) : -Moved(line)),
                    QuantityChange = receiving
                        ? Moved(line)
                        : -Moved(line),
                    StockTransferLineId = line.Id,
                    OccurredAtUtc = now
                },
                cancellationToken);
        }

        transfer.UpdatedAtUtc = now;

        if (receiving)
        {
            transfer.Status = StockTransferStatus.Received;
            transfer.ReceivedAtUtc = now;
            if (transfer.FinalLocationId is Guid finalId)
            {
                var child = new StockTransfer { Number=transfer.Number+"-2", SourceLocationId=transfer.DestinationLocationId,
                    DestinationLocationId=finalId, ParentTransferId=transfer.Id, FinanceReviewerId=transfer.FinanceReviewerId,
                    CreatedAtUtc=now, UpdatedAtUtc=now, Notes=$"المرحلة الثانية من التحويل {transfer.Number}" };
                foreach(var l in transfer.Lines)
                    child.Lines.Add(new StockTransferLine { StockTransferId=child.Id, LineNumber=l.LineNumber, ProductId=l.ProductId,
                        Quantity=l.Quantity, BaselineUsd=l.BaselineUsd, MinimumUsd=l.MinimumUsd, SuggestedUsd=l.SuggestedUsd,
                        ExchangeRateId=l.ExchangeRateId, BaselineUnitPrice=l.BaselineUnitPrice, BaselineRevisionAtCreation=l.BaselineRevisionAtCreation,
                        ReviewedPriceRevision=l.ReviewedPriceRevision });
                await _unitOfWork.StockTransfers.AddAsync(child,cancellationToken);
            }
        }
        else
        {
            transfer.Status = StockTransferStatus.InTransit;
            transfer.ShippedAtUtc = now;
        }

        // Status, movements, balances, pricing, and history share one transaction.
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Success(transfer);
    }

    // Units that physically move: all of them on shipping, less any shortage or damage on receipt.
    private static decimal Moved(StockTransferLine line) => line.Quantity - line.ShortQuantity - line.DamagedQuantity;

    private sealed record ReceiptPriceChange(
        BranchProductPrice Price,
        StockTransferLine Line,
        bool IsNew);

    private async Task<(List<ReceiptPriceChange> Changes, StockTransferResult? Error)>
        PrepareReceiptPricesAsync(StockTransfer transfer, CancellationToken cancellationToken)
    {
        var changes = new List<ReceiptPriceChange>();
        var destination = await _unitOfWork.InventoryLocations.FindAsync(
            predicate: l => l.Id == transfer.DestinationLocationId,
            cancellationToken: cancellationToken);

        if (destination?.BranchId is not Guid branchId)
        {
            return (changes, null); // Central receipt has no branch price to update.
        }

        var productIds = transfer.Lines.Select(l => l.ProductId).Distinct().ToArray();
        var prices = await _unitOfWork.BranchProductPrices.GetAllAsync(
            predicate: p => p.BranchId == branchId && productIds.Contains(p.ProductId),
            trackChanges: true,
            cancellationToken: cancellationToken);
        var pricesByProduct = prices.ToDictionary(p => p.ProductId);

        foreach (var group in transfer.Lines.GroupBy(l => l.ProductId))
        {
            // No trustworthy creation snapshot exists for pre-migration transfers.
            // Receive their stock normally and leave current pricing untouched.
            if (group.Any(l => !l.BaselineRevisionAtCreation.HasValue))
            {
                continue;
            }

            var line = group.OrderBy(l => l.LineNumber).First();
            if (group.Any(l => l.BaselineUnitPrice != line.BaselineUnitPrice ||
                               l.BaselineRevisionAtCreation != line.BaselineRevisionAtCreation))
            {
                return (changes, Failure(StockTransferResultStatus.Conflict,
                    $"Transfer lines for product '{group.Key}' have inconsistent pricing."));
            }

            pricesByProduct.TryGetValue(group.Key, out var price);

            // Even changing a baseline and later changing it back makes this stale.
            if (line.ReviewedPriceRevision is int atReview && price is not null &&
                await _unitOfWork.BranchProductPriceHistories.AnyAsync(h => h.BranchProductPriceId == price.Id &&
                    h.Revision > atReview && h.ChangeType != BranchPriceChangeType.ExchangeRateChange, cancellationToken))
                continue;
            if ((price?.BaselineRevision ?? 0) != line.BaselineRevisionAtCreation)
            {
                continue;
            }

            // No value change means no additional revision or history entry.
            if ((line.MinimumUsd is null || (price?.MinimumSellingUsd == line.MinimumUsd && price?.SuggestedUsd == line.SuggestedUsd)) &&
                (line.BaselineUsd.HasValue ? price?.BaselineUsd == line.BaselineUsd : price?.BaselineUnitPrice == line.BaselineUnitPrice))
            {
                continue;
            }

            if (price?.Revision == int.MaxValue)
            {
                return (changes, Failure(StockTransferResultStatus.Conflict,
                    $"The maximum price revision has been reached for product '{group.Key}'."));
            }

            var isNew = price is null;
            price ??= new BranchProductPrice
            {
                BranchId = branchId,
                ProductId = group.Key,
                Revision = 0
            };

            changes.Add(new ReceiptPriceChange(price, line, isNew));
        }

        return (changes, null);
    }

    public async Task<StockTransferResult> CancelAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var transfer = await _unitOfWork.StockTransfers.FindAsync(
            predicate: t => t.Id == id,
            includes: [t => t.Lines],
            trackChanges: true,
            cancellationToken: cancellationToken);

        if (transfer is null)
        {
            return Failure(
                StockTransferResultStatus.NotFound,
                "Stock transfer was not found.");
        }

        if (transfer.Status == StockTransferStatus.Cancelled)
        {
            return Success(transfer);
        }

        if (transfer.Status != StockTransferStatus.Draft)
        {
            return Failure(
                StockTransferResultStatus.Conflict,
                "Only a draft transfer can be cancelled.");
        }

        transfer.Status = StockTransferStatus.Cancelled;
        transfer.UpdatedAtUtc = DateTime.UtcNow;

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Success(transfer);
    }

    private async Task<StockTransferResult?>
        ValidateDispatchReferencesAsync(
            StockTransfer transfer,
            CancellationToken cancellationToken)
    {
        var source = await _unitOfWork.InventoryLocations.FindAsync(
            predicate: l => l.Id == transfer.SourceLocationId,
            includes: [l => l.Branch!],
            cancellationToken: cancellationToken);

        var destination = await _unitOfWork.InventoryLocations.FindAsync(
            predicate: l => l.Id == transfer.DestinationLocationId,
            includes: [l => l.Branch!],
            cancellationToken: cancellationToken);

        if (source is null || destination is null)
        {
            return Failure(
                StockTransferResultStatus.InvalidRequest,
                "Source or destination location does not exist.");
        }

        // BR-TRF: a branch may send straight to another branch; finance approves it once before shipping.

        if (!source.IsActive ||
            !destination.IsActive ||
            (destination.BranchId.HasValue && destination.Branch?.IsActive != true) || (source.BranchId.HasValue && source.Branch?.IsActive != true))
        {
            return Failure(
                StockTransferResultStatus.Conflict,
                "Source, destination, and destination branch " +
                "must be active before dispatch.");
        }

        foreach (var productId in transfer.Lines
                     .Select(l => l.ProductId)
                     .Distinct())
        {
            var product = await _unitOfWork.Products.FindAsync(
                predicate: p => p.Id == productId,
                cancellationToken: cancellationToken);

            if (product is null)
            {
                return Failure(
                    StockTransferResultStatus.InvalidRequest,
                    $"Product '{productId}' does not exist.");
            }

            if (!product.IsActive)
            {
                return Failure(
                    StockTransferResultStatus.Conflict,
                    $"Product '{productId}' is inactive.");
            }
        }

        return null;
    }

    private static string? ValidateRequest(CreateStockTransferDto request)
    {
        var results = new List<ValidationResult>();

        if (!Validator.TryValidateObject(
                request,
                new ValidationContext(request),
                results,
                validateAllProperties: true))
        {
            return results[0].ErrorMessage ?? "Invalid transfer.";
        }

        foreach (var line in request.Lines)
        {
            results.Clear();

            if (!Validator.TryValidateObject(
                    line,
                    new ValidationContext(line),
                    results,
                    validateAllProperties: true))
            {
                return results[0].ErrorMessage ?? "Invalid transfer line.";
            }
        }

        if (request.Lines.GroupBy(l => l.ProductId)
            .Any(group => group.Select(l => l.BaselineUnitPrice).Distinct().Count() > 1))
        {
            return "All lines for the same product must use the same baseline price.";
        }

        return null;
    }

    private static StockTransferDto ToDto(StockTransfer transfer)
    {
        var lines = transfer.Lines
            .OrderBy(l => l.LineNumber)
            .Select(l => new StockTransferLineDto(
                l.Id,
                l.LineNumber,
                l.ProductId,
                l.Quantity,
                l.BaselineUnitPrice,
                l.Quantity * l.BaselineUnitPrice) { ShortQuantity = l.ShortQuantity, DamagedQuantity = l.DamagedQuantity, SurplusQuantity = l.SurplusQuantity })
            .ToList();

        return new StockTransferDto(
            transfer.Id,
            transfer.Number,
            transfer.SourceLocationId,
            transfer.DestinationLocationId,
            transfer.Status.ToString(),
            transfer.Notes,
            transfer.CreatedAtUtc,
            transfer.ShippedAtUtc,
            transfer.ReceivedAtUtc,
            transfer.ReturnReason,
            transfer.ReturnRequestedAtUtc,
            transfer.ReturnedAtUtc,
            lines.Sum(l => l.BaselineAmount),
            lines) { ReceiptNote = transfer.ReceiptNote };
    }

    public async Task<StockTransferResult> RequestReturnAsync(
    Guid id,
    RequestStockTransferReturnDto request,
    CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Reason) ||
            request.Reason.Length > 500)
        {
            return Failure(
                StockTransferResultStatus.InvalidRequest,
                "A return reason between 1 and 500 characters is required.");
        }

        var transfer = await _unitOfWork.StockTransfers.FindAsync(
            predicate: t => t.Id == id,
            includes: [t => t.Lines],
            trackChanges: true,
            cancellationToken: cancellationToken);

        if (transfer is null)
        {
            return Failure(
                StockTransferResultStatus.NotFound,
                "Stock transfer was not found.");
        }

        // Repeated requests preserve the original reason and timestamp.
        if (transfer.Status == StockTransferStatus.ReturnRequested ||
            transfer.Status == StockTransferStatus.Returned)
        {
            return Success(transfer);
        }

        if (transfer.Status != StockTransferStatus.InTransit)
        {
            return Failure(
                StockTransferResultStatus.Conflict,
                "Only an in-transit transfer can be requested for return.");
        }

        var now = DateTime.UtcNow;

        if (transfer.ShippedAtUtc is DateTime shippedAt && now < shippedAt)
        {
            now = shippedAt;
        }

        transfer.Status = StockTransferStatus.ReturnRequested;
        transfer.ReturnReason = request.Reason.Trim();
        transfer.ReturnRequestedAtUtc = now;
        transfer.UpdatedAtUtc = now;

        // The goods are still in transit: do not change stock here.
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Success(transfer);
    }

    public async Task<StockTransferResult> ConfirmReturnAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var transfer = await _unitOfWork.StockTransfers.FindAsync(
            predicate: t => t.Id == id,
            includes: [t => t.Lines],
            trackChanges: true,
            cancellationToken: cancellationToken);

        if (transfer is null)
        {
            return Failure(
                StockTransferResultStatus.NotFound,
                "Stock transfer was not found.");
        }

        if (transfer.Status == StockTransferStatus.Returned)
        {
            return Success(transfer);
        }

        if (transfer.Status != StockTransferStatus.ReturnRequested)
        {
            return Failure(
                StockTransferResultStatus.Conflict,
                "A return must be requested before it can be confirmed.");
        }

        if (transfer.Lines.Count == 0)
        {
            return Failure(
                StockTransferResultStatus.InvalidRequest,
                "The transfer must contain at least one line.");
        }

        // Prepare all balance changes before changing quantities.
        var changes = new List<(
            StockBalance Balance,
            decimal Quantity,
            bool IsNew)>();

        foreach (var group in transfer.Lines.GroupBy(l => l.ProductId))
        {
            var productId = group.Key;
            var quantity = group.Sum(l => l.Quantity);

            var balance = await _unitOfWork.StockBalances.FindAsync(
                predicate: s =>
                    s.ProductId == productId &&
                    s.InventoryLocationId == transfer.SourceLocationId,
                trackChanges: true,
                cancellationToken: cancellationToken);

            var isNew = balance is null;

            balance ??= new StockBalance
            {
                ProductId = productId,
                InventoryLocationId = transfer.SourceLocationId,
                Quantity = 0
            };

            if (quantity > MaximumStockQuantity - balance.Quantity)
            {
                return Failure(
                    StockTransferResultStatus.Conflict,
                    $"Returning product '{productId}' would exceed " +
                    "the supported stock quantity.");
            }

            changes.Add((balance, quantity, isNew));
        }

        var runningQuantities = changes.ToDictionary(c => c.Balance.ProductId, c => c.Balance.Quantity);
        foreach (var change in changes)
        {
            var lines = transfer.Lines.Where(l => l.ProductId == change.Balance.ProductId).ToList();
            await StockCostAccounting.ReceiveAsync(_unitOfWork, change.Balance, change.Quantity,
                lines.Any(l => l.UnitCostUsdSnapshot is null) ? null
                    : lines.Sum(l => l.Quantity * l.UnitCostUsdSnapshot!.Value) / change.Quantity,
                $"Transfer returned {transfer.Number}", cancellationToken);

            if (change.IsNew)
            {
                await _unitOfWork.StockBalances.AddAsync(
                    change.Balance,
                    cancellationToken);
            }
        }

        var now = DateTime.UtcNow;

        if (transfer.ReturnRequestedAtUtc is DateTime requestedAt &&
            now < requestedAt)
        {
            now = requestedAt;
        }

        foreach (var line in transfer.Lines.OrderBy(l => l.LineNumber))
        {
            var before = runningQuantities[line.ProductId];
            await _unitOfWork.StockMovements.AddAsync(
                new StockMovement
                {
                    ProductId = line.ProductId,
                    InventoryLocationId = transfer.SourceLocationId,
                    MovementType = StockMovementType.TransferReturn,
                    QuantityBefore = before, QuantityAfter = runningQuantities[line.ProductId] = before + line.Quantity,
                    QuantityChange = line.Quantity,
                    StockTransferLineId = line.Id,
                    OccurredAtUtc = now
                },
                cancellationToken);
        }

        transfer.Status = StockTransferStatus.Returned;
        transfer.ReturnedAtUtc = now;
        transfer.UpdatedAtUtc = now;

        // Restore balances, write movements, and update status together.
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Success(transfer);
    }

    private static StockTransferResult Success(StockTransfer transfer)
    {
        return new(
            StockTransferResultStatus.Success,
            ToDto(transfer));
    }

    private static StockTransferResult Failure(
        StockTransferResultStatus status,
        string error)
    {
        return new(status, Error: error);
    }
}
