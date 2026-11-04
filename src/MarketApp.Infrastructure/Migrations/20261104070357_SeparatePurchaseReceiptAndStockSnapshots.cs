using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SeparatePurchaseReceiptAndStockSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoices_PostedAt",
                table: "PurchaseInvoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoices_Status",
                table: "PurchaseInvoices");

            migrationBuilder.AddColumn<decimal>(
                name: "QuantityAfter",
                table: "StockMovements",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "QuantityBefore",
                table: "StockMovements",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReceivedAtUtc",
                table: "PurchaseInvoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReceivedByUserId",
                table: "PurchaseInvoices",
                type: "uuid",
                nullable: true);

            // Old Posted invoices already credited stock; do not credit again or invent an actor.
            migrationBuilder.Sql("UPDATE \"PurchaseInvoices\" SET \"Status\" = 3, \"ReceivedAtUtc\" = \"PostedAtUtc\" WHERE \"Status\" = 2;");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockMovements_BalanceSnapshot",
                table: "StockMovements",
                sql: "(\"QuantityBefore\" IS NULL AND \"QuantityAfter\" IS NULL) OR (\"QuantityBefore\" IS NOT NULL AND \"QuantityAfter\" IS NOT NULL AND \"QuantityBefore\" >= 0 AND \"QuantityAfter\" >= 0 AND \"QuantityAfter\" = \"QuantityBefore\" + \"QuantityChange\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoices_PostedAt",
                table: "PurchaseInvoices",
                sql: "(\"Status\" = 1 AND \"PostedAtUtc\" IS NULL) OR (\"Status\" IN (2, 3) AND \"PostedAtUtc\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoices_ReceivedAt",
                table: "PurchaseInvoices",
                sql: "(\"Status\" IN (1, 2) AND \"ReceivedAtUtc\" IS NULL AND \"ReceivedByUserId\" IS NULL) OR (\"Status\" = 3 AND \"ReceivedAtUtc\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoices_Status",
                table: "PurchaseInvoices",
                sql: "\"Status\" IN (1, 2, 3)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT 1 FROM \"PurchaseInvoices\" WHERE \"Status\" = 2) THEN RAISE EXCEPTION 'Cannot downgrade while purchases await receipt. Restore a consistent backup instead.'; END IF; END $$;");
            migrationBuilder.DropCheckConstraint(
                name: "CK_StockMovements_BalanceSnapshot",
                table: "StockMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoices_PostedAt",
                table: "PurchaseInvoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoices_ReceivedAt",
                table: "PurchaseInvoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoices_Status",
                table: "PurchaseInvoices");

            migrationBuilder.Sql("UPDATE \"PurchaseInvoices\" SET \"Status\" = 2 WHERE \"Status\" = 3;");
            migrationBuilder.DropColumn(
                name: "QuantityAfter",
                table: "StockMovements");

            migrationBuilder.DropColumn(
                name: "QuantityBefore",
                table: "StockMovements");

            migrationBuilder.DropColumn(
                name: "ReceivedAtUtc",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "ReceivedByUserId",
                table: "PurchaseInvoices");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoices_PostedAt",
                table: "PurchaseInvoices",
                sql: "(\"Status\" = 1 AND \"PostedAtUtc\" IS NULL) OR (\"Status\" = 2 AND \"PostedAtUtc\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoices_Status",
                table: "PurchaseInvoices",
                sql: "\"Status\" IN (1, 2)");
        }
    }
}
