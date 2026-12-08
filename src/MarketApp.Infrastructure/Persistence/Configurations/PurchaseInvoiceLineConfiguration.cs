using MarketApp.Domain.Entity.Purchasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MarketApp.Infrastructure.Persistence.Configurations;

public class PurchaseInvoiceLineConfiguration
    : IEntityTypeConfiguration<PurchaseInvoiceLine>
{
    public void Configure(
        EntityTypeBuilder<PurchaseInvoiceLine> builder)
    {
        builder.ToTable("PurchaseInvoiceLines", table =>
        {
            table.HasCheckConstraint(
                "CK_PurchaseInvoiceLines_LineNumber",
                "\"LineNumber\" > 0");

            table.HasCheckConstraint(
                "CK_PurchaseInvoiceLines_Quantity",
                "\"Quantity\" > 0");

            table.HasCheckConstraint(
                "CK_PurchaseInvoiceLines_UnitPrice",
                "\"UnitPrice\" >= 0 AND \"UnitCostUsd\" >= 0");

            table.HasCheckConstraint(
                "CK_PurchaseInvoiceLines_Received",
                "\"ReceivedQuantity\" >= 0 AND \"ShortageClosedQuantity\" >= 0 AND " +
                "\"ReceivedQuantity\" + \"ShortageClosedQuantity\" <= \"Quantity\"");
        });

        builder.HasKey(l => l.Id);

        builder.Property(l => l.Quantity)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(l => l.UnitPrice).HasPrecision(18, 4);
        builder.Property(l => l.ReceivedQuantity).HasPrecision(18, 3);
        builder.Property(l => l.ShortageClosedQuantity).HasPrecision(18, 3);
        builder.Ignore(l => l.OutstandingQuantity);

        builder.Property(l => l.UnitCostUsd).HasPrecision(18, 6);

        builder.HasIndex(l => new
        {
            l.PurchaseInvoiceId,
            l.LineNumber
        })
            .IsUnique()
            .HasDatabaseName("UX_PurchaseInvoiceLines_Invoice_Line");

        builder.HasOne(l => l.PurchaseInvoice)
            .WithMany(i => i.Lines)
            .HasForeignKey(l => l.PurchaseInvoiceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(l => l.Product)
            .WithMany()
            .HasForeignKey(l => l.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}