using MarketApp.Domain.Entity.Main;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MarketApp.Infrastructure.Persistence.Configurations;

public class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> builder)
    {
        builder.ToTable("Branches");

        builder.HasKey(b => b.Id);

        builder.Property(b => b.Name)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(b => b.Code)
            .IsRequired()
            .HasMaxLength(32);

        builder.HasIndex(b => b.Code)
            .IsUnique();

        builder.Property(b => b.Address)
            .HasMaxLength(300);

        builder.Property(b => b.Phone)
            .HasMaxLength(30);

        builder.Property(b => b.CashFloatSdg)
            .HasPrecision(18, 2);

        builder.Property(b => b.HeldCashSdg)
            .HasPrecision(20, 7);

        builder.ToTable("Branches", t =>
        {
            t.HasCheckConstraint("CK_Branches_CashFloat", "\"CashFloatSdg\" >= 0");
            t.HasCheckConstraint("CK_Branches_HeldCash", "\"HeldCashSdg\" >= 0");
        });
    }
}