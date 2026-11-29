using Microsoft.EntityFrameworkCore.Migrations;
#nullable disable
namespace MarketApp.Infrastructure.Migrations;

public partial class PurchaseFinanceReview : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<decimal>("UnitCost","PurchaseInvoiceLines",type:"numeric(18,4)",precision:18,scale:4,nullable:true,oldClrType:typeof(decimal),oldType:"numeric(18,4)",oldPrecision:18,oldScale:4);
        migrationBuilder.AddColumn<bool>("FinanceApproved","PurchaseInvoices",type:"boolean",nullable:true);
        migrationBuilder.AddColumn<string>("FinanceReviewReason","PurchaseInvoices",type:"character varying(1000)",maxLength:1000,nullable:true);
        migrationBuilder.AddColumn<DateTime>("FinanceReviewedAtUtc","PurchaseInvoices",type:"timestamp with time zone",nullable:true);
        migrationBuilder.AddColumn<Guid>("FinanceReviewerId","PurchaseInvoices",type:"uuid",nullable:true);
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Refuse to discard an unknown cost by converting it into a zero-valued purchase.
        migrationBuilder.Sql("""ALTER TABLE "PurchaseInvoiceLines" ALTER COLUMN "UnitCost" SET NOT NULL""");
        migrationBuilder.DropColumn("FinanceApproved","PurchaseInvoices");
        migrationBuilder.DropColumn("FinanceReviewReason","PurchaseInvoices");
        migrationBuilder.DropColumn("FinanceReviewedAtUtc","PurchaseInvoices");
        migrationBuilder.DropColumn("FinanceReviewerId","PurchaseInvoices");
    }
}
