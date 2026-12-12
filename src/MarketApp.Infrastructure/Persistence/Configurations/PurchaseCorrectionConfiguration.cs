using MarketApp.Domain.Entity.Main;
using MarketApp.Domain.Entity.Purchasing;
using MarketApp.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MarketApp.Infrastructure.Persistence.Configurations;

public sealed class PurchaseCorrectionConfiguration : IEntityTypeConfiguration<PurchaseCorrection>
{
    public void Configure(EntityTypeBuilder<PurchaseCorrection> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Number).HasMaxLength(64).IsRequired(); b.HasIndex(x => x.Number).IsUnique();
        b.Property(x => x.RequestHash).HasMaxLength(64).IsRequired(); b.HasIndex(x => x.ClientCorrectionId).IsUnique();
        b.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
        b.Property(x => x.TotalChange).HasPrecision(24, 8);
        b.Property(x => x.OwnerAdjustmentUsd).HasPrecision(24, 8);
        b.HasIndex(x => new { x.PurchaseInvoiceId, x.CreatedAtUtc });
        b.HasIndex(x => x.CreatedAtUtc);
        b.HasOne(x => x.PurchaseInvoice).WithMany().HasForeignKey(x => x.PurchaseInvoiceId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("PurchaseCorrections");
    }
}
public sealed class PurchaseCorrectionLineConfiguration : IEntityTypeConfiguration<PurchaseCorrectionLine>
{
    public void Configure(EntityTypeBuilder<PurchaseCorrectionLine> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne(x => x.PurchaseCorrection).WithMany(x => x.Lines).HasForeignKey(x => x.PurchaseCorrectionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PurchaseInvoiceLine>().WithMany().HasForeignKey(x => x.PurchaseInvoiceLineId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.PurchaseCorrectionId, x.PurchaseInvoiceLineId }).IsUnique();
        b.Property(x => x.Quantity).HasPrecision(18, 3);
        b.Property(x => x.QuantityStillInStock).HasPrecision(18, 3);
        b.Property(x => x.OldUnitPrice).HasPrecision(18, 4); b.Property(x => x.NewUnitPrice).HasPrecision(18, 4);
        b.Property(x => x.OldUnitCostUsd).HasPrecision(18, 6); b.Property(x => x.NewUnitCostUsd).HasPrecision(18, 6);
        b.Property(x => x.StockValueChangeUsd).HasPrecision(24, 8); b.Property(x => x.OwnerAdjustmentUsd).HasPrecision(24, 8);
        b.ToTable("PurchaseCorrectionLines", t => t.HasCheckConstraint("CK_PurchaseCorrectionLine",
            "\"NewUnitPrice\" > 0 AND \"NewUnitCostUsd\" > 0 AND \"QuantityStillInStock\" >= 0 AND \"QuantityStillInStock\" <= \"Quantity\""));
    }
}
public sealed class SupplierPaymentConfiguration : IEntityTypeConfiguration<SupplierPayment>
{
    public void Configure(EntityTypeBuilder<SupplierPayment> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.RequestHash).HasMaxLength(64).IsRequired(); b.HasIndex(x => x.ClientPaymentId).IsUnique();
        b.Property(x => x.Currency).HasMaxLength(3).IsFixedLength().IsRequired();
        b.Property(x => x.Amount).HasPrecision(18, 4);
        b.Property(x => x.Reference).HasMaxLength(150); b.Property(x => x.Note).HasMaxLength(1000).IsRequired();
        b.Property(x => x.VoidReason).HasMaxLength(1000);
        b.HasIndex(x => new { x.SupplierId, x.PaidOn, x.Id });
        b.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PurchaseCurrency>().WithMany().HasForeignKey(x => x.Currency).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.VoidedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("SupplierPayments", t =>
        {
            t.HasCheckConstraint("CK_SupplierPayment_Amount", "\"Amount\" > 0");
            t.HasCheckConstraint("CK_SupplierPayment_Void", """
                ("VoidedAtUtc" IS NULL AND "VoidedByUserId" IS NULL AND "VoidReason" IS NULL) OR
                ("VoidedAtUtc" IS NOT NULL AND "VoidedByUserId" IS NOT NULL AND "VoidReason" IS NOT NULL)
                """);
        });
    }
}
