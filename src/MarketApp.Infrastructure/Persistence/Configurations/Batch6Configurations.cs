using MarketApp.Domain.Entity.Main;
using MarketApp.Domain.Entity.Sales;
using MarketApp.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MarketApp.Infrastructure.Persistence.Configurations;

public sealed class PendingOfflineSaleConfiguration : IEntityTypeConfiguration<PendingOfflineSale>
{
    public void Configure(EntityTypeBuilder<PendingOfflineSale> b)
    {
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.BranchId, x.ClientSaleId }).IsUnique();
        b.HasIndex(x => new { x.Status, x.CreatedAtUtc });
        b.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();
        b.Property(x => x.SubmissionJson).IsRequired();
        b.Property(x => x.TotalSdg).HasPrecision(20, 4); b.Property(x => x.CashSdg).HasPrecision(20, 4); b.Property(x => x.BankakSdg).HasPrecision(20, 4);
        b.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        b.Property(x => x.Status).HasMaxLength(20).IsRequired();
        b.Property(x => x.ResolutionNote).HasMaxLength(1000);
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.SoldByUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ResolvedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SalesInvoice>().WithMany().HasForeignKey(x => x.SalesInvoiceId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("PendingOfflineSales", t => t.HasCheckConstraint("CK_PendingOfflineSale_Status", """
            ("Status" = 'Pending' AND "ResolvedAtUtc" IS NULL AND "SalesInvoiceId" IS NULL) OR
            ("Status" = 'Posted' AND "ResolvedAtUtc" IS NOT NULL AND "SalesInvoiceId" IS NOT NULL) OR
            ("Status" = 'Voided' AND "ResolvedAtUtc" IS NOT NULL AND "SalesInvoiceId" IS NULL AND "ResolutionNote" IS NOT NULL)
            """));
    }
}
public sealed class CashierRegisterConfiguration : IEntityTypeConfiguration<CashierRegister>
{
    public void Configure(EntityTypeBuilder<CashierRegister> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.AppVersion).HasMaxLength(40);
        b.HasIndex(x => x.BranchId);
        b.Property(x => x.Code).HasMaxLength(8);
        b.HasIndex(x => new { x.BranchId, x.Code }).IsUnique().HasDatabaseName("UX_CashierRegister_Branch_Code");
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.LastUserId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("CashierRegisters", t => t.HasCheckConstraint("CK_CashierRegister_Pending", "\"PendingSales\" >= 0"));
    }
}
