using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ManagerLedgerWithdrawals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ManagerLedger_Kind",
                table: "ManagerLedgerEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DailyClosing_Amounts",
                table: "DailyClosings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DailyClosing_Status",
                table: "DailyClosings");

            migrationBuilder.AddColumn<decimal>(
                name: "HeldCashSdg",
                table: "DailyClosings",
                type: "numeric(20,7)",
                precision: 20,
                scale: 7,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "ReturnReason",
                table: "DailyClosings",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReturnedAtUtc",
                table: "DailyClosings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReturnedByUserId",
                table: "DailyClosings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ShortageLedgerEntryId",
                table: "DailyClosings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasSettlement",
                table: "BranchFinanceAccounts",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<decimal>(
                name: "HeldCashSdg",
                table: "Branches",
                type: "numeric(20,7)",
                precision: 20,
                scale: 7,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "HeldCashMovements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientOperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ChangeSdg = table.Column<decimal>(type: "numeric(20,7)", precision: 20, scale: 7, nullable: false),
                    BalanceAfterSdg = table.Column<decimal>(type: "numeric(20,7)", precision: 20, scale: 7, nullable: false),
                    DailyClosingId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HeldCashMovements", x => x.Id);
                    table.CheckConstraint("CK_HeldCash_Kind", "((\"Kind\" = 'Surplus' AND \"ChangeSdg\" > 0 AND \"DailyClosingId\" IS NOT NULL) OR\n (\"Kind\" = 'Release' AND \"ChangeSdg\" < 0 AND \"DailyClosingId\" IS NULL)) AND \"BalanceAfterSdg\" >= 0");
                    table.ForeignKey(
                        name: "FK_HeldCashMovements_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HeldCashMovements_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HeldCashMovements_DailyClosings_DailyClosingId",
                        column: x => x.DailyClosingId,
                        principalTable: "DailyClosings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WithdrawalRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ClientRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    ManagerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    AmountSdg = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    PaidFromDrawer = table.Column<bool>(type: "boolean", nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    DecidedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecisionNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    IsAdvance = table.Column<bool>(type: "boolean", nullable: false),
                    LedgerEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    DailyClosingId = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WithdrawalRequests", x => x.Id);
                    table.CheckConstraint("CK_Withdrawal_Amount", "\"AmountSdg\" > 0");
                    table.CheckConstraint("CK_Withdrawal_Closing", "\"DailyClosingId\" IS NULL OR (\"Status\" = 2 AND \"PaidFromDrawer\")");
                    table.CheckConstraint("CK_Withdrawal_Status", "(\"Status\" = 1 AND \"DecidedByUserId\" IS NULL AND \"DecidedAtUtc\" IS NULL AND \"LedgerEntryId\" IS NULL AND NOT \"IsAdvance\") OR\n(\"Status\" = 2 AND \"DecidedByUserId\" IS NOT NULL AND \"DecidedAtUtc\" IS NOT NULL AND \"LedgerEntryId\" IS NOT NULL) OR\n(\"Status\" IN (3, 4) AND \"DecidedByUserId\" IS NOT NULL AND \"DecidedAtUtc\" IS NOT NULL AND \"LedgerEntryId\" IS NULL AND NOT \"IsAdvance\")");
                    table.ForeignKey(
                        name: "FK_WithdrawalRequests_AspNetUsers_DecidedByUserId",
                        column: x => x.DecidedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WithdrawalRequests_AspNetUsers_ManagerUserId",
                        column: x => x.ManagerUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WithdrawalRequests_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WithdrawalRequests_DailyClosings_DailyClosingId",
                        column: x => x.DailyClosingId,
                        principalTable: "DailyClosings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WithdrawalRequests_ManagerLedgerEntries_LedgerEntryId",
                        column: x => x.LedgerEntryId,
                        principalTable: "ManagerLedgerEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ManagerLedger_Kind",
                table: "ManagerLedgerEntries",
                sql: "(\"Kind\" = 'Settlement' AND \"ReversesEntryId\" IS NULL) OR (\"Kind\" IN ('Payment', 'Withdrawal', 'CashShortage') AND \"ChangeSdg\" < 0 AND \"ReversesEntryId\" IS NULL) OR (\"Kind\" = 'Reversal' AND \"ChangeSdg\" > 0 AND \"ReversesEntryId\" IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_DailyClosings_ReturnedByUserId",
                table: "DailyClosings",
                column: "ReturnedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_DailyClosings_ShortageLedgerEntryId",
                table: "DailyClosings",
                column: "ShortageLedgerEntryId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_DailyClosing_Amounts",
                table: "DailyClosings",
                sql: "\"CashSalesSdg\" >= 0 AND \"BankakSalesSdg\" >= 0 AND \"CashRefundsSdg\" >= 0 AND \"BankakRefundsSdg\" >= 0 AND\n\"DrawerExpensesSdg\" >= 0 AND \"DrawerWithdrawalsSdg\" >= 0 AND \"CashFloatSdg\" >= 0 AND \"HeldCashSdg\" >= 0 AND \"CountedCashSdg\" >= 0 AND\n\"SalesCount\" >= 0 AND \"ReturnsCount\" >= 0 AND \"ExpensesCount\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DailyClosing_Status",
                table: "DailyClosings",
                sql: "(\"Status\" = 1 AND \"ConfirmedByUserId\" IS NULL AND \"ConfirmedAtUtc\" IS NULL AND \"ConfirmationNote\" IS NULL AND\n    \"ReturnedByUserId\" IS NULL AND \"ReturnedAtUtc\" IS NULL AND \"ReturnReason\" IS NULL AND \"ShortageLedgerEntryId\" IS NULL) OR\n(\"Status\" = 2 AND \"ConfirmedByUserId\" IS NOT NULL AND \"ConfirmedAtUtc\" IS NOT NULL AND \"ReturnedByUserId\" IS NULL AND\n    (\"CashDifferenceSdg\" >= 0 OR \"ShortageLedgerEntryId\" IS NOT NULL)) OR\n(\"Status\" = 3 AND \"ReturnedByUserId\" IS NOT NULL AND \"ReturnedAtUtc\" IS NOT NULL AND \"ReturnReason\" IS NOT NULL AND\n    \"ConfirmedByUserId\" IS NULL AND \"ShortageLedgerEntryId\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Branches_HeldCash",
                table: "Branches",
                sql: "\"HeldCashSdg\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_HeldCashMovements_BranchId_CreatedAtUtc_Id",
                table: "HeldCashMovements",
                columns: new[] { "BranchId", "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HeldCashMovements_ClientOperationId",
                table: "HeldCashMovements",
                column: "ClientOperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HeldCashMovements_CreatedByUserId",
                table: "HeldCashMovements",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_HeldCashMovements_DailyClosingId",
                table: "HeldCashMovements",
                column: "DailyClosingId");

            migrationBuilder.CreateIndex(
                name: "IX_WithdrawalRequests_BranchId_ClientRequestId",
                table: "WithdrawalRequests",
                columns: new[] { "BranchId", "ClientRequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WithdrawalRequests_BranchId_DailyClosingId",
                table: "WithdrawalRequests",
                columns: new[] { "BranchId", "DailyClosingId" });

            migrationBuilder.CreateIndex(
                name: "IX_WithdrawalRequests_BranchId_RequestedAtUtc_Id",
                table: "WithdrawalRequests",
                columns: new[] { "BranchId", "RequestedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_WithdrawalRequests_DailyClosingId",
                table: "WithdrawalRequests",
                column: "DailyClosingId");

            migrationBuilder.CreateIndex(
                name: "IX_WithdrawalRequests_DecidedByUserId",
                table: "WithdrawalRequests",
                column: "DecidedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_WithdrawalRequests_LedgerEntryId",
                table: "WithdrawalRequests",
                column: "LedgerEntryId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WithdrawalRequests_ManagerUserId",
                table: "WithdrawalRequests",
                column: "ManagerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_WithdrawalRequests_Number",
                table: "WithdrawalRequests",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WithdrawalRequests_Status_RequestedAtUtc",
                table: "WithdrawalRequests",
                columns: new[] { "Status", "RequestedAtUtc" });

            migrationBuilder.AddForeignKey(
                name: "FK_DailyClosings_AspNetUsers_ReturnedByUserId",
                table: "DailyClosings",
                column: "ReturnedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DailyClosings_ManagerLedgerEntries_ShortageLedgerEntryId",
                table: "DailyClosings",
                column: "ShortageLedgerEntryId",
                principalTable: "ManagerLedgerEntries",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DailyClosings_AspNetUsers_ReturnedByUserId",
                table: "DailyClosings");

            migrationBuilder.DropForeignKey(
                name: "FK_DailyClosings_ManagerLedgerEntries_ShortageLedgerEntryId",
                table: "DailyClosings");

            migrationBuilder.DropTable(
                name: "HeldCashMovements");

            migrationBuilder.DropTable(
                name: "WithdrawalRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ManagerLedger_Kind",
                table: "ManagerLedgerEntries");

            migrationBuilder.DropIndex(
                name: "IX_DailyClosings_ReturnedByUserId",
                table: "DailyClosings");

            migrationBuilder.DropIndex(
                name: "IX_DailyClosings_ShortageLedgerEntryId",
                table: "DailyClosings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DailyClosing_Amounts",
                table: "DailyClosings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DailyClosing_Status",
                table: "DailyClosings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Branches_HeldCash",
                table: "Branches");

            migrationBuilder.DropColumn(
                name: "HeldCashSdg",
                table: "DailyClosings");

            migrationBuilder.DropColumn(
                name: "ReturnReason",
                table: "DailyClosings");

            migrationBuilder.DropColumn(
                name: "ReturnedAtUtc",
                table: "DailyClosings");

            migrationBuilder.DropColumn(
                name: "ReturnedByUserId",
                table: "DailyClosings");

            migrationBuilder.DropColumn(
                name: "ShortageLedgerEntryId",
                table: "DailyClosings");

            migrationBuilder.DropColumn(
                name: "HasSettlement",
                table: "BranchFinanceAccounts");

            migrationBuilder.DropColumn(
                name: "HeldCashSdg",
                table: "Branches");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ManagerLedger_Kind",
                table: "ManagerLedgerEntries",
                sql: "(\"Kind\" = 'Settlement' AND \"ReversesEntryId\" IS NULL) OR (\"Kind\" = 'Payment' AND \"ChangeSdg\" < 0 AND \"ReversesEntryId\" IS NULL) OR (\"Kind\" = 'Reversal' AND \"ChangeSdg\" > 0 AND \"ReversesEntryId\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DailyClosing_Amounts",
                table: "DailyClosings",
                sql: "\"CashSalesSdg\" >= 0 AND \"BankakSalesSdg\" >= 0 AND \"CashRefundsSdg\" >= 0 AND \"BankakRefundsSdg\" >= 0 AND\n\"DrawerExpensesSdg\" >= 0 AND \"DrawerWithdrawalsSdg\" >= 0 AND \"CashFloatSdg\" >= 0 AND \"CountedCashSdg\" >= 0 AND\n\"SalesCount\" >= 0 AND \"ReturnsCount\" >= 0 AND \"ExpensesCount\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DailyClosing_Status",
                table: "DailyClosings",
                sql: "(\"Status\" = 1 AND \"ConfirmedByUserId\" IS NULL AND \"ConfirmedAtUtc\" IS NULL AND \"ConfirmationNote\" IS NULL) OR\n(\"Status\" = 2 AND \"ConfirmedByUserId\" IS NOT NULL AND \"ConfirmedAtUtc\" IS NOT NULL)");
        }
    }
}
