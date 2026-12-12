using MarketApp.Domain.Entity.Purchasing;
using MarketApp.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MarketApp.Infrastructure.Persistence.Configurations;

public sealed class PurchaseReceiptConfiguration : IEntityTypeConfiguration<PurchaseReceipt>
{
    public void Configure(EntityTypeBuilder<PurchaseReceipt> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();
        b.Property(x => x.Number).HasMaxLength(64).IsRequired(); b.HasIndex(x => x.Number).IsUnique();
        b.HasIndex(x => x.ClientReceiptId).IsUnique().HasDatabaseName("IX_PurchaseReceipts_ClientReceiptId");
        b.Property(x => x.ReceivedAtUtc).HasColumnType("timestamp with time zone");
        b.HasIndex(x => new { x.PurchaseInvoiceId, x.ReceivedAtUtc });
        b.HasOne(x => x.PurchaseInvoice).WithMany().HasForeignKey(x => x.PurchaseInvoiceId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ReceivedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("PurchaseReceipts");
    }
}

public sealed class PurchaseReceiptLineConfiguration : IEntityTypeConfiguration<PurchaseReceiptLine>
{
    public void Configure(EntityTypeBuilder<PurchaseReceiptLine> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Quantity).HasPrecision(18, 3);
        b.HasOne<PurchaseReceipt>().WithMany(x => x.Lines).HasForeignKey(x => x.PurchaseReceiptId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PurchaseInvoiceLine>().WithMany().HasForeignKey(x => x.PurchaseInvoiceLineId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.PurchaseReceiptId, x.PurchaseInvoiceLineId }).IsUnique();
        b.ToTable("PurchaseReceiptLines", t => t.HasCheckConstraint("CK_PurchaseReceiptLines_Quantity", "\"Quantity\" > 0"));
    }
}
