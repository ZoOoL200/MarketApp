using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchaseCurrencySnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "RequiresCurrencySnapshot",
                table: "PurchaseInvoices",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "PurchaseCurrencySnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SdgPerUsd = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    ExchangeRateId = table.Column<Guid>(type: "uuid", nullable: true),
                    Source = table.Column<int>(type: "integer", nullable: false),
                    CapturedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ApprovedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ClientOperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseCurrencySnapshots", x => x.Id);
                    table.CheckConstraint("CK_PurchaseCurrency_Rate", "\"SdgPerUsd\" > 0 AND \"SdgPerUsd\" <= 1000000000");
                    table.CheckConstraint("CK_PurchaseCurrency_Source", "(\"Source\" = 1 AND \"ExchangeRateId\" IS NOT NULL) OR (\"Source\" = 2 AND \"ApprovedByUserId\" IS NOT NULL AND \"Reason\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_PurchaseCurrencySnapshots_ExchangeRates_ExchangeRateId",
                        column: x => x.ExchangeRateId,
                        principalTable: "ExchangeRates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseCurrencySnapshots_PurchaseInvoices_Id",
                        column: x => x.Id,
                        principalTable: "PurchaseInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseCurrencyLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PurchaseCurrencySnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    PurchaseInvoiceLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    UnitCostSdg = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    UnitCostUsd = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseCurrencyLines", x => x.Id);
                    table.CheckConstraint("CK_PurchaseCurrencyLine_Values", "\"Quantity\" > 0 AND \"UnitCostSdg\" >= 0 AND \"UnitCostUsd\" >= 0");
                    table.ForeignKey(
                        name: "FK_PurchaseCurrencyLines_PurchaseCurrencySnapshots_PurchaseCur~",
                        column: x => x.PurchaseCurrencySnapshotId,
                        principalTable: "PurchaseCurrencySnapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseCurrencyLines_PurchaseInvoiceLines_PurchaseInvoiceL~",
                        column: x => x.PurchaseInvoiceLineId,
                        principalTable: "PurchaseInvoiceLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseCurrencyLines_PurchaseCurrencySnapshotId",
                table: "PurchaseCurrencyLines",
                column: "PurchaseCurrencySnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseCurrencyLines_PurchaseInvoiceLineId",
                table: "PurchaseCurrencyLines",
                column: "PurchaseInvoiceLineId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseCurrencySnapshots_ClientOperationId",
                table: "PurchaseCurrencySnapshots",
                column: "ClientOperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseCurrencySnapshots_ExchangeRateId",
                table: "PurchaseCurrencySnapshots",
                column: "ExchangeRateId");
            migrationBuilder.Sql("CREATE TRIGGER purchase_currency_header_append_only BEFORE UPDATE OR DELETE OR TRUNCATE ON \"PurchaseCurrencySnapshots\" FOR EACH STATEMENT EXECUTE FUNCTION market_reject_audit_mutation();");
            migrationBuilder.Sql("CREATE TRIGGER purchase_currency_line_append_only BEFORE UPDATE OR DELETE OR TRUNCATE ON \"PurchaseCurrencyLines\" FOR EACH STATEMENT EXECUTE FUNCTION market_reject_audit_mutation();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT 1 FROM \"PurchaseInvoices\" WHERE \"RequiresCurrencySnapshot\") OR EXISTS (SELECT 1 FROM \"PurchaseCurrencySnapshots\") THEN RAISE EXCEPTION 'Purchase currency is in use. Restore a verified backup or use a planned forward migration.'; END IF; END $$;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS purchase_currency_line_append_only ON \"PurchaseCurrencyLines\";");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS purchase_currency_header_append_only ON \"PurchaseCurrencySnapshots\";");
            migrationBuilder.DropTable(
                name: "PurchaseCurrencyLines");

            migrationBuilder.DropTable(
                name: "PurchaseCurrencySnapshots");

            migrationBuilder.DropColumn(
                name: "RequiresCurrencySnapshot",
                table: "PurchaseInvoices");
        }
    }
}
