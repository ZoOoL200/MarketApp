using Microsoft.EntityFrameworkCore.Migrations;

namespace MarketApp.Infrastructure.Migrations;

public partial class DailySaleReceiptNumbers : Migration
{
    protected override void Up(MigrationBuilder migration)
    {
        migration.AlterColumn<string>("Number", "SalesInvoices", type: "character varying(64)", maxLength: 64,
            nullable: false, oldClrType: typeof(string), oldType: "character varying(40)", oldMaxLength: 40);
        migration.AddColumn<string>("ReceiptBranchCode", "SalesInvoices", type: "character varying(32)", maxLength: 32, nullable: true);
        migration.AddColumn<DateOnly>("ReceiptDay", "SalesInvoices", type: "date", nullable: true);
        migration.AddColumn<long>("ReceiptSequence", "SalesInvoices", type: "bigint", nullable: true);
        migration.AddColumn<string>("OfflineReference", "SalesInvoices", type: "character varying(40)", maxLength: 40, nullable: true);
        migration.Sql("""
            UPDATE "SalesInvoices"
               SET "OfflineReference" = right("Notes", 21)
             WHERE "IsOffline"
               AND "Notes" ~ '^مرجع الإيصال المؤقت L-[0-9]{6}-[0-9A-F]{12}$'
               AND right("Notes", 12) = upper(left(replace("ClientSaleId"::text, '-', ''), 12));
            """);
        migration.CreateIndex("UX_Sale_Branch_Day_Sequence", "SalesInvoices",
            new[] { "BranchId", "ReceiptDay", "ReceiptSequence" }, unique: true);
        migration.CreateIndex("UX_Sale_Code_Day_Sequence", "SalesInvoices",
            new[] { "ReceiptBranchCode", "ReceiptDay", "ReceiptSequence" }, unique: true);
        migration.CreateIndex("IX_Sale_OfflineReference", "SalesInvoices", new[] { "BranchId", "OfflineReference" });
    }

    protected override void Down(MigrationBuilder migration)
    {
        migration.Sql("""
            DO $$ BEGIN
              IF EXISTS (SELECT 1 FROM "SalesInvoices" WHERE "ReceiptSequence" IS NOT NULL) THEN
                RAISE EXCEPTION 'Numbered sales exist. Downgrade would discard their daily sequences.';
              END IF;
            END $$;
            """);
        migration.DropIndex("IX_Sale_OfflineReference", "SalesInvoices");
        migration.DropIndex("UX_Sale_Code_Day_Sequence", "SalesInvoices");
        migration.DropIndex("UX_Sale_Branch_Day_Sequence", "SalesInvoices");
        migration.DropColumn("ReceiptSequence", "SalesInvoices");
        migration.DropColumn("ReceiptBranchCode", "SalesInvoices");
        migration.DropColumn("ReceiptDay", "SalesInvoices");
        migration.DropColumn("OfflineReference", "SalesInvoices");
        migration.AlterColumn<string>("Number", "SalesInvoices", type: "character varying(40)", maxLength: 40,
            nullable: false, oldClrType: typeof(string), oldType: "character varying(64)", oldMaxLength: 64);
    }
}
