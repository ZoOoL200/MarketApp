using MarketApp.Domain.Entity.Sales;
using MarketApp.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MarketApp.Infrastructure.Persistence.Configurations;

public sealed class DailyClosingConfiguration : IEntityTypeConfiguration<DailyClosing>
{
    public void Configure(EntityTypeBuilder<DailyClosing> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Number).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.Number).IsUnique();
        b.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();
        b.HasIndex(x => new { x.BranchId, x.ClientClosingId }).IsUnique();
        b.HasIndex(x => new { x.BranchId, x.SubmittedAtUtc, x.Id });
        b.HasIndex(x => new { x.Status, x.SubmittedAtUtc });
        foreach (var amount in new[] { nameof(DailyClosing.CashSalesSdg), nameof(DailyClosing.BankakSalesSdg),
                     nameof(DailyClosing.CashRefundsSdg), nameof(DailyClosing.BankakRefundsSdg), nameof(DailyClosing.DrawerExpensesSdg), nameof(DailyClosing.BankakExpensesSdg),
                     nameof(DailyClosing.DrawerWithdrawalsSdg), nameof(DailyClosing.ExpectedCashSdg), nameof(DailyClosing.ExpectedBankakSdg),
                     nameof(DailyClosing.CashDifferenceSdg) })
            b.Property(amount).HasPrecision(20, 7);
        b.Property(x => x.CashFloatSdg).HasPrecision(18, 2);
        b.Property(x => x.HeldCashSdg).HasPrecision(20, 7);
        b.Property(x => x.PendingOfflineCashSdg).HasPrecision(20, 7);
        b.Property(x => x.ReturnReason).HasMaxLength(1000);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ReturnedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<MarketApp.Domain.Entity.Finance.ManagerLedgerEntry>().WithMany().HasForeignKey(x => x.ShortageLedgerEntryId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.ShortageLedgerEntryId).IsUnique();
        b.Property(x => x.CountedCashSdg).HasPrecision(18, 2);
        b.Property(x => x.ManagerNote).HasMaxLength(1000);
        b.Property(x => x.ConfirmationNote).HasMaxLength(1000);
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.Version).IsRowVersion();
        b.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.SubmittedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ConfirmedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("DailyClosings", t =>
        {
            t.HasCheckConstraint("CK_DailyClosing_Amounts", """
                "CashSalesSdg" >= 0 AND "BankakSalesSdg" >= 0 AND "CashRefundsSdg" >= 0 AND "BankakRefundsSdg" >= 0 AND
                "DrawerExpensesSdg" >= 0 AND "BankakExpensesSdg" >= 0 AND "DrawerWithdrawalsSdg" >= 0 AND "CashFloatSdg" >= 0 AND "HeldCashSdg" >= 0 AND "CountedCashSdg" >= 0 AND
                "SalesCount" >= 0 AND "ReturnsCount" >= 0 AND "ExpensesCount" >= 0
                """);
            t.HasCheckConstraint("CK_DailyClosing_Status", """
                ("Status" = 1 AND "ConfirmedByUserId" IS NULL AND "ConfirmedAtUtc" IS NULL AND "ConfirmationNote" IS NULL AND
                    "ReturnedByUserId" IS NULL AND "ReturnedAtUtc" IS NULL AND "ReturnReason" IS NULL AND "ShortageLedgerEntryId" IS NULL) OR
                ("Status" = 2 AND "ConfirmedByUserId" IS NOT NULL AND "ConfirmedAtUtc" IS NOT NULL AND "ReturnedByUserId" IS NULL AND
                    ("CashDifferenceSdg" >= 0 OR "ShortageLedgerEntryId" IS NOT NULL)) OR
                ("Status" = 3 AND "ReturnedByUserId" IS NOT NULL AND "ReturnedAtUtc" IS NOT NULL AND "ReturnReason" IS NOT NULL AND
                    "ConfirmedByUserId" IS NULL AND "ShortageLedgerEntryId" IS NULL)
                """);
        });
    }
}

public sealed class HeldCashMovementConfiguration : IEntityTypeConfiguration<HeldCashMovement>
{
    public void Configure(EntityTypeBuilder<HeldCashMovement> b)
    {
        b.HasKey(x => x.Id);
        b.HasIndex(x => x.ClientOperationId).IsUnique();
        b.HasIndex(x => new { x.BranchId, x.CreatedAtUtc, x.Id });
        b.Property(x => x.Kind).HasMaxLength(20).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
        b.Property(x => x.ChangeSdg).HasPrecision(20, 7);
        b.Property(x => x.BalanceAfterSdg).HasPrecision(20, 7);
        b.HasOne<MarketApp.Domain.Entity.Main.Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DailyClosing>().WithMany().HasForeignKey(x => x.DailyClosingId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("HeldCashMovements", t => t.HasCheckConstraint("CK_HeldCash_Kind", """
            (("Kind" = 'Surplus' AND "ChangeSdg" > 0 AND "DailyClosingId" IS NOT NULL) OR
             ("Kind" = 'Release' AND "ChangeSdg" < 0 AND "DailyClosingId" IS NULL)) AND "BalanceAfterSdg" >= 0
            """));
    }
}
