using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.Persistence.Contracts;
using MarketApp.Domain.Entity.Inventory;
using MarketApp.Domain.Entity.Main;
using MarketApp.Domain.Entity.Pricing;
using MarketApp.Domain.Entity.Purchasing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MarketApp.Infrastructure.Persistence;

public class UnitOfWork : IUnitOfWork
{
    private readonly AppDbContext _context;

    public IGeneralRepository<ExchangeRate> ExchangeRates => new MarketApp.Infrastructure.Repositories.GeneralRepository<ExchangeRate>(_context);
    public IGeneralRepository<MarketApp.Domain.Entity.Finance.MonthClose> MonthCloses => new MarketApp.Infrastructure.Repositories.GeneralRepository<MarketApp.Domain.Entity.Finance.MonthClose>(_context);
    public IGeneralRepository<ExchangeRateState> ExchangeRateStates => new MarketApp.Infrastructure.Repositories.GeneralRepository<ExchangeRateState>(_context);
    public IGeneralRepository<MarketApp.Domain.Entity.Purchasing.PurchaseCurrency> PurchaseCurrencies => new MarketApp.Infrastructure.Repositories.GeneralRepository<MarketApp.Domain.Entity.Purchasing.PurchaseCurrency>(_context);
    public IGeneralRepository<MarketApp.Domain.Entity.Purchasing.SupplierPayment> SupplierPayments => new MarketApp.Infrastructure.Repositories.GeneralRepository<MarketApp.Domain.Entity.Purchasing.SupplierPayment>(_context);
    public IGeneralRepository<MarketApp.Domain.Entity.Sales.DailyClosing> DailyClosings => new MarketApp.Infrastructure.Repositories.GeneralRepository<MarketApp.Domain.Entity.Sales.DailyClosing>(_context);
    public IGeneralRepository<MarketApp.Domain.Entity.Sales.PendingOfflineSale> PendingOfflineSales => new MarketApp.Infrastructure.Repositories.GeneralRepository<MarketApp.Domain.Entity.Sales.PendingOfflineSale>(_context);
    public IGeneralRepository<MarketApp.Domain.Entity.Sales.HeldCashMovement> HeldCashMovements => new MarketApp.Infrastructure.Repositories.GeneralRepository<MarketApp.Domain.Entity.Sales.HeldCashMovement>(_context);
    public IGeneralRepository<MarketApp.Domain.Entity.Finance.WithdrawalRequest> WithdrawalRequests => new MarketApp.Infrastructure.Repositories.GeneralRepository<MarketApp.Domain.Entity.Finance.WithdrawalRequest>(_context);
    public IGeneralRepository<MarketApp.Domain.Entity.Purchasing.PurchaseReceipt> PurchaseReceipts => new MarketApp.Infrastructure.Repositories.GeneralRepository<MarketApp.Domain.Entity.Purchasing.PurchaseReceipt>(_context);
    public IGeneralRepository<UsdPricingActivation> UsdPricingActivations => new MarketApp.Infrastructure.Repositories.GeneralRepository<UsdPricingActivation>(_context);
    public IGeneralRepository<Category> Categories { get; }

    public IGeneralRepository<Product> Products { get; }
    public IGeneralRepository<Branch> Branches { get; }
    public IGeneralRepository<Supplier> Suppliers { get; }
    public IGeneralRepository<InventoryLocation> InventoryLocations { get; }
    public IGeneralRepository<StockBalance> StockBalances { get; }
    public IGeneralRepository<PurchaseInvoice> PurchaseInvoices{ get; }
    public IGeneralRepository<StockMovement> StockMovements { get; }
    public IGeneralRepository<StockTransfer> StockTransfers { get; }
    public IGeneralRepository<BranchProductPrice> BranchProductPrices{ get;}
    public IGeneralRepository<BranchProductPriceHistory> BranchProductPriceHistories{get;}

    public IGeneralRepository<MarketApp.Domain.Entity.Inventory.StockCostHistory> StockCostHistories { get; }

    public IGeneralRepository<MarketApp.Domain.Entity.Sales.BranchExpense> BranchExpenses { get; }

    public IGeneralRepository<MarketApp.Domain.Entity.Accounting.StakeholderExpense> StakeholderExpenses { get; }

    public UnitOfWork(
        AppDbContext context,
        IGeneralRepository<MarketApp.Domain.Entity.Accounting.StakeholderExpense> stakeholderExpenses,
        IGeneralRepository<MarketApp.Domain.Entity.Sales.BranchExpense> branchExpenses,
        IGeneralRepository<MarketApp.Domain.Entity.Inventory.StockCostHistory> stockCostHistories,
        IGeneralRepository<Category> categories,
        IGeneralRepository<Product> products,
        IGeneralRepository<Branch> branches,
        IGeneralRepository<Supplier> suppliers,
        IGeneralRepository<InventoryLocation> inventoryLocations,
        IGeneralRepository<StockBalance> stockBalances,
        IGeneralRepository<PurchaseInvoice> purchaseInvoices,
        IGeneralRepository<StockMovement> stockMovements,
        IGeneralRepository<StockTransfer> stockTransfers,
        IGeneralRepository<BranchProductPrice> branchProductPrices,
        IGeneralRepository<BranchProductPriceHistory> branchProductPriceHistories,
        IGeneralRepository<MarketApp.Domain.Entity.Sales.SalesReturn> salesReturns,
        IGeneralRepository<MarketApp.Domain.Entity.Sales.StockAdjustment> stockAdjustments,
        IGeneralRepository<MarketApp.Domain.Entity.Sales.ManagerProfitShare> managerProfitShares,
        IGeneralRepository<MarketApp.Domain.Entity.Sales.SalesInvoice> salesInvoices)
    {
        _context = context;
        StakeholderExpenses = stakeholderExpenses;
        BranchExpenses = branchExpenses;
        StockCostHistories = stockCostHistories;
        Categories = categories;
        Products = products;
        Branches = branches;
        Suppliers = suppliers;
        InventoryLocations = inventoryLocations;
        StockBalances = stockBalances;
        PurchaseInvoices = purchaseInvoices;
        StockMovements = stockMovements;
        StockTransfers = stockTransfers;
        BranchProductPrices = branchProductPrices;
        BranchProductPriceHistories = branchProductPriceHistories;
        SalesReturns = salesReturns;
        StockAdjustments = stockAdjustments;
        ManagerProfitShares = managerProfitShares;
        SalesInvoices = salesInvoices;
    }

