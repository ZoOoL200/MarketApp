using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddUsdProductPricing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_BranchPriceHistory_Source",
                table: "BranchProductPriceHistory");

            migrationBuilder.AddColumn<decimal>(
                name: "BaselineUsd",
                table: "StockTransferLines",
                type: "numeric(28,12)",
                precision: 28,
                scale: 12,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ExchangeRateId",
                table: "StockTransferLines",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BaselineUsdSnapshot",
                table: "SalesInvoiceLines",
                type: "numeric(28,12)",
                precision: 28,
                scale: 12,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ExchangeRateIdSnapshot",
                table: "SalesInvoiceLines",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MinimumSellingUsdSnapshot",
                table: "SalesInvoiceLines",
                type: "numeric(28,12)",
                precision: 28,
                scale: 12,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SdgPerUsdSnapshot",
                table: "SalesInvoiceLines",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BaselineUsd",
                table: "BranchProductPrices",
                type: "numeric(28,12)",
                precision: 28,
                scale: 12,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ExchangeRateId",
                table: "BranchProductPrices",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MinimumSellingUsd",
                table: "BranchProductPrices",
                type: "numeric(28,12)",
                precision: 28,
                scale: 12,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SdgPerUsd",
                table: "BranchProductPrices",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BaselineUsd",
                table: "BranchProductPriceHistory",
                type: "numeric(28,12)",
                precision: 28,
                scale: 12,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ExchangeRateId",
                table: "BranchProductPriceHistory",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MinimumSellingUsd",
                table: "BranchProductPriceHistory",
                type: "numeric(28,12)",
                precision: 28,
                scale: 12,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SdgPerUsd",
                table: "BranchProductPriceHistory",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "UsdPricingActivations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    ClientOperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PreviewHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ExchangeRateId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConvertedPrices = table.Column<int>(type: "integer", nullable: false),
                    ActivatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActivatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UsdPricingActivations", x => x.Id);
                    table.CheckConstraint("CK_UsdActivation_Singleton", "\"Id\" = 1");
                    table.ForeignKey(
                        name: "FK_UsdPricingActivations_ExchangeRates_ExchangeRateId",
                        column: x => x.ExchangeRateId,
                        principalTable: "ExchangeRates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StockTransferLines_ExchangeRateId",
                table: "StockTransferLines",
                column: "ExchangeRateId");

            migrationBuilder.CreateIndex(
                name: "IX_SalesInvoiceLines_ExchangeRateIdSnapshot",
                table: "SalesInvoiceLines",
                column: "ExchangeRateIdSnapshot");

            migrationBuilder.CreateIndex(
                name: "IX_BranchProductPrices_ExchangeRateId",
                table: "BranchProductPrices",
                column: "ExchangeRateId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_UsdPrice_Values",
                table: "BranchProductPrices",
                sql: "(\"BaselineUsd\" IS NULL OR \"BaselineUsd\" >= 0) AND (\"MinimumSellingUsd\" IS NULL OR \"MinimumSellingUsd\" >= 0) AND (\"BaselineUsd\" IS NULL OR \"MinimumSellingUsd\" IS NULL OR \"MinimumSellingUsd\" >= \"BaselineUsd\") AND (\"ExchangeRateId\" IS NULL OR \"SdgPerUsd\" > 0)");

            migrationBuilder.CreateIndex(
                name: "IX_BranchProductPriceHistory_ExchangeRateId",
                table: "BranchProductPriceHistory",
                column: "ExchangeRateId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BranchPriceHistory_Source",
                table: "BranchProductPriceHistory",
                sql: "(\"ChangeType\" IN (1, 2, 4, 5, 6) AND \"StockTransferLineId\" IS NULL) OR (\"ChangeType\" = 3 AND \"StockTransferLineId\" IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_UsdPricingActivations_ClientOperationId",
                table: "UsdPricingActivations",
                column: "ClientOperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UsdPricingActivations_ExchangeRateId",
                table: "UsdPricingActivations",
                column: "ExchangeRateId");

            migrationBuilder.AddForeignKey(
                name: "FK_BranchProductPriceHistory_ExchangeRates_ExchangeRateId",
                table: "BranchProductPriceHistory",
                column: "ExchangeRateId",
                principalTable: "ExchangeRates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_BranchProductPrices_ExchangeRates_ExchangeRateId",
                table: "BranchProductPrices",
                column: "ExchangeRateId",
                principalTable: "ExchangeRates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SalesInvoiceLines_ExchangeRates_ExchangeRateIdSnapshot",
                table: "SalesInvoiceLines",
                column: "ExchangeRateIdSnapshot",
                principalTable: "ExchangeRates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_StockTransferLines_ExchangeRates_ExchangeRateId",
                table: "StockTransferLines",
                column: "ExchangeRateId",
                principalTable: "ExchangeRates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.Sql("CREATE TRIGGER usd_pricing_activation_append_only BEFORE UPDATE OR DELETE OR TRUNCATE ON \"UsdPricingActivations\" FOR EACH STATEMENT EXECUTE FUNCTION market_reject_audit_mutation();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT 1 FROM \"UsdPricingActivations\") THEN RAISE EXCEPTION 'USD pricing was activated. Restore a verified backup or use a planned forward migration; automatic downgrade would lose pricing evidence.'; END IF; END $$;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS usd_pricing_activation_append_only ON \"UsdPricingActivations\";");
            migrationBuilder.DropForeignKey(
                name: "FK_BranchProductPriceHistory_ExchangeRates_ExchangeRateId",
                table: "BranchProductPriceHistory");

            migrationBuilder.DropForeignKey(
                name: "FK_BranchProductPrices_ExchangeRates_ExchangeRateId",
                table: "BranchProductPrices");

            migrationBuilder.DropForeignKey(
                name: "FK_SalesInvoiceLines_ExchangeRates_ExchangeRateIdSnapshot",
                table: "SalesInvoiceLines");

            migrationBuilder.DropForeignKey(
                name: "FK_StockTransferLines_ExchangeRates_ExchangeRateId",
                table: "StockTransferLines");

            migrationBuilder.DropTable(
                name: "UsdPricingActivations");

            migrationBuilder.DropIndex(
                name: "IX_StockTransferLines_ExchangeRateId",
                table: "StockTransferLines");

            migrationBuilder.DropIndex(
                name: "IX_SalesInvoiceLines_ExchangeRateIdSnapshot",
                table: "SalesInvoiceLines");

            migrationBuilder.DropIndex(
                name: "IX_BranchProductPrices_ExchangeRateId",
                table: "BranchProductPrices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_UsdPrice_Values",
                table: "BranchProductPrices");

            migrationBuilder.DropIndex(
                name: "IX_BranchProductPriceHistory_ExchangeRateId",
                table: "BranchProductPriceHistory");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BranchPriceHistory_Source",
                table: "BranchProductPriceHistory");

            migrationBuilder.DropColumn(
                name: "BaselineUsd",
                table: "StockTransferLines");

            migrationBuilder.DropColumn(
                name: "ExchangeRateId",
                table: "StockTransferLines");

            migrationBuilder.DropColumn(
                name: "BaselineUsdSnapshot",
                table: "SalesInvoiceLines");

            migrationBuilder.DropColumn(
                name: "ExchangeRateIdSnapshot",
                table: "SalesInvoiceLines");

            migrationBuilder.DropColumn(
                name: "MinimumSellingUsdSnapshot",
                table: "SalesInvoiceLines");

            migrationBuilder.DropColumn(
                name: "SdgPerUsdSnapshot",
                table: "SalesInvoiceLines");

            migrationBuilder.DropColumn(
                name: "BaselineUsd",
                table: "BranchProductPrices");

            migrationBuilder.DropColumn(
                name: "ExchangeRateId",
                table: "BranchProductPrices");

            migrationBuilder.DropColumn(
                name: "MinimumSellingUsd",
                table: "BranchProductPrices");

            migrationBuilder.DropColumn(
                name: "SdgPerUsd",
                table: "BranchProductPrices");

            migrationBuilder.DropColumn(
                name: "BaselineUsd",
                table: "BranchProductPriceHistory");

            migrationBuilder.DropColumn(
                name: "ExchangeRateId",
                table: "BranchProductPriceHistory");

            migrationBuilder.DropColumn(
                name: "MinimumSellingUsd",
                table: "BranchProductPriceHistory");

            migrationBuilder.DropColumn(
                name: "SdgPerUsd",
                table: "BranchProductPriceHistory");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BranchPriceHistory_Source",
                table: "BranchProductPriceHistory",
                sql: "(\"ChangeType\" IN (1, 2) AND \"StockTransferLineId\" IS NULL) OR (\"ChangeType\" = 3 AND \"StockTransferLineId\" IS NOT NULL)");
        }
    }
}
