namespace MarketApp.Domain.Enums;

// BR-FIN-07: every sale is paid now, in cash, Bankak or both; there is no credit.
public enum PaymentMethod
{
    Cash = 1,
    Bankak = 2,
    Mixed = 3
}