    public IGeneralRepository<MarketApp.Domain.Entity.Sales.SalesReturn> SalesReturns { get; }
    public IGeneralRepository<MarketApp.Domain.Entity.Sales.StockAdjustment> StockAdjustments { get; }
    public IGeneralRepository<MarketApp.Domain.Entity.Sales.ManagerProfitShare> ManagerProfitShares { get; }
    public IGeneralRepository<MarketApp.Domain.Entity.Sales.SalesInvoice> SalesInvoices { get; }

    // The serializable sale transaction covers both indexed lookups and the invoice insert.
    // Both keys matter if a branch code was edited or reassigned during the day.
    public async Task<long> NextSaleSequenceAsync(Guid branchId, string code, DateOnly day, CancellationToken ct)
    {
        var sales = _context.SalesInvoices.Where(i => i.ReceiptDay == day);
        var branchLast = await sales.Where(i => i.BranchId == branchId).MaxAsync(i => i.ReceiptSequence, ct);
        var codeLast = await sales.Where(i => i.ReceiptBranchCode == code).MaxAsync(i => i.ReceiptSequence, ct);
        return checked(Math.Max(branchLast ?? 0, codeLast ?? 0) + 1);
    }

    public Task<string> NextDocumentNumberAsync(string type, string? branchCode, DateTime atUtc, CancellationToken ct)
        => DocumentSequences.NextAsync(_context, type, branchCode, atUtc, ct);

    public bool IsRetryableSaleConflict(Exception error)
    {
        for (Exception? cause = error; cause is not null; cause = cause.InnerException)
        {
            if (cause is DbUpdateConcurrencyException) return true;
            if (cause is PostgresException pg && (pg.SqlState is "40001" or "40P01" ||
                pg.SqlState == "23505" && pg.ConstraintName is ("UX_Sale_Branch_Day_Sequence" or
                    "UX_Sale_Code_Day_Sequence" or "IX_SalesInvoices_Number" or "IX_SalesInvoices_BranchId_ClientSaleId"))) return true;
        }
        return false;
    }

    public void ClearRolledBackSale() => _context.ChangeTracker.Clear();

    public async Task<IUnitOfWorkTransaction> BeginSerializableAsync(CancellationToken ct = default)
        => new UnitOfWorkTransaction(await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct));

    private sealed class UnitOfWorkTransaction(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction)
        : IUnitOfWorkTransaction
    {
        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            try { await transaction.CommitAsync(cancellationToken); }
            catch (PostgresException ex) when (ex.SqlState is "40001" or "40P01")
            { throw new ConflictException("Concurrent update. Retry the same request with the same client identifier.", ex); }
        }
        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }

    public async Task<int> SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await _context.SaveChangesAsync(
                cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && pg.SqlState is "40001" or "40P01")
        { throw new ConflictException("Concurrent update. Retry the same request with the same client identifier.", ex); }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConflictException(
                "The record changed or was deleted. " +
                "Refresh the data and try again.",
                exception);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation
            })
        {
            var postgresException =
                (PostgresException)exception.InnerException!;

            var message = postgresException.ConstraintName switch
            {
                "IX_Products_Sku" =>
                    "Another product already uses this SKU.",

                "IX_Branches_Code" =>
                    "Another branch already uses this code.",

                "IX_Suppliers_Code" =>
                    "Another supplier already uses this code.",

                "IX_InventoryLocations_Code" =>
                    "Another inventory location already uses this code.",

                "UX_StockBalances_Product_Location" =>
                    "A stock balance already exists for this product and location.",

                "IX_PurchaseInvoices_Number" =>
                    "A purchase invoice already uses this number.",

                "UX_PurchaseInvoiceLines_Invoice_Line" =>
                    "Line numbers must be unique within a purchase invoice.",

                "IX_PurchaseReceipts_ClientReceiptId" =>
                    "This receipt was already recorded.",

                "IX_StockTransfers_Number" =>
                    "A stock transfer already uses this number.",

                "UX_StockTransferLines_Transfer_Line" =>
                    "Line numbers must be unique within a stock transfer.",

                "UX_StockMovements_TransferLine_Type" =>
                    "This transfer line already has a movement of this type.",

                "UX_BranchProductPrices_Branch_Product" =>
                    "Pricing already exists for this product and branch. " +
                    "Refresh and try again.",

                "UX_BranchPriceHistory_Price_Revision" =>
                    "This price revision already exists. Refresh and try again.",

                _ =>
                    "A record with the same unique value already exists."
            };

            throw new ConflictException(message, exception);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.ForeignKeyViolation
            })
        {
            throw new ConflictException(
                "This operation conflicts with related records. " +
                "A referenced record may no longer exist, or this " +
                "record may still be in use.",
                exception);
        }
    }
}