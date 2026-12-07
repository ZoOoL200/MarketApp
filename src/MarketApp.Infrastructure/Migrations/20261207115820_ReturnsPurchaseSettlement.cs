using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ReturnsPurchaseSettlement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ManagerLedger_Kind",
                table: "ManagerLedgerEntries");

            migrationBuilder.AddColumn<Guid>(
                name: "DefectiveLedgerEntryId",
                table: "SalesReturns",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PurchaseCorrections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ClientCorrectionId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PurchaseInvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    TotalChange = table.Column<decimal>(type: "numeric(24,8)", precision: 24, scale: 8, nullable: false),
                    OwnerAdjustmentUsd = table.Column<decimal>(type: "numeric(24,8)", precision: 24, scale: 8, nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseCorrections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PurchaseCorrections_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseCorrections_PurchaseInvoices_PurchaseInvoiceId",
                        column: x => x.PurchaseInvoiceId,
                        principalTable: "PurchaseInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SupplierPayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientPaymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: false),
                    Currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Reference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    VoidedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    VoidedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    VoidReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupplierPayments", x => x.Id);
                    table.CheckConstraint("CK_SupplierPayment_Amount", "\"Amount\" > 0");
                    table.CheckConstraint("CK_SupplierPayment_Void", "(\"VoidedAtUtc\" IS NULL AND \"VoidedByUserId\" IS NULL AND \"VoidReason\" IS NULL) OR\n(\"VoidedAtUtc\" IS NOT NULL AND \"VoidedByUserId\" IS NOT NULL AND \"VoidReason\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_SupplierPayments_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierPayments_AspNetUsers_VoidedByUserId",
                        column: x => x.VoidedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierPayments_PurchaseCurrencies_Currency",
                        column: x => x.Currency,
                        principalTable: "PurchaseCurrencies",
                        principalColumn: "Code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierPayments_Suppliers_SupplierId",
                        column: x => x.SupplierId,
                        principalTable: "Suppliers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseCorrectionLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PurchaseCorrectionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PurchaseInvoiceLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    OldUnitPrice = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    NewUnitPrice = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    OldUnitCostUsd = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    NewUnitCostUsd = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    QuantityStillInStock = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    StockValueChangeUsd = table.Column<decimal>(type: "numeric(24,8)", precision: 24, scale: 8, nullable: false),
                    OwnerAdjustmentUsd = table.Column<decimal>(type: "numeric(24,8)", precision: 24, scale: 8, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseCorrectionLines", x => x.Id);
                    table.CheckConstraint("CK_PurchaseCorrectionLine", "\"NewUnitPrice\" > 0 AND \"NewUnitCostUsd\" > 0 AND \"QuantityStillInStock\" >= 0 AND \"QuantityStillInStock\" <= \"Quantity\"");
                    table.ForeignKey(
                        name: "FK_PurchaseCorrectionLines_PurchaseCorrections_PurchaseCorrect~",
                        column: x => x.PurchaseCorrectionId,
                        principalTable: "PurchaseCorrections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseCorrectionLines_PurchaseInvoiceLines_PurchaseInvoic~",
                        column: x => x.PurchaseInvoiceLineId,
                        principalTable: "PurchaseInvoiceLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SalesReturns_DefectiveLedgerEntryId",
                table: "SalesReturns",
                column: "DefectiveLedgerEntryId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ManagerLedger_Kind",
                table: "ManagerLedgerEntries",
                sql: "(\"Kind\" = 'Settlement' AND \"ReversesEntryId\" IS NULL) OR (\"Kind\" IN ('Payment', 'Withdrawal', 'CashShortage', 'DefectiveReturn') AND \"ChangeSdg\" < 0 AND \"ReversesEntryId\" IS NULL) OR (\"Kind\" = 'Reversal' AND \"ChangeSdg\" > 0 AND \"ReversesEntryId\" IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseCorrectionLines_PurchaseCorrectionId_PurchaseInvoic~",
                table: "PurchaseCorrectionLines",
                columns: new[] { "PurchaseCorrectionId", "PurchaseInvoiceLineId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseCorrectionLines_PurchaseInvoiceLineId",
                table: "PurchaseCorrectionLines",
                column: "PurchaseInvoiceLineId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseCorrections_ClientCorrectionId",
                table: "PurchaseCorrections",
                column: "ClientCorrectionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseCorrections_CreatedAtUtc",
                table: "PurchaseCorrections",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseCorrections_CreatedByUserId",
                table: "PurchaseCorrections",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseCorrections_Number",
                table: "PurchaseCorrections",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseCorrections_PurchaseInvoiceId_CreatedAtUtc",
                table: "PurchaseCorrections",
                columns: new[] { "PurchaseInvoiceId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPayments_ClientPaymentId",
                table: "SupplierPayments",
                column: "ClientPaymentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPayments_CreatedByUserId",
                table: "SupplierPayments",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPayments_Currency",
                table: "SupplierPayments",
                column: "Currency");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPayments_SupplierId_PaidOn_Id",
                table: "SupplierPayments",
                columns: new[] { "SupplierId", "PaidOn", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPayments_VoidedByUserId",
                table: "SupplierPayments",
                column: "VoidedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_SalesReturns_ManagerLedgerEntries_DefectiveLedgerEntryId",
                table: "SalesReturns",
                column: "DefectiveLedgerEntryId",
                principalTable: "ManagerLedgerEntries",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SalesReturns_ManagerLedgerEntries_DefectiveLedgerEntryId",
                table: "SalesReturns");

            migrationBuilder.DropTable(
                name: "PurchaseCorrectionLines");

            migrationBuilder.DropTable(
                name: "SupplierPayments");

            migrationBuilder.DropTable(
                name: "PurchaseCorrections");

            migrationBuilder.DropIndex(
                name: "IX_SalesReturns_DefectiveLedgerEntryId",
                table: "SalesReturns");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ManagerLedger_Kind",
                table: "ManagerLedgerEntries");

            migrationBuilder.DropColumn(
                name: "DefectiveLedgerEntryId",
                table: "SalesReturns");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ManagerLedger_Kind",
                table: "ManagerLedgerEntries",
                sql: "(\"Kind\" = 'Settlement' AND \"ReversesEntryId\" IS NULL) OR (\"Kind\" IN ('Payment', 'Withdrawal', 'CashShortage') AND \"ChangeSdg\" < 0 AND \"ReversesEntryId\" IS NULL) OR (\"Kind\" = 'Reversal' AND \"ChangeSdg\" > 0 AND \"ReversesEntryId\" IS NOT NULL)");
        }
    }
}
