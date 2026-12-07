namespace MarketApp.Domain.Entity.Main;

public class Branch
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    public string? Address { get; set; }

    public string? Phone { get; set; }

    public bool IsActive { get; set; } = true;

    // BR-CLS-09: fixed change float that stays in the drawer; 0 when the branch keeps none.
    public decimal CashFloatSdg { get; set; }

    // Confirmed cash surpluses that stay in the drawer as أمانة until finance releases them.
    public decimal HeldCashSdg { get; set; }
}