using MarketApp.Domain.Entity.Purchasing;
namespace MarketApp.Application.Services;
public static class PurchaseCurrencyCapture
{
    public static PurchaseCurrencySnapshot Create(PurchaseInvoice invoice, decimal rate, PurchaseRateSource source,
        DateTime now, Guid? exchangeRateId = null, Guid? approvedBy = null, string? reason = null,
        Guid? operationId = null, string? requestHash = null) => new()
    {
        Id = invoice.Id, SdgPerUsd = rate, Source = source, CapturedAtUtc = now,
        ExchangeRateId = exchangeRateId, ApprovedByUserId = approvedBy, Reason = reason,
        ClientOperationId = operationId ?? Guid.NewGuid(), RequestHash = requestHash,
        Lines = invoice.Lines.Select(line => new PurchaseCurrencyLine
        {
            PurchaseCurrencySnapshotId = invoice.Id, PurchaseInvoiceLineId = line.Id,
            Quantity = line.Quantity, UnitCostSdg = line.UnitCost ?? throw new InvalidOperationException("Missing local purchase valuation."), UnitCostUsd = line.EnteredUsd ?? UsdPriceMath.ToUsd(line.UnitCost!.Value, rate)
        }).ToList()
    };
}
