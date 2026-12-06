using MarketApp.Domain.Entity.Finance;
using MarketApp.Domain.Entity.Main;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace MarketApp.Infrastructure.Persistence.Configurations;
public sealed class BranchFinanceAccountConfiguration : IEntityTypeConfiguration<BranchFinanceAccount>
{
    public void Configure(EntityTypeBuilder<BranchFinanceAccount> b)
    {
        b.ToTable("BranchFinanceAccounts"); b.HasKey(x=>x.BranchId);
        b.HasOne<Branch>().WithMany().HasForeignKey(x=>x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x=>x.Version).IsConcurrencyToken(); b.HasIndex(x=>x.ManagerUserId);
        b.Property(x=>x.CumulativeNetSdg).HasPrecision(24,4);
        b.Property(x=>x.EntitlementSdg).HasPrecision(24,4);
        b.Property(x=>x.AvailableSdg).HasPrecision(24,4);
    }
}
public sealed class ManagerLedgerEntryConfiguration : IEntityTypeConfiguration<ManagerLedgerEntry>
{
    public void Configure(EntityTypeBuilder<ManagerLedgerEntry> b)
    {
        b.ToTable("ManagerLedgerEntries",t=>t.HasCheckConstraint("CK_ManagerLedger_Kind", "(\"Kind\" = 'Settlement' AND \"ReversesEntryId\" IS NULL) OR (\"Kind\" = 'Payment' AND \"ChangeSdg\" < 0 AND \"ReversesEntryId\" IS NULL) OR (\"Kind\" = 'Reversal' AND \"ChangeSdg\" > 0 AND \"ReversesEntryId\" IS NOT NULL)"));
        b.HasKey(x=>x.Id); b.HasIndex(x=>x.ClientOperationId).IsUnique();
        b.HasIndex(x=>new{x.BranchId,x.Sequence}).IsUnique();
        b.HasIndex(x=>x.ReversesEntryId).IsUnique(); b.HasIndex(x=>new{x.ManagerUserId,x.CreatedAtUtc});
        b.HasOne<BranchFinanceAccount>().WithMany().HasForeignKey(x=>x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ManagerLedgerEntry>().WithMany().HasForeignKey(x=>x.ReversesEntryId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x=>x.RequestHash).HasMaxLength(64); b.Property(x=>x.Kind).HasMaxLength(20);
        b.Property(x=>x.Reason).HasMaxLength(1000); b.Property(x=>x.Reference).HasMaxLength(150);
        b.Property(x=>x.ChangeSdg).HasPrecision(24,4); b.Property(x=>x.AvailableAfterSdg).HasPrecision(24,4);
        b.Property(x=>x.EntitlementSdg).HasPrecision(24,4); b.Property(x=>x.CumulativeNetSdg).HasPrecision(24,4);
    }
}
