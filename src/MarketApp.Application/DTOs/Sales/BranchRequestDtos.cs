namespace MarketApp.Application.DTOs.Sales;

public record SubmitBranchRequest(Guid Id, string Kind, Guid? BranchId, Guid? LocationId,
    Guid? ProductId, decimal Value, string Reason, decimal? ExpectedStock = null);
public record BranchRequestRow(Guid Id, string Kind, string Place, string Product,
    decimal Quantity, decimal? Amount, string Reason, string Status, DateTime CreatedAtUtc, decimal ExpectedStock);
public record RegisterPolicyDto(int Hours);
public record ReviewRequest(bool Approve);
