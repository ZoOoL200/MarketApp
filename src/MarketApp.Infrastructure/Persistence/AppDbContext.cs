using MarketApp.Domain.Entity.Inventory;
using MarketApp.Domain.Entity.Main;
using MarketApp.Domain.Entity.Pricing;
using MarketApp.Domain.Entity.Purchasing;
using MarketApp.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Infrastructure.Persistence;

public partial class AppDbContext
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>,
      IDataProtectionKeyContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options, Microsoft.AspNetCore.Http.IHttpContextAccessor? http = null)
        : base(options)
    {
        _http = http;
    }
    public DbSet<DataProtectionKey> DataProtectionKeys=> Set<DataProtectionKey>();
    public DbSet<MarketApp.Domain.Entity.Sales.SalesReturn> SalesReturns => Set<MarketApp.Domain.Entity.Sales.SalesReturn>();
    public DbSet<MarketApp.Domain.Entity.Sales.SalesReturnLine> SalesReturnLines => Set<MarketApp.Domain.Entity.Sales.SalesReturnLine>();
    public DbSet<MarketApp.Domain.Entity.Sales.StockAdjustment> StockAdjustments => Set<MarketApp.Domain.Entity.Sales.StockAdjustment>();
    public DbSet<MarketApp.Domain.Entity.Sales.ManagerProfitShare> ManagerProfitShares => Set<MarketApp.Domain.Entity.Sales.ManagerProfitShare>();
    public DbSet<MarketApp.Domain.Entity.Sales.SalesInvoice> SalesInvoices => Set<MarketApp.Domain.Entity.Sales.SalesInvoice>();
    public DbSet<MarketApp.Domain.Entity.Sales.SalesInvoiceLine> SalesInvoiceLines => Set<MarketApp.Domain.Entity.Sales.SalesInvoiceLine>();
    public DbSet<MarketApp.Domain.Entity.Inventory.StockCostHistory> StockCostHistories => Set<MarketApp.Domain.Entity.Inventory.StockCostHistory>();
    public DbSet<MarketApp.Domain.Entity.Sales.BranchExpense> BranchExpenses => Set<MarketApp.Domain.Entity.Sales.BranchExpense>();
    public DbSet<MarketApp.Domain.Entity.Sales.DailyClosing> DailyClosings => Set<MarketApp.Domain.Entity.Sales.DailyClosing>();
    public DbSet<MarketApp.Domain.Entity.Sales.HeldCashMovement> HeldCashMovements => Set<MarketApp.Domain.Entity.Sales.HeldCashMovement>();
    public DbSet<MarketApp.Domain.Entity.Accounting.StakeholderExpense> StakeholderExpenses => Set<MarketApp.Domain.Entity.Accounting.StakeholderExpense>();
    // Add DbSet properties for your entities
    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<ProductPhoto> ProductPhotos => Set<ProductPhoto>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<MarketApp.Domain.Entity.Sales.BranchRequest> BranchRequests => Set<MarketApp.Domain.Entity.Sales.BranchRequest>();
    public DbSet<MarketApp.Domain.Entity.Purchasing.PurchaseCurrency> PurchaseCurrencies => Set<MarketApp.Domain.Entity.Purchasing.PurchaseCurrency>();
    public DbSet<MarketApp.Domain.Entity.Sales.PendingOfflineSale> PendingOfflineSales => Set<MarketApp.Domain.Entity.Sales.PendingOfflineSale>();
    public DbSet<MarketApp.Domain.Entity.Sales.CashierRegister> CashierRegisters => Set<MarketApp.Domain.Entity.Sales.CashierRegister>();
    public DbSet<MarketApp.Domain.Entity.Inventory.GoodsRequest> GoodsRequests => Set<MarketApp.Domain.Entity.Inventory.GoodsRequest>();
    public DbSet<MarketApp.Domain.Entity.Inventory.GoodsRequestLine> GoodsRequestLines => Set<MarketApp.Domain.Entity.Inventory.GoodsRequestLine>();
    public DbSet<MarketApp.Domain.Entity.Purchasing.PurchaseReceipt> PurchaseReceipts => Set<MarketApp.Domain.Entity.Purchasing.PurchaseReceipt>();
    public DbSet<MarketApp.Domain.Entity.Purchasing.PurchaseReceiptLine> PurchaseReceiptLines => Set<MarketApp.Domain.Entity.Purchasing.PurchaseReceiptLine>();
    public DbSet<MarketApp.Domain.Entity.Purchasing.PurchaseCorrection> PurchaseCorrections => Set<MarketApp.Domain.Entity.Purchasing.PurchaseCorrection>();
    public DbSet<MarketApp.Domain.Entity.Purchasing.PurchaseCorrectionLine> PurchaseCorrectionLines => Set<MarketApp.Domain.Entity.Purchasing.PurchaseCorrectionLine>();
    public DbSet<MarketApp.Domain.Entity.Purchasing.SupplierPayment> SupplierPayments => Set<MarketApp.Domain.Entity.Purchasing.SupplierPayment>();
    public DbSet<MarketApp.Domain.Entity.Sales.RegisterPolicy> RegisterPolicies => Set<MarketApp.Domain.Entity.Sales.RegisterPolicy>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<InventoryLocation> InventoryLocations=> Set<InventoryLocation>();
    public DbSet<StockBalance> StockBalances => Set<StockBalance>();
    public DbSet<PurchaseInvoice> PurchaseInvoices=> Set<PurchaseInvoice>();
    public DbSet<PurchaseInvoiceLine> PurchaseInvoiceLines=> Set<PurchaseInvoiceLine>();
    public DbSet<StockMovement> StockMovements=> Set<StockMovement>();
    public DbSet<StockTransfer> StockTransfers=> Set<StockTransfer>();
    public DbSet<StockTransferLine> StockTransferLines=> Set<StockTransferLine>();
    public DbSet<BranchProductPrice> BranchProductPrices=> Set<BranchProductPrice>();
    public DbSet<BranchProductPriceHistory> BranchProductPriceHistories=> Set<BranchProductPriceHistory>();
    public DbSet<ApplicationUserBranch> UserBranchAssignments => Set<ApplicationUserBranch>();
    public DbSet<AuthSession> AuthSessions=> Set<AuthSession>();
    public DbSet<MarketApp.Domain.Entity.Finance.MonthClose> MonthCloses => Set<MarketApp.Domain.Entity.Finance.MonthClose>();
    public DbSet<MarketApp.Domain.Entity.Finance.MonthCloseShare> MonthCloseShares => Set<MarketApp.Domain.Entity.Finance.MonthCloseShare>();
    public DbSet<RefreshToken> RefreshTokens=> Set<RefreshToken>();
    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();


    // Add more DbSet properties for other entities as needed
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<MarketApp.Domain.Entity.Sales.BranchRequest>(b =>
        {
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Status).IsConcurrencyToken();
            b.HasIndex(x => new { x.Status, x.CreatedAtUtc });
        });
        modelBuilder.Entity<MarketApp.Domain.Entity.Finance.MonthClose>(b =>
        {
            b.HasIndex(x => new { x.Year, x.Month }).IsUnique();
            b.Property(x => x.Note).HasMaxLength(500);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ClosedByUserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<MarketApp.Domain.Entity.Finance.MonthCloseShare>(b =>
        {
            b.HasIndex(x => new { x.MonthCloseId, x.BranchId }).IsUnique();
            b.Property(x => x.BranchNetSdg).HasPrecision(18, 4);
            b.Property(x => x.ManagerShareSdg).HasPrecision(18, 4);
            b.Property(x => x.OwnerShareSdg).HasPrecision(18, 4);
            b.Property(x => x.Note).HasMaxLength(300);
            b.HasOne<MarketApp.Domain.Entity.Finance.MonthClose>().WithMany().HasForeignKey(x => x.MonthCloseId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<MarketApp.Domain.Entity.Main.Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<DocumentSequence>(b =>
        {
            b.HasKey(x => x.Prefix);
            b.Property(x => x.Prefix).HasMaxLength(64);
            b.ToTable("DocumentSequences", t => t.HasCheckConstraint("CK_DocumentSequences_LastValue", "\"LastValue\" > 0"));
        });
        modelBuilder.Entity<MarketApp.Domain.Entity.Sales.RegisterPolicy>().Property(x => x.Id).ValueGeneratedNever();
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(AppDbContext).Assembly);
    }


}
