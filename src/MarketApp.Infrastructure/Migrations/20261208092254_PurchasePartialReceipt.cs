using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PurchasePartialReceipt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_StockMovements_PurchaseInvoiceLine",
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

            migrationBuilder.AddColumn<string>(
                name: "ShortageCloseReason",
                table: "PurchaseInvoices",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ShortageClosedAtUtc",
                table: "PurchaseInvoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ShortageClosedByUserId",
                table: "PurchaseInvoices",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ReceivedQuantity",
                table: "PurchaseInvoiceLines",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ShortageClosedQuantity",
                table: "PurchaseInvoiceLines",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            // Invoices received before partial receipts existed were received in full.
            migrationBuilder.Sql("""UPDATE "PurchaseInvoiceLines" l SET "ReceivedQuantity" = l."Quantity" FROM "PurchaseInvoices" i WHERE i."Id" = l."PurchaseInvoiceId" AND i."Status" = 3;""");

            migrationBuilder.CreateTable(
                name: "PurchaseReceipts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientReceiptId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PurchaseInvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReceivedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseReceipts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PurchaseReceipts_AspNetUsers_ReceivedByUserId",
                        column: x => x.ReceivedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseReceipts_PurchaseInvoices_PurchaseInvoiceId",
                        column: x => x.PurchaseInvoiceId,
                        principalTable: "PurchaseInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseReceiptLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PurchaseReceiptId = table.Column<Guid>(type: "uuid", nullable: false),
                    PurchaseInvoiceLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseReceiptLines", x => x.Id);
                    table.CheckConstraint("CK_PurchaseReceiptLines_Quantity", "\"Quantity\" > 0");
                    table.ForeignKey(
                        name: "FK_PurchaseReceiptLines_PurchaseInvoiceLines_PurchaseInvoiceLi~",
                        column: x => x.PurchaseInvoiceLineId,
                        principalTable: "PurchaseInvoiceLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseReceiptLines_PurchaseReceipts_PurchaseReceiptId",
                        column: x => x.PurchaseReceiptId,
                        principalTable: "PurchaseReceipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_PurchaseInvoiceLine",
                table: "StockMovements",
                column: "PurchaseInvoiceLineId",
                filter: "\"PurchaseInvoiceLineId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseInvoices_ShortageClosedByUserId",
                table: "PurchaseInvoices",
                column: "ShortageClosedByUserId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoices_PostedAt",
                table: "PurchaseInvoices",
                sql: "(\"Status\" = 1 AND \"PostedAtUtc\" IS NULL) OR (\"Status\" IN (2, 3, 4) AND \"PostedAtUtc\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoices_ReceivedAt",
                table: "PurchaseInvoices",
                sql: "(\"Status\" IN (1, 2) AND \"ReceivedAtUtc\" IS NULL AND \"ReceivedByUserId\" IS NULL) OR (\"Status\" IN (3, 4) AND \"ReceivedAtUtc\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoices_ShortageClosed",
                table: "PurchaseInvoices",
                sql: "(\"ShortageClosedAtUtc\" IS NULL AND \"ShortageClosedByUserId\" IS NULL AND \"ShortageCloseReason\" IS NULL) OR (\"Status\" = 3 AND \"ShortageClosedAtUtc\" IS NOT NULL AND \"ShortageClosedByUserId\" IS NOT NULL AND \"ShortageCloseReason\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoices_Status",
                table: "PurchaseInvoices",
                sql: "\"Status\" IN (1, 2, 3, 4)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoiceLines_Received",
                table: "PurchaseInvoiceLines",
                sql: "\"ReceivedQuantity\" >= 0 AND \"ShortageClosedQuantity\" >= 0 AND \"ReceivedQuantity\" + \"ShortageClosedQuantity\" <= \"Quantity\"");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseReceiptLines_PurchaseInvoiceLineId",
                table: "PurchaseReceiptLines",
                column: "PurchaseInvoiceLineId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseReceiptLines_PurchaseReceiptId_PurchaseInvoiceLineId",
                table: "PurchaseReceiptLines",
                columns: new[] { "PurchaseReceiptId", "PurchaseInvoiceLineId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseReceipts_ClientReceiptId",
                table: "PurchaseReceipts",
                column: "ClientReceiptId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseReceipts_PurchaseInvoiceId_ReceivedAtUtc",
                table: "PurchaseReceipts",
                columns: new[] { "PurchaseInvoiceId", "ReceivedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseReceipts_ReceivedByUserId",
                table: "PurchaseReceipts",
                column: "ReceivedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_PurchaseInvoices_AspNetUsers_ShortageClosedByUserId",
                table: "PurchaseInvoices",
                column: "ShortageClosedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PurchaseInvoices_AspNetUsers_ShortageClosedByUserId",
                table: "PurchaseInvoices");

            migrationBuilder.DropTable(
                name: "PurchaseReceiptLines");

            migrationBuilder.DropTable(
                name: "PurchaseReceipts");

            migrationBuilder.DropIndex(
                name: "IX_StockMovements_PurchaseInvoiceLine",
                table: "StockMovements");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseInvoices_ShortageClosedByUserId",
                table: "PurchaseInvoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoices_PostedAt",
                table: "PurchaseInvoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoices_ReceivedAt",
                table: "PurchaseInvoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoices_ShortageClosed",
                table: "PurchaseInvoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoices_Status",
                table: "PurchaseInvoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoiceLines_Received",
                table: "PurchaseInvoiceLines");

            migrationBuilder.DropColumn(
                name: "ShortageCloseReason",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "ShortageClosedAtUtc",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "ShortageClosedByUserId",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "ReceivedQuantity",
                table: "PurchaseInvoiceLines");

            migrationBuilder.DropColumn(
                name: "ShortageClosedQuantity",
                table: "PurchaseInvoiceLines");

            migrationBuilder.CreateIndex(
                name: "UX_StockMovements_PurchaseInvoiceLine",
                table: "StockMovements",
                column: "PurchaseInvoiceLineId",
                unique: true,
                filter: "\"PurchaseInvoiceLineId\" IS NOT NULL");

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
    }
}
