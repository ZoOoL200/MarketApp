namespace MarketApp.Domain.Entity.Sales;

public sealed class BranchRequest
{
    public Guid Id { get; set; }
    public Guid? BranchId { get; set; }
    public Guid? InventoryLocationId { get; set; }
    public Guid? ProductId { get; set; }
    public string Kind { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal ExpectedStock { get; set; }
    public decimal Amount { get; set; }
    // Central damage is valued at the USD average cost; Amount holds its SDG value at SdgPerUsd.
    public decimal? AmountUsd { get; set; }
    public decimal? SdgPerUsd { get; set; }
    // Branch damage and count shortage: unit baseline and cost in USD when recorded, for the owner margin (B − C).
    public decimal? UnitBaselineUsd { get; set; }
    public decimal? UnitCostUsd { get; set; }
    public string Reason { get; set; } = "";
    public string Status { get; set; } = "Pending";
    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public Guid? ReviewerId { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
}

public sealed class RegisterPolicy
{
    public int Id { get; set; }
    public int Hours { get; set; } = 24;
}
