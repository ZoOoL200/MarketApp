namespace MarketApp.Domain.Enums;

public enum BranchPriceChangeType
{
    ManualBaseline = 1,
    ManualMinimumSellingPrice = 2,
    TransferReceipt = 3,
    UsdActivation = 4,
    ExchangeRateChange = 5,
    UsdManual = 6
}