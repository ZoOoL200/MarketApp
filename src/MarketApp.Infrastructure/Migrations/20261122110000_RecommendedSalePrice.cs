using Microsoft.EntityFrameworkCore.Migrations;
#nullable disable
namespace MarketApp.Infrastructure.Migrations;

public partial class RecommendedSalePrice : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>("LegacyBelowBaseline", "SalesInvoiceLines", type: "boolean", nullable: false, defaultValue: false);
        migrationBuilder.Sql("""UPDATE "SalesInvoiceLines" SET "LegacyBelowBaseline" = TRUE WHERE "SellingUnitPrice" < "BaselineUnitPriceSnapshot";""");
        migrationBuilder.DropCheckConstraint("CK_SalesLines_Price", "SalesInvoiceLines");
        migrationBuilder.AddCheckConstraint("CK_SalesLines_Price", "SalesInvoiceLines",
            "\"BaselineUnitPriceSnapshot\" >= 0 AND \"MinimumSellingPriceSnapshot\" >= 0 AND \"SellingUnitPrice\" >= CASE WHEN \"LegacyBelowBaseline\" THEN \"MinimumSellingPriceSnapshot\" ELSE \"BaselineUnitPriceSnapshot\" END");
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // PostgreSQL rejects this transactional downgrade if it would invalidate a discounted sale.
        migrationBuilder.DropCheckConstraint("CK_SalesLines_Price", "SalesInvoiceLines");
        migrationBuilder.AddCheckConstraint("CK_SalesLines_Price", "SalesInvoiceLines",
            "\"BaselineUnitPriceSnapshot\" >= 0 AND \"MinimumSellingPriceSnapshot\" >= 0 AND \"SellingUnitPrice\" >= \"MinimumSellingPriceSnapshot\"");
        migrationBuilder.DropColumn("LegacyBelowBaseline", "SalesInvoiceLines");
    }
}
