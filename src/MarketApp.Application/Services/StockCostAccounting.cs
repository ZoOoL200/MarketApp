using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.Persistence.Contracts;
using MarketApp.Domain.Entity.Inventory;
namespace MarketApp.Application.Services;

// Inventory valuation in USD (BR-FIN-01), separate from the stakeholder's editable baseline selling price.
public static class StockCostAccounting
{
    public static async Task ReceiveAsync(IUnitOfWork work, StockBalance balance, decimal quantity,
        decimal? unitCost, string reason, CancellationToken ct)
    {
        var total = balance.Quantity + quantity;
        balance.AverageUnitCostUsd = balance.Quantity == 0
            ? (unitCost is decimal initial ? decimal.Round(initial, 6) : null)
            : balance.AverageUnitCostUsd is decimal old && unitCost is decimal incoming
                ? decimal.Round((old * balance.Quantity + incoming * quantity) / total, 6) : null;
        balance.Quantity = total;
        await RecordAsync(work, balance, reason, ct);
    }
    // Moving weighted average: an issue at the current average leaves the average unchanged (BR-FIN-01).
    public static void Remove(StockBalance balance, decimal quantity)
    {
        if (quantity <= 0 || quantity > balance.Quantity)
            throw new ConflictException("Insufficient stock. The sale was not posted.");
        balance.Quantity -= quantity;
    }
    public static Task RecordAsync(IUnitOfWork work, StockBalance balance, string reason, CancellationToken ct)
        => work.StockCostHistories.AddAsync(new StockCostHistory {
            ProductId = balance.ProductId, InventoryLocationId = balance.InventoryLocationId,
            AverageUnitCostUsd = balance.AverageUnitCostUsd, QuantityAtChange = balance.Quantity,
            Reason = reason }, ct);
}
