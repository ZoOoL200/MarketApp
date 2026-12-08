using System.ComponentModel.DataAnnotations;

namespace MarketApp.Application.DTOs.Purchases;

// What the warehouse actually counted. With no lines, everything still outstanding is received (the old behaviour).
public sealed record ReceivePurchaseInvoiceDto
{
    public Guid? ClientReceiptId { get; init; }
    public IReadOnlyList<ReceivePurchaseLineDto>? Lines { get; init; }
}

public sealed record ReceivePurchaseLineDto(Guid LineId, [Range(0, 1_000_000_000)] decimal Quantity);

// The supplier confirmed it will not send the rest: the outstanding quantity is written off the invoice.
public sealed record ClosePurchaseShortageDto([Required, StringLength(1000, MinimumLength = 3)] string Reason);
