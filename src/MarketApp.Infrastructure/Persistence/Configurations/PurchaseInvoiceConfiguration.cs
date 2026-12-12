using MarketApp.Domain.Entity.Purchasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MarketApp.Infrastructure.Persistence.Configurations;

public class PurchaseInvoiceConfiguration
    : IEntityTypeConfiguration<PurchaseInvoice>
{
    public void Configure(EntityTypeBuilder<PurchaseInvoice> builder)
    {
        builder.ToTable("PurchaseInvoices", table =>
        {
            table.HasCheckConstraint(
                "CK_PurchaseInvoices_Status",
                "\"Status\" IN (1, 2, 3, 4)");

            table.HasCheckConstraint(
                "CK_PurchaseInvoices_PostedAt",
                "(\"Status\" = 1 AND \"PostedAtUtc\" IS NULL) OR " +
                "(\"Status\" IN (2, 3, 4) AND \"PostedAtUtc\" IS NOT NULL)");

            table.HasCheckConstraint(
                "CK_PurchaseInvoices_Currency",
                "(\"Currency\" = 'USD' AND \"CurrencyPerUsd\" = 1) OR " +
                "(\"Currency\" <> 'USD' AND \"CurrencyPerUsd\" > 0)");
        });

        builder.Property(i => i.Currency).HasMaxLength(3).IsRequired();
        builder.HasOne<MarketApp.Domain.Entity.Purchasing.PurchaseCurrency>().WithMany()
            .HasForeignKey(i => i.Currency).OnDelete(DeleteBehavior.Restrict);
        builder.Property(i => i.CurrencyPerUsd).HasPrecision(18, 6);
        builder.Property(i => i.PaidUpfrontAmount).HasPrecision(18, 4);
        builder.Property(i => i.PaidInFull).HasDefaultValue(true);

        builder.ToTable("PurchaseInvoices", t => t.HasCheckConstraint("CK_PurchaseInvoices_ReceivedAt", "(\"Status\" IN (1, 2) AND \"ReceivedAtUtc\" IS NULL AND \"ReceivedByUserId\" IS NULL) OR (\"Status\" IN (3, 4) AND \"ReceivedAtUtc\" IS NOT NULL)"));
        builder.ToTable("PurchaseInvoices", t => t.HasCheckConstraint("CK_PurchaseInvoices_ShortageClosed", "(\"ShortageClosedAtUtc\" IS NULL AND \"ShortageClosedByUserId\" IS NULL AND \"ShortageCloseReason\" IS NULL) OR (\"Status\" = 3 AND \"ShortageClosedAtUtc\" IS NOT NULL AND \"ShortageClosedByUserId\" IS NOT NULL AND \"ShortageCloseReason\" IS NOT NULL)"));
        builder.Property(i => i.ShortageCloseReason).HasMaxLength(1000);
        builder.Property(i => i.ShortageClosedAtUtc).HasColumnType("timestamp with time zone");
        builder.HasOne<MarketApp.Infrastructure.Identity.ApplicationUser>().WithMany().HasForeignKey(i => i.ShortageClosedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(i => i.FinanceReviewReason).HasMaxLength(1000);
        builder.Property(i => i.ReceivedAtUtc).HasColumnType("timestamp with time zone");
        builder.HasKey(i => i.Id);

        builder.Property(i => i.Number)
            .IsRequired()
            .HasMaxLength(64);

        builder.HasIndex(i => i.Number)
            .IsUnique();

        builder.Property(i => i.SupplierInvoiceNumber)
            .HasMaxLength(100);

        builder.Property(i => i.InvoiceDate)
            .HasColumnType("date");

        builder.Property(i => i.Status)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(i => i.Notes)
            .HasMaxLength(1000);

        builder.Property(i => i.CreatedAtUtc)
            .HasColumnType("timestamp with time zone");

        builder.Property(i => i.UpdatedAtUtc)
            .HasColumnType("timestamp with time zone");

        builder.Property(i => i.PostedAtUtc)
            .HasColumnType("timestamp with time zone");

        builder.Property(i => i.Version)
            .IsRowVersion();

        builder.HasOne(i => i.Supplier)
            .WithMany()
            .HasForeignKey(i => i.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(i => i.InventoryLocation)
            .WithMany()
            .HasForeignKey(i => i.InventoryLocationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}