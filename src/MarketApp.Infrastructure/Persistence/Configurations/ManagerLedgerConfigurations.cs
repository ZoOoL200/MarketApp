using MarketApp.Domain.Entity.Finance;
using MarketApp.Domain.Entity.Main;
using MarketApp.Domain.Entity.Sales;
using MarketApp.Infrastructure.Identity;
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
        b.Property(x=>x.HasSettlement).HasDefaultValue(true);
    }
}
public sealed class ManagerLedgerEntryConfiguration : IEntityTypeConfiguration<ManagerLedgerEntry>
{
    public void Configure(EntityTypeBuilder<ManagerLedgerEntry> b)
    {
        b.ToTable("ManagerLedgerEntries",t=>t.HasCheckConstraint("CK_ManagerLedger_Kind", "(\"Kind\" = 'Settlement' AND \"ReversesEntryId\" IS NULL) OR (\"Kind\" IN ('Payment', 'Withdrawal', 'CashShortage', 'DefectiveReturn') AND \"ChangeSdg\" < 0 AND \"ReversesEntryId\" IS NULL) OR (\"Kind\" = 'Reversal' AND \"ChangeSdg\" > 0 AND \"ReversesEntryId\" IS NOT NULL)"));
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

public sealed class WithdrawalRequestConfiguration : IEntityTypeConfiguration<WithdrawalRequest>
{
    public void Configure(EntityTypeBuilder<WithdrawalRequest> b)
    {
        b.HasKey(x=>x.Id);
        b.Property(x=>x.Number).HasMaxLength(64).IsRequired(); b.HasIndex(x=>x.Number).IsUnique();
        b.Property(x=>x.RequestHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x=>new{x.BranchId,x.ClientRequestId}).IsUnique();
        b.HasIndex(x=>new{x.BranchId,x.RequestedAtUtc,x.Id}); b.HasIndex(x=>new{x.Status,x.RequestedAtUtc});
        b.HasIndex(x=>new{x.BranchId,x.DailyClosingId});
        b.Property(x=>x.AmountSdg).HasPrecision(18,4);
        b.Property(x=>x.Note).HasMaxLength(1000).IsRequired(); b.Property(x=>x.DecisionNote).HasMaxLength(1000);
        b.Property(x=>x.Status).HasConversion<int>(); b.Property(x=>x.Version).IsRowVersion();
        b.HasOne<Branch>().WithMany().HasForeignKey(x=>x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x=>x.ManagerUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x=>x.DecidedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ManagerLedgerEntry>().WithMany().HasForeignKey(x=>x.LedgerEntryId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x=>x.LedgerEntryId).IsUnique();
        b.HasOne<DailyClosing>().WithMany().HasForeignKey(x=>x.DailyClosingId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("WithdrawalRequests",t=>
        {
            t.HasCheckConstraint("CK_Withdrawal_Amount","\"AmountSdg\" > 0");
            t.HasCheckConstraint("CK_Withdrawal_Status","""
                ("Status" = 1 AND "DecidedByUserId" IS NULL AND "DecidedAtUtc" IS NULL AND "LedgerEntryId" IS NULL AND NOT "IsAdvance") OR
                ("Status" = 2 AND "DecidedByUserId" IS NOT NULL AND "DecidedAtUtc" IS NOT NULL AND "LedgerEntryId" IS NOT NULL) OR
                ("Status" IN (3, 4) AND "DecidedByUserId" IS NOT NULL AND "DecidedAtUtc" IS NOT NULL AND "LedgerEntryId" IS NULL AND NOT "IsAdvance")
                """);
            t.HasCheckConstraint("CK_Withdrawal_Closing","\"DailyClosingId\" IS NULL OR (\"Status\" = 2 AND \"PaidFromDrawer\")");
        });
    }
}
