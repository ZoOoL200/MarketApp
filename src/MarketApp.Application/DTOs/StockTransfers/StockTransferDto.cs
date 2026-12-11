namespace MarketApp.Application.DTOs.StockTransfers;

public record StockTransferLineDto(
    Guid Id,
    int LineNumber,
    Guid ProductId,
    decimal Quantity,
    decimal BaselineUnitPrice,
    decimal BaselineAmount)
{
    public decimal ShortQuantity { get; init; }
    public decimal DamagedQuantity { get; init; }
    public decimal SurplusQuantity { get; init; }
    public decimal ReceivedQuantity => Quantity - ShortQuantity - DamagedQuantity;
}

public record StockTransferDto(
    Guid Id,
    string Number,
    Guid SourceLocationId,
    Guid DestinationLocationId,
    string Status,
    string? Notes,
    DateTime CreatedAtUtc,
    DateTime? ShippedAtUtc,
    DateTime? ReceivedAtUtc,
    string? ReturnReason,
    DateTime? ReturnRequestedAtUtc,
    DateTime? ReturnedAtUtc,
    decimal TotalBaselineAmount,
    IReadOnlyList<StockTransferLineDto> Lines)
{
    public bool NoLocalValuation {get;init;}
    public string? WaitingFor {get;init;}
    public string? SourceLocationName {get;init;}
    public string? DestinationLocationName {get;init;}
    public string? ReceiptNote {get;init;}
}