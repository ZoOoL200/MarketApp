using MarketApp.Domain.Entity.Inventory;
using MarketApp.Domain.Entity.Main;
using MarketApp.Domain.Entity.Pricing;
using MarketApp.Domain.Entity.Purchasing;

namespace MarketApp.Application.Persistence.Contracts;

public interface IUnitOfWork
{
    Task<long> NextSaleSequenceAsync(Guid branchId, string code, DateOnly day, CancellationToken ct);
    /// <summary>Next readable number for a document (see DocumentNumber), advanced inside the current transaction.</summary>
    Task<string> NextDocumentNumberAsync(string type, string? branchCode, DateTime atUtc, CancellationToken ct);
    bool IsRetryableSaleConflict(Exception error);
    void ClearRolledBackSale();

    IGeneralRepository<ExchangeRate> ExchangeRates { get; }
    IGeneralRepository<ExchangeRateState> ExchangeRateStates { get; }
    IGeneralRepository<MarketApp.Domain.Entity.Finance.MonthClose> MonthCloses { get; }
    IGeneralRepository<MarketApp.Domain.Entity.Purchasing.PurchaseCurrency> PurchaseCurrencies { get; }
    IGeneralRepository<MarketApp.Domain.Entity.Purchasing.SupplierPayment> SupplierPayments { get; }
    IGeneralRepository<MarketApp.Domain.Entity.Sales.DailyClosing> DailyClosings { get; }
    IGeneralRepository<MarketApp.Domain.Entity.Sales.HeldCashMovement> HeldCashMovements { get; }
    IGeneralRepository<MarketApp.Domain.Entity.Sales.PendingOfflineSale> PendingOfflineSales { get; }
    IGeneralRepository<MarketApp.Domain.Entity.Finance.WithdrawalRequest> WithdrawalRequests { get; }
    IGeneralRepository<UsdPricingActivation> UsdPricingActivations { get; }
    IGeneralRepository<Category> Categories { get; }

    IGeneralRepository<Product> Products { get; }
    IGeneralRepository<Branch> Branches { get; }
    IGeneralRepository<Supplier> Suppliers { get; }
    IGeneralRepository<InventoryLocation> InventoryLocations { get; }
    IGeneralRepository<StockBalance> StockBalances { get; }
    IGeneralRepository<PurchaseInvoice> PurchaseInvoices { get; }
    IGeneralRepository<StockMovement> StockMovements { get; }
    IGeneralRepository<PurchaseReceipt> PurchaseReceipts { get; }
    IGeneralRepository<StockTransfer> StockTransfers { get; }
    IGeneralRepository<BranchProductPrice> BranchProductPrices { get; }
    IGeneralRepository<BranchProductPriceHistory>BranchProductPriceHistories { get; }
    IGeneralRepository<MarketApp.Domain.Entity.Sales.SalesReturn> SalesReturns { get; }
    IGeneralRepository<MarketApp.Domain.Entity.Sales.StockAdjustment> StockAdjustments { get; }
    IGeneralRepository<MarketApp.Domain.Entity.Sales.ManagerProfitShare> ManagerProfitShares { get; }
    IGeneralRepository<MarketApp.Domain.Entity.Sales.SalesInvoice> SalesInvoices { get; }
    IGeneralRepository<MarketApp.Domain.Entity.Inventory.StockCostHistory> StockCostHistories { get; }
    IGeneralRepository<MarketApp.Domain.Entity.Sales.BranchExpense> BranchExpenses { get; }
    IGeneralRepository<MarketApp.Domain.Entity.Accounting.StakeholderExpense> StakeholderExpenses { get; }
    Task<IUnitOfWorkTransaction> BeginSerializableAsync(CancellationToken ct = default);
    Task<int> SaveChangesAsync(
        CancellationToken cancellationToken = default);
}