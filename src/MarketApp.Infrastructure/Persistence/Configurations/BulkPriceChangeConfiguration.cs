using MarketApp.Domain.Entity.Pricing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace MarketApp.Infrastructure.Persistence.Configurations;
public sealed class BulkPriceChangeConfiguration : IEntityTypeConfiguration<BulkPriceChange>
{
    public void Configure(EntityTypeBuilder<BulkPriceChange> b)
    {
        b.ToTable("BulkPriceChanges", t => t.HasCheckConstraint("CK_BulkPriceChange_Counts",
            "\"ChangedCount\" > 0 AND \"MatchedCount\" >= \"ChangedCount\" AND \"MatchedCount\" <= 5000"));
        b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();
        b.Property(x => x.PreviewHash).HasMaxLength(64).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(400).IsRequired();
        b.Property(x => x.ResultJson).IsRequired(); b.HasIndex(x => x.AppliedAtUtc);
        b.HasOne<ExchangeRate>().WithMany().HasForeignKey(x => x.ExchangeRateId).OnDelete(DeleteBehavior.Restrict);
    }
}
