using System.ComponentModel.DataAnnotations;

namespace MarketApp.Application.DTOs.StockTransfers;

public sealed class CreateGoodsRequestDto
{
    public Guid ClientRequestId { get; set; }
    [StringLength(1000)] public string? Note { get; set; }
    [Required, MinLength(1), MaxLength(200)] public List<GoodsRequestLineRequest> Lines { get; set; } = [];
}
public sealed class GoodsRequestLineRequest
{
    public Guid ProductId { get; set; }
    [Range(typeof(decimal), "0.001", "1000000000")] public decimal Quantity { get; set; }
}
public sealed class CloseGoodsRequestDto
{
    [Required, StringLength(1000, MinimumLength = 3)] public string Reason { get; set; } = "";
}
public sealed class FulfilGoodsRequestDto
{
    public Guid StockTransferId { get; set; }
}
public record GoodsRequestLineDto(Guid ProductId, string ProductName, decimal Quantity);
public record GoodsRequestDto(Guid Id, string Number, Guid BranchId, string BranchName, string Status, string? Note,
    Guid CreatedByUserId, DateTime CreatedAtUtc, Guid? ClosedByUserId, DateTime? ClosedAtUtc, string? CloseReason,
    Guid? StockTransferId, IReadOnlyList<GoodsRequestLineDto> Lines);
