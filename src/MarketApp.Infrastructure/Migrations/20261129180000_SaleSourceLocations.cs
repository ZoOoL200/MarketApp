using Microsoft.EntityFrameworkCore.Migrations;

namespace MarketApp.Infrastructure.Migrations;

public partial class SaleSourceLocations : Migration
{
    protected override void Up(MigrationBuilder migration)
    {
        migration.AddColumn<Guid>("SourceLocationId", "SalesInvoiceLines", type: "uuid", nullable: true);
        migration.AddColumn<string>("SourceLocationName", "SalesInvoiceLines", type: "character varying(100)", maxLength: 100, nullable: true);
        migration.Sql("""
            UPDATE "SalesInvoiceLines" AS line
            SET "SourceLocationId" = sale."InventoryLocationId", "SourceLocationName" = location."Name"
            FROM "SalesInvoices" AS sale
            JOIN "InventoryLocations" AS location ON location."Id" = sale."InventoryLocationId"
            WHERE sale."Id" = line."SalesInvoiceId";
            ALTER TABLE "SalesInvoiceLines" ALTER COLUMN "SourceLocationId" SET NOT NULL;
            ALTER TABLE "SalesInvoiceLines" ALTER COLUMN "SourceLocationName" SET NOT NULL;
            """);
        migration.DropIndex("IX_SalesInvoiceLines_SalesInvoiceId_ProductId", "SalesInvoiceLines");
        migration.CreateIndex("UX_SalesLines_Product_Source", "SalesInvoiceLines",
            new[] { "SalesInvoiceId", "ProductId", "SourceLocationId" }, unique: true);
        migration.CreateIndex("IX_SalesInvoiceLines_SourceLocationId", "SalesInvoiceLines", "SourceLocationId");
        migration.AddForeignKey("FK_SalesInvoiceLines_InventoryLocations_SourceLocationId", "SalesInvoiceLines",
            "SourceLocationId", "InventoryLocations", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migration)
    {
        migration.Sql("""
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM "SalesInvoiceLines" l JOIN "SalesInvoices" s ON s."Id" = l."SalesInvoiceId"
                           WHERE l."SourceLocationId" <> s."InventoryLocationId") THEN
                    RAISE EXCEPTION 'A sale uses an alternate source. Downgrade would lose its return location.';
                END IF;
            END $$;
            """);
        migration.DropForeignKey("FK_SalesInvoiceLines_InventoryLocations_SourceLocationId", "SalesInvoiceLines");
        migration.DropIndex("UX_SalesLines_Product_Source", "SalesInvoiceLines");
        migration.DropIndex("IX_SalesInvoiceLines_SourceLocationId", "SalesInvoiceLines");
        migration.DropColumn("SourceLocationId", "SalesInvoiceLines");
        migration.DropColumn("SourceLocationName", "SalesInvoiceLines");
        migration.CreateIndex("IX_SalesInvoiceLines_SalesInvoiceId_ProductId", "SalesInvoiceLines",
            new[] { "SalesInvoiceId", "ProductId" }, unique: true);
    }
}
