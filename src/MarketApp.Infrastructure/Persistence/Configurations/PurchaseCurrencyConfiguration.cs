using MarketApp.Domain.Entity.Purchasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MarketApp.Infrastructure.Persistence.Configurations;

public sealed class PurchaseCurrencyConfiguration : IEntityTypeConfiguration<PurchaseCurrency>
{
    private static readonly DateTime Seeded = new(2026, 12, 6, 0, 0, 0, DateTimeKind.Utc);

    public void Configure(EntityTypeBuilder<PurchaseCurrency> b)
    {
        b.ToTable("PurchaseCurrencies", t => t.HasCheckConstraint("CK_PurchaseCurrencies_Code",
            "length(\"Code\") = 3 AND \"Code\" = upper(\"Code\") AND \"Code\" <> 'SDG' AND (\"Code\" <> 'USD' OR \"IsActive\")"));
        b.HasKey(x => x.Code);
        b.Property(x => x.Code).HasMaxLength(3);
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.HasData(
            new PurchaseCurrency { Code = "USD", Name = "دولار أمريكي", CreatedAtUtc = Seeded },
            new PurchaseCurrency { Code = "EGP", Name = "جنيه مصري", CreatedAtUtc = Seeded },
            new PurchaseCurrency { Code = "CNY", Name = "يوان صيني", CreatedAtUtc = Seeded });
    }
}
