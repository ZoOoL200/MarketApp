namespace MarketApp.Application.DTOs.StockTransfers;

public sealed record TransferReviewPrice(Guid ProductId, decimal BaseUsd, decimal MinimumUsd, decimal SuggestedUsd);
public sealed record TransferReviewLine(Guid ProductId, string Name, decimal Quantity, decimal? LastCostUsd = null);
public sealed record TransferReviewRow(Guid Id, string Number, string Source, string Destination, string? FinalDestination, bool NeedsPrices, IReadOnlyList<TransferReviewLine> Lines);
