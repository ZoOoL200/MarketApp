using MarketApp.Domain.Entity.Main;

namespace MarketApp.Domain.Entity.Inventory;

public class StockTransferLine
{
    public decimal? MinimumUsd { get; set; }
    public decimal? SuggestedUsd { get; set; }
    public int? ReviewedPriceRevision { get; set; }
    public decimal? BaselineUsd { get; set; }
    public Guid? ExchangeRateId { get; set; }
    public decimal? UnitCostUsdSnapshot { get; set; }

    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid StockTransferId { get; set; }
    // Navigation property for the associated stock transfer
    public StockTransfer StockTransfer { get; set; } = null!;

    public int LineNumber { get; set; }

    public Guid ProductId { get; set; }
    // Navigation property for the associated product
    public Product Product { get; set; } = null!;

    public decimal Quantity { get; set; }

    // BR-TRF: declared by the receiver at receipt; the stock never arrives and the loss is the owner's.
    public decimal ShortQuantity { get; set; }
    public decimal DamagedQuantity { get; set; }
    // Approved 2026-12-11: more arrived than was sent. It is NOT added to stock; the owner checks and sends a
    // corrective transfer for the difference. Until then the surplus stays off-system.
    public decimal SurplusQuantity { get; set; }

    public decimal BaselineUnitPrice { get; set; }

    // Captured from the destination branch when the transfer is created.
    // Null identifies a legacy transfer whose pricing must not be overwritten.
    public int? BaselineRevisionAtCreation { get; set; }
}
