namespace MarketApp.Domain.Entity.Inventory;

// BR-TRF: a branch asks for goods; the owner answers with a transfer (fulfilled) or a reason (rejected).
public sealed class GoodsRequest
{
    public const string Open = "Open", Fulfilled = "Fulfilled", Rejected = "Rejected", Cancelled = "Cancelled";
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public Guid ClientRequestId { get; set; }
    public string RequestHash { get; set; } = "";
    public Guid BranchId { get; set; }
    public string? Note { get; set; }
    public string Status { get; set; } = Open;
    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? ClosedByUserId { get; set; }
    public DateTime? ClosedAtUtc { get; set; }
    public string? CloseReason { get; set; }
    public Guid? StockTransferId { get; set; }
    public ICollection<GoodsRequestLine> Lines { get; set; } = new List<GoodsRequestLine>();
}

public sealed class GoodsRequestLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid GoodsRequestId { get; set; }
    public GoodsRequest GoodsRequest { get; set; } = null!;
    public int LineNumber { get; set; }
    public Guid ProductId { get; set; }
    public decimal Quantity { get; set; }
}
