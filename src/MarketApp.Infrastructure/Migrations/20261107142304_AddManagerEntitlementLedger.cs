using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddManagerEntitlementLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_BranchExpense_Category",
                table: "BranchExpenses");

            migrationBuilder.CreateTable(
                name: "BranchFinanceAccounts",
                columns: table => new
                {
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    ManagerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ThroughUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CumulativeNetSdg = table.Column<decimal>(type: "numeric(24,4)", precision: 24, scale: 4, nullable: false),
                    EntitlementSdg = table.Column<decimal>(type: "numeric(24,4)", precision: 24, scale: 4, nullable: false),
                    AvailableSdg = table.Column<decimal>(type: "numeric(24,4)", precision: 24, scale: 4, nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BranchFinanceAccounts", x => x.BranchId);
                    table.ForeignKey(
                        name: "FK_BranchFinanceAccounts_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ManagerLedgerEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientOperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    ManagerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ChangeSdg = table.Column<decimal>(type: "numeric(24,4)", precision: 24, scale: 4, nullable: false),
                    AvailableAfterSdg = table.Column<decimal>(type: "numeric(24,4)", precision: 24, scale: 4, nullable: false),
                    EntitlementSdg = table.Column<decimal>(type: "numeric(24,4)", precision: 24, scale: 4, nullable: false),
                    CumulativeNetSdg = table.Column<decimal>(type: "numeric(24,4)", precision: 24, scale: 4, nullable: false),
                    ThroughUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReversesEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Reference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManagerLedgerEntries", x => x.Id);
                    table.CheckConstraint("CK_ManagerLedger_Kind", "(\"Kind\" = 'Settlement' AND \"ReversesEntryId\" IS NULL) OR (\"Kind\" = 'Payment' AND \"ChangeSdg\" < 0 AND \"ReversesEntryId\" IS NULL) OR (\"Kind\" = 'Reversal' AND \"ChangeSdg\" > 0 AND \"ReversesEntryId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_ManagerLedgerEntries_BranchFinanceAccounts_BranchId",
                        column: x => x.BranchId,
                        principalTable: "BranchFinanceAccounts",
                        principalColumn: "BranchId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ManagerLedgerEntries_ManagerLedgerEntries_ReversesEntryId",
                        column: x => x.ReversesEntryId,
                        principalTable: "ManagerLedgerEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_BranchExpense_Category",
                table: "BranchExpenses",
                sql: "\"Category\" IN ('Salary','Rent','Other')");

            migrationBuilder.CreateIndex(
                name: "IX_BranchFinanceAccounts_ManagerUserId",
                table: "BranchFinanceAccounts",
                column: "ManagerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ManagerLedgerEntries_BranchId_Sequence",
                table: "ManagerLedgerEntries",
                columns: new[] { "BranchId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ManagerLedgerEntries_ClientOperationId",
                table: "ManagerLedgerEntries",
                column: "ClientOperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ManagerLedgerEntries_ManagerUserId_CreatedAtUtc",
                table: "ManagerLedgerEntries",
                columns: new[] { "ManagerUserId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ManagerLedgerEntries_ReversesEntryId",
                table: "ManagerLedgerEntries",
                column: "ReversesEntryId",
                unique: true);
            if (ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL")
                migrationBuilder.Sql("""
                    CREATE TRIGGER manager_ledger_append_only
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON "ManagerLedgerEntries"
                    FOR EACH STATEMENT EXECUTE FUNCTION market_reject_audit_mutation();
                    """);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            if (ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL")
                migrationBuilder.Sql("DROP TRIGGER IF EXISTS manager_ledger_append_only ON \"ManagerLedgerEntries\";");
            migrationBuilder.DropTable(
                name: "ManagerLedgerEntries");

            migrationBuilder.DropTable(
                name: "BranchFinanceAccounts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BranchExpense_Category",
                table: "BranchExpenses");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BranchExpense_Category",
                table: "BranchExpenses",
                sql: "\"Category\" IN ('Salary','Other')");
        }
    }
}
