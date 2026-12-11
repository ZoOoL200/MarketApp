using System.ComponentModel.DataAnnotations;

namespace MarketApp.Application.DTOs.StockTransfers;

// BR-TRF: shortage or damage found when the transfer arrives. Received = Quantity − Short − Damaged.
public sealed class ReceiveStockTransferDto
{
    [MaxLength(200)] public List<ReceiveStockTransferLineDto> Lines { get; set; } = [];
    [StringLength(1000)] public string? Note { get; set; }
}
public sealed class ReceiveStockTransferLineDto
{
    public Guid StockTransferLineId { get; set; }
    [Range(typeof(decimal), "0", "1000000000")] public decimal ShortQuantity { get; set; }
    [Range(typeof(decimal), "0", "1000000000")] public decimal DamagedQuantity { get; set; }
    // More than sent arrived: recorded for the owner only, never added to stock.
    [Range(typeof(decimal), "0", "1000000000")] public decimal SurplusQuantity { get; set; }
}
public sealed record TransferReviewPrice(Guid ProductId, decimal BaseUsd, decimal MinimumUsd, decimal SuggestedUsd);
// CurrentBaseUsd/CurrentMinimumUsd: the destination branch price already set on the price board (prefill).
public sealed record TransferReviewLine(Guid ProductId, string Name, decimal Quantity, decimal? LastCostUsd = null, decimal? CurrentBaseUsd = null, decimal? CurrentMinimumUsd = null);
public sealed record TransferReviewRow(Guid Id, string Number, string Source, string Destination, string? FinalDestination, bool NeedsPrices, IReadOnlyList<TransferReviewLine> Lines);
