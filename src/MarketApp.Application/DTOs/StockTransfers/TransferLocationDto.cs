namespace MarketApp.Application.DTOs.StockTransfers;
// Names for routing only; other branches' stock and costs remain private.
public sealed record TransferLocationDto(Guid Id, string Name, Guid? BranchId, string? BranchName, bool CanSource);
