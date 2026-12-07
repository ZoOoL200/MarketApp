using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OfflineHeldSalesRegisters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PendingOfflineCashSdg",
                table: "DailyClosings",
                type: "numeric(20,7)",
                precision: 20,
                scale: 7,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "CashierRegisters",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    LastUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    LastSeenAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AppVersion = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    PendingSales = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashierRegisters", x => x.Id);
                    table.CheckConstraint("CK_CashierRegister_Pending", "\"PendingSales\" >= 0");
                    table.ForeignKey(
                        name: "FK_CashierRegisters_AspNetUsers_LastUserId",
                        column: x => x.LastUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CashierRegisters_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PendingOfflineSales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientSaleId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SoldByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    SoldAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SubmissionJson = table.Column<string>(type: "text", nullable: false),
                    TotalSdg = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: false),
                    CashSdg = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: false),
                    BankakSdg = table.Column<decimal>(type: "numeric(20,4)", precision: 20, scale: 4, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ResolvedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ResolvedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ResolutionNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SalesInvoiceId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PendingOfflineSales", x => x.Id);
                    table.CheckConstraint("CK_PendingOfflineSale_Status", "(\"Status\" = 'Pending' AND \"ResolvedAtUtc\" IS NULL AND \"SalesInvoiceId\" IS NULL) OR\n(\"Status\" = 'Posted' AND \"ResolvedAtUtc\" IS NOT NULL AND \"SalesInvoiceId\" IS NOT NULL) OR\n(\"Status\" = 'Voided' AND \"ResolvedAtUtc\" IS NOT NULL AND \"SalesInvoiceId\" IS NULL AND \"ResolutionNote\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_PendingOfflineSales_AspNetUsers_ResolvedByUserId",
                        column: x => x.ResolvedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PendingOfflineSales_AspNetUsers_SoldByUserId",
                        column: x => x.SoldByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PendingOfflineSales_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PendingOfflineSales_SalesInvoices_SalesInvoiceId",
                        column: x => x.SalesInvoiceId,
                        principalTable: "SalesInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CashierRegisters_BranchId",
                table: "CashierRegisters",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_CashierRegisters_LastUserId",
                table: "CashierRegisters",
                column: "LastUserId");

            migrationBuilder.CreateIndex(
                name: "IX_PendingOfflineSales_BranchId_ClientSaleId",
                table: "PendingOfflineSales",
                columns: new[] { "BranchId", "ClientSaleId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PendingOfflineSales_ResolvedByUserId",
                table: "PendingOfflineSales",
                column: "ResolvedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_PendingOfflineSales_SalesInvoiceId",
                table: "PendingOfflineSales",
                column: "SalesInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_PendingOfflineSales_SoldByUserId",
                table: "PendingOfflineSales",
                column: "SoldByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_PendingOfflineSales_Status_CreatedAtUtc",
                table: "PendingOfflineSales",
                columns: new[] { "Status", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CashierRegisters");

            migrationBuilder.DropTable(
                name: "PendingOfflineSales");

            migrationBuilder.DropColumn(
                name: "PendingOfflineCashSdg",
                table: "DailyClosings");
        }
    }
}
