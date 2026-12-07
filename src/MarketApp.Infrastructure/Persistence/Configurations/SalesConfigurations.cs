using MarketApp.Domain.Entity.Sales;
using MarketApp.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MarketApp.Infrastructure.Persistence.Configurations;

public sealed class SalesInvoiceConfiguration : IEntityTypeConfiguration<SalesInvoice>
{
    public void Configure(EntityTypeBuilder<SalesInvoice> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Number).HasMaxLength(64).IsRequired();
        b.Property(x => x.ReceiptBranchCode).HasMaxLength(32);
        b.Property(x => x.OfflineReference).HasMaxLength(40);
        b.HasIndex(x => new { x.BranchId, x.ReceiptDay, x.ReceiptSequence }).IsUnique().HasDatabaseName("UX_Sale_Branch_Day_Sequence");
        b.HasIndex(x => new { x.ReceiptBranchCode, x.ReceiptDay, x.ReceiptSequence }).IsUnique().HasDatabaseName("UX_Sale_Code_Day_Sequence");
        b.HasIndex(x => new { x.BranchId, x.OfflineReference }).HasDatabaseName("IX_Sale_OfflineReference");
        b.HasIndex(x => x.Number).IsUnique();
        b.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Property(x => x.ManagerSharePercentSnapshot).HasPrecision(7, 4);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ManagerUserIdSnapshot).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("SalesInvoices", t => t.HasCheckConstraint("CK_SalesInvoices_ManagerShare", """
            "ManagerSharePercentSnapshot" BETWEEN 0 AND 100 AND
            ("ManagerUserIdSnapshot" IS NOT NULL OR "ManagerSharePercentSnapshot" = 0)
            """));
        b.Property(x => x.PaymentMethod).HasConversion<int>();
        b.Property(x => x.CashAmountSdg).HasPrecision(20, 7);
        b.Property(x => x.BankakAmountSdg).HasPrecision(20, 7);
        b.Property(x => x.BankakReference).HasMaxLength(100);
        b.HasOne<DailyClosing>().WithMany().HasForeignKey(x => x.DailyClosingId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.BranchId, x.DailyClosingId });
        b.ToTable("SalesInvoices", t => t.HasCheckConstraint("CK_SalesInvoices_Payment", """
            "CashAmountSdg" >= 0 AND "BankakAmountSdg" >= 0 AND
            (("PaymentMethod" = 1 AND "BankakAmountSdg" = 0) OR
             ("PaymentMethod" = 2 AND "CashAmountSdg" = 0) OR
             ("PaymentMethod" = 3 AND "CashAmountSdg" > 0 AND "BankakAmountSdg" > 0)) AND
            ("BankakReference" IS NULL OR "BankakAmountSdg" > 0)
            """));
        b.HasIndex(x => new { x.BranchId, x.ClientSaleId }).IsUnique();
        b.HasIndex(x => new { x.BranchId, x.SoldAtUtc, x.Id });
        b.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.InventoryLocation).WithMany().HasForeignKey(x => x.InventoryLocationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.SoldByUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ReconciledByUserId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("SalesInvoices", t => t.HasCheckConstraint("CK_SalesInvoices_Reconciliation", """
            ("ReconciledByUserId" IS NULL AND "ReconciledAtUtc" IS NULL) OR
            ("ReconciledByUserId" IS NOT NULL AND "ReconciledAtUtc" IS NOT NULL AND "IsOffline")
            """));
    }
}
public sealed class SalesInvoiceLineConfiguration : IEntityTypeConfiguration<SalesInvoiceLine>
{
    public void Configure(EntityTypeBuilder<SalesInvoiceLine> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.ProductNameSnapshot).HasMaxLength(200).IsRequired();
        b.Property(x => x.ProductSkuSnapshot).HasMaxLength(64).IsRequired();
        b.Property(x => x.Quantity).HasPrecision(18, 3);
        b.Property(x => x.ReturnedQuantity).HasPrecision(18, 3);
        b.Property(x => x.Version).IsRowVersion();
        b.Property(x => x.BaselineUnitPriceSnapshot).HasPrecision(18, 4);
        b.Property(x => x.MinimumSellingPriceSnapshot).HasPrecision(18, 4);
        b.Property(x => x.SellingUnitPrice).HasPrecision(18, 4);
        b.HasIndex(x => new { x.SalesInvoiceId, x.LineNumber }).IsUnique();
        b.Property(x => x.SourceLocationName).HasMaxLength(100).IsRequired();
        b.HasOne<MarketApp.Domain.Entity.Main.InventoryLocation>().WithMany().HasForeignKey(x => x.SourceLocationId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.SalesInvoiceId, x.ProductId, x.SourceLocationId })
            .IsUnique().HasDatabaseName("UX_SalesLines_Product_Source");
        b.HasOne(x => x.SalesInvoice).WithMany(x => x.Lines).HasForeignKey(x => x.SalesInvoiceId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("SalesInvoiceLines", t =>
        {
            t.HasCheckConstraint("CK_SalesLines_Quantity", "\"Quantity\" > 0 AND \"ReturnedQuantity\" >= 0 AND \"ReturnedQuantity\" <= \"Quantity\"");
            t.HasCheckConstraint("CK_SalesLines_Price", "\"BaselineUnitPriceSnapshot\" >= 0 AND \"MinimumSellingPriceSnapshot\" >= 0 AND \"SellingUnitPrice\" >= CASE WHEN \"LegacyBelowBaseline\" THEN \"MinimumSellingPriceSnapshot\" ELSE \"BaselineUnitPriceSnapshot\" END");
            t.HasCheckConstraint("CK_SalesLines_Sequence", "\"LineNumber\" > 0 AND \"PriceRevisionSnapshot\" > 0");
        });
    }
}
