using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PaymentAndDailyClosing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DailyClosingId",
                table: "SalesReturns",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RefundMethod",
                table: "SalesReturns",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<decimal>(
                name: "RefundSdg",
                table: "SalesReturns",
                type: "numeric(20,7)",
                precision: 20,
                scale: 7,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "BankakAmountSdg",
                table: "SalesInvoices",
                type: "numeric(20,7)",
                precision: 20,
                scale: 7,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "BankakReference",
                table: "SalesInvoices",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CashAmountSdg",
                table: "SalesInvoices",
                type: "numeric(20,7)",
                precision: 20,
                scale: 7,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "DailyClosingId",
                table: "SalesInvoices",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PaymentMethod",
                table: "SalesInvoices",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<Guid>(
                name: "DailyClosingId",
                table: "BranchExpenses",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PaidFromDrawer",
                table: "BranchExpenses",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "CashFloatSdg",
                table: "Branches",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "DailyClosings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ClientClosingId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubmittedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FirstRecordAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastRecordAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SalesCount = table.Column<int>(type: "integer", nullable: false),
                    ReturnsCount = table.Column<int>(type: "integer", nullable: false),
                    ExpensesCount = table.Column<int>(type: "integer", nullable: false),
                    CashSalesSdg = table.Column<decimal>(type: "numeric(20,7)", precision: 20, scale: 7, nullable: false),
                    BankakSalesSdg = table.Column<decimal>(type: "numeric(20,7)", precision: 20, scale: 7, nullable: false),
                    CashRefundsSdg = table.Column<decimal>(type: "numeric(20,7)", precision: 20, scale: 7, nullable: false),
                    BankakRefundsSdg = table.Column<decimal>(type: "numeric(20,7)", precision: 20, scale: 7, nullable: false),
                    DrawerExpensesSdg = table.Column<decimal>(type: "numeric(20,7)", precision: 20, scale: 7, nullable: false),
                    DrawerWithdrawalsSdg = table.Column<decimal>(type: "numeric(20,7)", precision: 20, scale: 7, nullable: false),
                    CashFloatSdg = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ExpectedCashSdg = table.Column<decimal>(type: "numeric(20,7)", precision: 20, scale: 7, nullable: false),
                    ExpectedBankakSdg = table.Column<decimal>(type: "numeric(20,7)", precision: 20, scale: 7, nullable: false),
                    CountedCashSdg = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CashDifferenceSdg = table.Column<decimal>(type: "numeric(20,7)", precision: 20, scale: 7, nullable: false),
                    ManagerNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ConfirmedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ConfirmedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ConfirmationNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DailyClosings", x => x.Id);
                    table.CheckConstraint("CK_DailyClosing_Amounts", "\"CashSalesSdg\" >= 0 AND \"BankakSalesSdg\" >= 0 AND \"CashRefundsSdg\" >= 0 AND \"BankakRefundsSdg\" >= 0 AND\n\"DrawerExpensesSdg\" >= 0 AND \"DrawerWithdrawalsSdg\" >= 0 AND \"CashFloatSdg\" >= 0 AND \"CountedCashSdg\" >= 0 AND\n\"SalesCount\" >= 0 AND \"ReturnsCount\" >= 0 AND \"ExpensesCount\" >= 0");
                    table.CheckConstraint("CK_DailyClosing_Status", "(\"Status\" = 1 AND \"ConfirmedByUserId\" IS NULL AND \"ConfirmedAtUtc\" IS NULL AND \"ConfirmationNote\" IS NULL) OR\n(\"Status\" = 2 AND \"ConfirmedByUserId\" IS NOT NULL AND \"ConfirmedAtUtc\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_DailyClosings_AspNetUsers_ConfirmedByUserId",
                        column: x => x.ConfirmedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DailyClosings_AspNetUsers_SubmittedByUserId",
                        column: x => x.SubmittedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DailyClosings_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            // The first deploy starts from a fresh database (no real data). Any development rows
            // that already exist become cash sales and cash refunds so every amount still adds up.
            migrationBuilder.Sql("""
                UPDATE "SalesInvoices" i SET "CashAmountSdg" = COALESCE((SELECT SUM(l."Quantity" * l."SellingUnitPrice")
                    FROM "SalesInvoiceLines" l WHERE l."SalesInvoiceId" = i."Id"), 0);
                UPDATE "SalesReturns" r SET "RefundSdg" = COALESCE((SELECT SUM(rl."Quantity" * l."SellingUnitPrice")
                    FROM "SalesReturnLines" rl JOIN "SalesInvoiceLines" l ON l."Id" = rl."SalesInvoiceLineId"
                    WHERE rl."SalesReturnId" = r."Id"), 0);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_SalesReturns_BranchId_DailyClosingId",
                table: "SalesReturns",
                columns: new[] { "BranchId", "DailyClosingId" });

            migrationBuilder.CreateIndex(
                name: "IX_SalesReturns_DailyClosingId",
                table: "SalesReturns",
                column: "DailyClosingId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SalesReturns_Refund",
                table: "SalesReturns",
                sql: "\"RefundMethod\" IN (1, 2) AND \"RefundSdg\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_SalesInvoices_BranchId_DailyClosingId",
                table: "SalesInvoices",
                columns: new[] { "BranchId", "DailyClosingId" });

            migrationBuilder.CreateIndex(
                name: "IX_SalesInvoices_DailyClosingId",
                table: "SalesInvoices",
                column: "DailyClosingId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SalesInvoices_Payment",
                table: "SalesInvoices",
                sql: "\"CashAmountSdg\" >= 0 AND \"BankakAmountSdg\" >= 0 AND\n((\"PaymentMethod\" = 1 AND \"BankakAmountSdg\" = 0) OR\n (\"PaymentMethod\" = 2 AND \"CashAmountSdg\" = 0) OR\n (\"PaymentMethod\" = 3 AND \"CashAmountSdg\" > 0 AND \"BankakAmountSdg\" > 0)) AND\n(\"BankakReference\" IS NULL OR \"BankakAmountSdg\" > 0)");

            migrationBuilder.CreateIndex(
                name: "IX_BranchExpenses_BranchId_DailyClosingId",
                table: "BranchExpenses",
                columns: new[] { "BranchId", "DailyClosingId" });

            migrationBuilder.CreateIndex(
                name: "IX_BranchExpenses_DailyClosingId",
                table: "BranchExpenses",
                column: "DailyClosingId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Branches_CashFloat",
                table: "Branches",
                sql: "\"CashFloatSdg\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_DailyClosings_BranchId_ClientClosingId",
                table: "DailyClosings",
                columns: new[] { "BranchId", "ClientClosingId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DailyClosings_BranchId_SubmittedAtUtc_Id",
                table: "DailyClosings",
                columns: new[] { "BranchId", "SubmittedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_DailyClosings_ConfirmedByUserId",
                table: "DailyClosings",
                column: "ConfirmedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_DailyClosings_Number",
                table: "DailyClosings",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DailyClosings_Status_SubmittedAtUtc",
                table: "DailyClosings",
                columns: new[] { "Status", "SubmittedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DailyClosings_SubmittedByUserId",
                table: "DailyClosings",
                column: "SubmittedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_BranchExpenses_DailyClosings_DailyClosingId",
                table: "BranchExpenses",
                column: "DailyClosingId",
                principalTable: "DailyClosings",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SalesInvoices_DailyClosings_DailyClosingId",
                table: "SalesInvoices",
                column: "DailyClosingId",
                principalTable: "DailyClosings",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SalesReturns_DailyClosings_DailyClosingId",
                table: "SalesReturns",
                column: "DailyClosingId",
                principalTable: "DailyClosings",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BranchExpenses_DailyClosings_DailyClosingId",
                table: "BranchExpenses");

            migrationBuilder.DropForeignKey(
                name: "FK_SalesInvoices_DailyClosings_DailyClosingId",
                table: "SalesInvoices");

            migrationBuilder.DropForeignKey(
                name: "FK_SalesReturns_DailyClosings_DailyClosingId",
                table: "SalesReturns");

            migrationBuilder.DropTable(
                name: "DailyClosings");

            migrationBuilder.DropIndex(
                name: "IX_SalesReturns_BranchId_DailyClosingId",
                table: "SalesReturns");

            migrationBuilder.DropIndex(
                name: "IX_SalesReturns_DailyClosingId",
                table: "SalesReturns");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SalesReturns_Refund",
                table: "SalesReturns");

            migrationBuilder.DropIndex(
                name: "IX_SalesInvoices_BranchId_DailyClosingId",
                table: "SalesInvoices");

            migrationBuilder.DropIndex(
                name: "IX_SalesInvoices_DailyClosingId",
                table: "SalesInvoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SalesInvoices_Payment",
                table: "SalesInvoices");

            migrationBuilder.DropIndex(
                name: "IX_BranchExpenses_BranchId_DailyClosingId",
                table: "BranchExpenses");

            migrationBuilder.DropIndex(
                name: "IX_BranchExpenses_DailyClosingId",
                table: "BranchExpenses");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Branches_CashFloat",
                table: "Branches");

            migrationBuilder.DropColumn(
                name: "DailyClosingId",
                table: "SalesReturns");

            migrationBuilder.DropColumn(
                name: "RefundMethod",
                table: "SalesReturns");

            migrationBuilder.DropColumn(
                name: "RefundSdg",
                table: "SalesReturns");

            migrationBuilder.DropColumn(
                name: "BankakAmountSdg",
                table: "SalesInvoices");

            migrationBuilder.DropColumn(
                name: "BankakReference",
                table: "SalesInvoices");

            migrationBuilder.DropColumn(
                name: "CashAmountSdg",
                table: "SalesInvoices");

            migrationBuilder.DropColumn(
                name: "DailyClosingId",
                table: "SalesInvoices");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "SalesInvoices");

            migrationBuilder.DropColumn(
                name: "DailyClosingId",
                table: "BranchExpenses");

            migrationBuilder.DropColumn(
                name: "PaidFromDrawer",
                table: "BranchExpenses");

            migrationBuilder.DropColumn(
                name: "CashFloatSdg",
                table: "Branches");
        }
    }
}
