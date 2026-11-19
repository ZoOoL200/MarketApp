using MarketApp.Domain.Entity.Purchasing;
using MarketApp.Domain.Entity.Pricing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace MarketApp.Infrastructure.Persistence.Configurations;
public sealed class PurchaseCurrencyConfiguration : IEntityTypeConfiguration<PurchaseCurrencySnapshot>, IEntityTypeConfiguration<PurchaseCurrencyLine>
{
    public void Configure(EntityTypeBuilder<PurchaseCurrencySnapshot> b)
    {
        b.ToTable("PurchaseCurrencySnapshots", t => {
            t.HasCheckConstraint("CK_PurchaseCurrency_Rate", "\"SdgPerUsd\" > 0 AND \"SdgPerUsd\" <= 1000000000");
            t.HasCheckConstraint("CK_PurchaseCurrency_Source", "(\"Source\" = 1 AND \"ExchangeRateId\" IS NOT NULL) OR (\"Source\" = 2 AND \"ApprovedByUserId\" IS NOT NULL AND \"Reason\" IS NOT NULL)");
        });
        b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
        b.HasOne<PurchaseInvoice>().WithOne(x => x.CurrencySnapshot).HasForeignKey<PurchaseCurrencySnapshot>(x => x.Id).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ExchangeRate>().WithMany().HasForeignKey(x => x.ExchangeRateId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.SdgPerUsd).HasPrecision(18, 6); b.Property(x => x.Reason).HasMaxLength(1000);
        b.Property(x => x.RequestHash).HasMaxLength(64); b.HasIndex(x => x.ClientOperationId).IsUnique();
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.PurchaseCurrencySnapshotId).OnDelete(DeleteBehavior.Restrict);
    }
    public void Configure(EntityTypeBuilder<PurchaseCurrencyLine> b)
    {
        b.ToTable("PurchaseCurrencyLines", t => t.HasCheckConstraint("CK_PurchaseCurrencyLine_Values", "\"Quantity\" > 0 AND \"UnitCostSdg\" >= 0 AND \"UnitCostUsd\" >= 0"));
        b.HasKey(x => x.Id); b.HasIndex(x => x.PurchaseInvoiceLineId).IsUnique();
        b.HasOne<PurchaseInvoiceLine>().WithMany().HasForeignKey(x => x.PurchaseInvoiceLineId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Quantity).HasPrecision(18, 3); b.Property(x => x.UnitCostSdg).HasPrecision(18, 4); b.Property(x => x.UnitCostUsd).HasPrecision(28, 12);
    }
}
