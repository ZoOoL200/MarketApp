using MarketApp.Domain.Entity.Pricing;
using MarketApp.Domain.Entity.Inventory;
using MarketApp.Domain.Entity.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace MarketApp.Infrastructure.Persistence.Configurations;
public sealed class UsdPricingConfiguration : IEntityTypeConfiguration<UsdPricingActivation>,
    IEntityTypeConfiguration<BranchProductPrice>, IEntityTypeConfiguration<BranchProductPriceHistory>,
    IEntityTypeConfiguration<SalesInvoiceLine>, IEntityTypeConfiguration<StockTransferLine>
{
    public void Configure(EntityTypeBuilder<UsdPricingActivation> b)
    {
        b.ToTable("UsdPricingActivations",t=>t.HasCheckConstraint("CK_UsdActivation_Singleton","\"Id\" = 1"));
        b.HasKey(x=>x.Id);b.Property(x=>x.Id).ValueGeneratedNever();b.HasIndex(x=>x.ClientOperationId).IsUnique();
        b.Property(x=>x.RequestHash).HasMaxLength(64);b.Property(x=>x.PreviewHash).HasMaxLength(64);
        b.HasOne<ExchangeRate>().WithMany().HasForeignKey(x=>x.ExchangeRateId).OnDelete(DeleteBehavior.Restrict);
    }
    public void Configure(EntityTypeBuilder<BranchProductPrice> b)
    {
        b.Property(x=>x.BaselineUsd).HasPrecision(28,12);b.Property(x=>x.MinimumSellingUsd).HasPrecision(28,12);
        b.Property(x=>x.SdgPerUsd).HasPrecision(18,6);
        b.HasOne<ExchangeRate>().WithMany().HasForeignKey(x=>x.ExchangeRateId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("BranchProductPrices",t=>t.HasCheckConstraint("CK_UsdPrice_Values",
            "(\"BaselineUsd\" IS NULL OR \"BaselineUsd\" >= 0) AND (\"MinimumSellingUsd\" IS NULL OR \"MinimumSellingUsd\" >= 0) AND (\"BaselineUsd\" IS NULL OR \"MinimumSellingUsd\" IS NULL OR \"MinimumSellingUsd\" >= \"BaselineUsd\") AND (\"ExchangeRateId\" IS NULL OR \"SdgPerUsd\" > 0)"));
    }
    public void Configure(EntityTypeBuilder<BranchProductPriceHistory> b)
    {
        b.Property(x=>x.BaselineUsd).HasPrecision(28,12);b.Property(x=>x.MinimumSellingUsd).HasPrecision(28,12);
        b.Property(x=>x.SdgPerUsd).HasPrecision(18,6);
        b.HasOne<ExchangeRate>().WithMany().HasForeignKey(x=>x.ExchangeRateId).OnDelete(DeleteBehavior.Restrict);
    }
    public void Configure(EntityTypeBuilder<SalesInvoiceLine> b)
    {
        b.Property(x=>x.BaselineUsdSnapshot).HasPrecision(28,12);b.Property(x=>x.MinimumSellingUsdSnapshot).HasPrecision(28,12);
        b.Property(x=>x.SdgPerUsdSnapshot).HasPrecision(18,6);
        b.HasOne<ExchangeRate>().WithMany().HasForeignKey(x=>x.ExchangeRateIdSnapshot).OnDelete(DeleteBehavior.Restrict);
    }
    public void Configure(EntityTypeBuilder<StockTransferLine> b)
    {
        b.Property(x=>x.BaselineUsd).HasPrecision(28,12);
        b.HasOne<ExchangeRate>().WithMany().HasForeignKey(x=>x.ExchangeRateId).OnDelete(DeleteBehavior.Restrict);
    }
}
