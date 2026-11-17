using MarketApp.Domain.Entity.Pricing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace MarketApp.Infrastructure.Persistence.Configurations;
public sealed class ExchangeRateConfiguration : IEntityTypeConfiguration<ExchangeRate>
{
    public void Configure(EntityTypeBuilder<ExchangeRate> b)
    {
        b.ToTable("ExchangeRates",t=>t.HasCheckConstraint("CK_ExchangeRate_Positive","\"SdgPerUsd\" > 0 AND \"SdgPerUsd\" <= 1000000000"));
        b.HasKey(x=>x.Id);
        b.HasIndex(x=>x.ClientOperationId).IsUnique();
        b.HasIndex(x=>x.Version).IsUnique();
        b.Property(x=>x.SdgPerUsd).HasPrecision(18,6);
        b.Property(x=>x.RequestHash).HasMaxLength(64);
        b.Property(x=>x.ApprovedByName).HasMaxLength(150);
        b.Property(x=>x.Reason).HasMaxLength(1000);
        b.HasIndex(x=>x.ApprovedAtUtc);
    }
}
public sealed class ExchangeRateStateConfiguration : IEntityTypeConfiguration<ExchangeRateState>
{
    public void Configure(EntityTypeBuilder<ExchangeRateState> b)
    {
        b.ToTable("ExchangeRateStates",t=>t.HasCheckConstraint("CK_ExchangeRateState_Singleton","\"Id\" = 1"));
        b.HasKey(x=>x.Id);
        b.Property(x=>x.Id).ValueGeneratedNever();
        b.Property(x=>x.Version).IsConcurrencyToken();
        b.HasOne<ExchangeRate>().WithMany().HasForeignKey(x=>x.CurrentRateId).OnDelete(DeleteBehavior.Restrict);
        b.HasData(new ExchangeRateState{Id=1,CurrentRateId=null,Version=0});
    }
}
