using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UsdInventoryCost : Migration
    {
        /// <inheritdoc />
        // Batch 1 (BR-FIN-01/02, BR-PUR-10): inventory cost moves from SDG to USD. Ahmed confirmed there is
        // no real operating data, so legacy SDG purchase values are dropped, not converted (fresh DB at first deploy).
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PurchaseCurrencyLines");

            migrationBuilder.DropTable(
                name: "PurchaseCurrencySnapshots");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TransferCost_Nonnegative",
                table: "StockTransferLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockCostHistory_Values",
                table: "StockCostHistories");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BalanceCost_Nonnegative",
                table: "StockBalances");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SaleCost_Nonnegative",
                table: "SalesInvoiceLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoiceLines_UnitCost",
                table: "PurchaseInvoiceLines");

            migrationBuilder.DropColumn(
                name: "RequiresCurrencySnapshot",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "EnteredUsd",
                table: "PurchaseInvoiceLines");

            migrationBuilder.DropColumn(
                name: "UnitCost",
                table: "PurchaseInvoiceLines");

            migrationBuilder.RenameColumn(
                name: "PurchaseUnitCostSnapshot",
                table: "StockTransferLines",
                newName: "UnitCostUsdSnapshot");

            migrationBuilder.RenameColumn(
                name: "AveragePurchaseUnitCost",
                table: "StockCostHistories",
                newName: "AverageUnitCostUsd");

            migrationBuilder.RenameColumn(
                name: "AveragePurchaseUnitCost",
                table: "StockBalances",
                newName: "AverageUnitCostUsd");

            migrationBuilder.RenameColumn(
                name: "PurchaseUnitCostSnapshot",
                table: "SalesInvoiceLines",
                newName: "UnitCostUsdSnapshot");

            migrationBuilder.AddColumn<int>(
                name: "Currency",
                table: "PurchaseInvoices",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<decimal>(
                name: "CurrencyPerUsd",
                table: "PurchaseInvoices",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitCostUsd",
                table: "PurchaseInvoiceLines",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitPrice",
                table: "PurchaseInvoiceLines",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "AmountUsd",
                table: "BranchRequests",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SdgPerUsd",
                table: "BranchRequests",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_TransferCost_Nonnegative",
                table: "StockTransferLines",
                sql: "\"UnitCostUsdSnapshot\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockCostHistory_Values",
                table: "StockCostHistories",
                sql: "\"AverageUnitCostUsd\" >= 0 AND \"QuantityAtChange\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BalanceCost_Nonnegative",
                table: "StockBalances",
                sql: "\"AverageUnitCostUsd\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SaleCost_Nonnegative",
                table: "SalesInvoiceLines",
                sql: "\"UnitCostUsdSnapshot\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoices_Currency",
                table: "PurchaseInvoices",
                sql: "(\"Currency\" = 1 AND \"CurrencyPerUsd\" = 1) OR (\"Currency\" IN (2, 3) AND \"CurrencyPerUsd\" > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoiceLines_UnitPrice",
                table: "PurchaseInvoiceLines",
                sql: "\"UnitPrice\" >= 0 AND \"UnitCostUsd\" >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TransferCost_Nonnegative",
                table: "StockTransferLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockCostHistory_Values",
                table: "StockCostHistories");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BalanceCost_Nonnegative",
                table: "StockBalances");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SaleCost_Nonnegative",
                table: "SalesInvoiceLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoices_Currency",
                table: "PurchaseInvoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PurchaseInvoiceLines_UnitPrice",
                table: "PurchaseInvoiceLines");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "CurrencyPerUsd",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "UnitCostUsd",
                table: "PurchaseInvoiceLines");

            migrationBuilder.DropColumn(
                name: "UnitPrice",
                table: "PurchaseInvoiceLines");

            migrationBuilder.DropColumn(
                name: "AmountUsd",
                table: "BranchRequests");

            migrationBuilder.DropColumn(
                name: "SdgPerUsd",
                table: "BranchRequests");

            migrationBuilder.RenameColumn(
                name: "UnitCostUsdSnapshot",
                table: "StockTransferLines",
                newName: "PurchaseUnitCostSnapshot");

            migrationBuilder.RenameColumn(
                name: "AverageUnitCostUsd",
                table: "StockCostHistories",
                newName: "AveragePurchaseUnitCost");

            migrationBuilder.RenameColumn(
                name: "AverageUnitCostUsd",
                table: "StockBalances",
                newName: "AveragePurchaseUnitCost");

            migrationBuilder.RenameColumn(
                name: "UnitCostUsdSnapshot",
                table: "SalesInvoiceLines",
                newName: "PurchaseUnitCostSnapshot");

            migrationBuilder.AddColumn<bool>(
                name: "RequiresCurrencySnapshot",
                table: "PurchaseInvoices",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "EnteredUsd",
                table: "PurchaseInvoiceLines",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitCost",
                table: "PurchaseInvoiceLines",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PurchaseCurrencySnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CapturedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ClientOperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExchangeRateId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    SdgPerUsd = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    Source = table.Column<int>(type: "integer", nullable: false)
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

            migrationBuilder.AddCheckConstraint(
                name: "CK_TransferCost_Nonnegative",
                table: "StockTransferLines",
                sql: "\"PurchaseUnitCostSnapshot\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockCostHistory_Values",
                table: "StockCostHistories",
                sql: "\"AveragePurchaseUnitCost\" >= 0 AND \"QuantityAtChange\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BalanceCost_Nonnegative",
                table: "StockBalances",
                sql: "\"AveragePurchaseUnitCost\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SaleCost_Nonnegative",
                table: "SalesInvoiceLines",
                sql: "\"PurchaseUnitCostSnapshot\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PurchaseInvoiceLines_UnitCost",
                table: "PurchaseInvoiceLines",
                sql: "\"UnitCost\" >= 0");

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
        }
    }
}
