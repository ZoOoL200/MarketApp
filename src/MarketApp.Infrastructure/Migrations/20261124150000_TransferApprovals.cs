using Microsoft.EntityFrameworkCore.Migrations;
namespace MarketApp.Infrastructure.Migrations;
public partial class TransferApprovals : Migration
{
    protected override void Up(MigrationBuilder m)
    {
        m.AddColumn<Guid>("CentralReviewerId","StockTransfers",type:"uuid",nullable:true);
        m.AddColumn<Guid>("FinanceReviewerId","StockTransfers",type:"uuid",nullable:true);
        m.AddColumn<Guid>("FinalLocationId","StockTransfers",type:"uuid",nullable:true);
        m.AddColumn<Guid>("ParentTransferId","StockTransfers",type:"uuid",nullable:true);
        m.AddColumn<decimal>("MinimumUsd","StockTransferLines",type:"numeric(24,12)",nullable:true, precision:24, scale:12);
        m.AddColumn<decimal>("SuggestedUsd","StockTransferLines",type:"numeric(24,12)",nullable:true, precision:24, scale:12);
        m.AddColumn<int>("ReviewedPriceRevision","StockTransferLines",type:"integer",nullable:true);
        m.AddColumn<decimal>("SuggestedUsd","BranchProductPrices",type:"numeric(24,12)",nullable:true, precision:24, scale:12);
        m.CreateIndex("IX_StockTransfers_ParentTransferId","StockTransfers","ParentTransferId",unique:true);
        m.DropCheckConstraint("CK_BranchProductPrices_BaselineRevision","BranchProductPrices"); m.AddCheckConstraint("CK_BranchProductPrices_BaselineRevision","BranchProductPrices","\"BaselineRevision\" >= 0 AND \"BaselineRevision\" <= \"Revision\" AND ((\"BaselineUnitPrice\" IS NULL AND \"BaselineUsd\" IS NULL AND \"BaselineRevision\" = 0) OR ((\"BaselineUnitPrice\" IS NOT NULL OR \"BaselineUsd\" IS NOT NULL) AND \"BaselineRevision\" > 0))");
        m.DropCheckConstraint("CK_BranchProductPrices_HasPrice","BranchProductPrices"); m.AddCheckConstraint("CK_BranchProductPrices_HasPrice","BranchProductPrices","\"BaselineUnitPrice\" IS NOT NULL OR \"MinimumSellingPrice\" IS NOT NULL OR \"BaselineUsd\" IS NOT NULL");
        m.DropCheckConstraint("CK_BranchPriceHistory_HasNewPrice","BranchProductPriceHistory"); m.AddCheckConstraint("CK_BranchPriceHistory_HasNewPrice","BranchProductPriceHistory","\"NewBaselineUnitPrice\" IS NOT NULL OR \"NewMinimumSellingPrice\" IS NOT NULL OR \"BaselineUsd\" IS NOT NULL");
    }
    protected override void Down(MigrationBuilder m)
    {
        m.DropIndex("IX_StockTransfers_ParentTransferId","StockTransfers");
        m.DropCheckConstraint("CK_BranchProductPrices_BaselineRevision","BranchProductPrices"); m.AddCheckConstraint("CK_BranchProductPrices_BaselineRevision","BranchProductPrices","\"BaselineRevision\" >= 0 AND \"BaselineRevision\" <= \"Revision\" AND ((\"BaselineUnitPrice\" IS NULL AND \"BaselineRevision\" = 0) OR (\"BaselineUnitPrice\" IS NOT NULL AND \"BaselineRevision\" > 0))");
        m.DropCheckConstraint("CK_BranchProductPrices_HasPrice","BranchProductPrices"); m.AddCheckConstraint("CK_BranchProductPrices_HasPrice","BranchProductPrices","\"BaselineUnitPrice\" IS NOT NULL OR \"MinimumSellingPrice\" IS NOT NULL");
        m.DropCheckConstraint("CK_BranchPriceHistory_HasNewPrice","BranchProductPriceHistory"); m.AddCheckConstraint("CK_BranchPriceHistory_HasNewPrice","BranchProductPriceHistory","\"NewBaselineUnitPrice\" IS NOT NULL OR \"NewMinimumSellingPrice\" IS NOT NULL");
        m.DropColumn("CentralReviewerId","StockTransfers");
        m.DropColumn("FinanceReviewerId","StockTransfers");
        m.DropColumn("FinalLocationId","StockTransfers");
        m.DropColumn("ParentTransferId","StockTransfers");
        m.DropColumn("MinimumUsd","StockTransferLines");
        m.DropColumn("SuggestedUsd","StockTransferLines");
        m.DropColumn("ReviewedPriceRevision","StockTransferLines");
        m.DropColumn("SuggestedUsd","BranchProductPrices");
    }
}
