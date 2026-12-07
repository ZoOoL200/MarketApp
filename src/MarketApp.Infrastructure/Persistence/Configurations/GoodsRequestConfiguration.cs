using MarketApp.Domain.Entity.Inventory;
using MarketApp.Domain.Entity.Main;
using MarketApp.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MarketApp.Infrastructure.Persistence.Configurations;

public sealed class GoodsRequestConfiguration : IEntityTypeConfiguration<GoodsRequest>
{
    public void Configure(EntityTypeBuilder<GoodsRequest> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Number).HasMaxLength(40).IsRequired(); b.HasIndex(x => x.Number).IsUnique();
        b.Property(x => x.RequestHash).HasMaxLength(64).IsRequired(); b.HasIndex(x => x.ClientRequestId).IsUnique();
        b.Property(x => x.Note).HasMaxLength(1000);
        b.Property(x => x.Status).HasMaxLength(20).IsRequired();
        b.Property(x => x.CloseReason).HasMaxLength(1000);
        b.HasIndex(x => new { x.Status, x.CreatedAtUtc });
        b.HasIndex(x => new { x.BranchId, x.CreatedAtUtc });
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StockTransfer>().WithMany().HasForeignKey(x => x.StockTransferId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ClosedByUserId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("GoodsRequests", t => t.HasCheckConstraint("CK_GoodsRequest_Status", """
            ("Status" = 'Open' AND "ClosedAtUtc" IS NULL AND "StockTransferId" IS NULL) OR
            ("Status" = 'Fulfilled' AND "ClosedAtUtc" IS NOT NULL AND "StockTransferId" IS NOT NULL) OR
            ("Status" IN ('Rejected','Cancelled') AND "ClosedAtUtc" IS NOT NULL AND "StockTransferId" IS NULL AND "CloseReason" IS NOT NULL)
            """));
    }
}
public sealed class GoodsRequestLineConfiguration : IEntityTypeConfiguration<GoodsRequestLine>
{
    public void Configure(EntityTypeBuilder<GoodsRequestLine> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Quantity).HasPrecision(18, 3);
        b.HasOne(x => x.GoodsRequest).WithMany(x => x.Lines).HasForeignKey(x => x.GoodsRequestId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.GoodsRequestId, x.LineNumber }).IsUnique();
        b.ToTable("GoodsRequestLines", t => t.HasCheckConstraint("CK_GoodsRequestLine_Quantity", "\"Quantity\" > 0"));
    }
}
