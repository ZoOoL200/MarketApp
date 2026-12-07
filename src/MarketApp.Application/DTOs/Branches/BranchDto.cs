namespace MarketApp.Application.DTOs.Branches;

public record BranchDto(
    Guid Id,
    string Name,
    string Code,
    string? Address,
    string? Phone,
    bool IsActive)
{
    // BR-CLS-09: fixed drawer float, set by finance through PUT api/branches/{id}/cash-float.
    public decimal CashFloatSdg { get; init; }
    // Confirmed surpluses kept in the drawer as أمانة.
    public decimal HeldCashSdg { get; init; }
}