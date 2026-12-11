using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ReportsMonthSharesPurchasePayment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "PaidInFull",
                table: "PurchaseInvoices",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PaidUpfrontAmount",
                table: "PurchaseInvoices",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "UpfrontPaymentId",
                table: "PurchaseInvoices",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MonthCloseShares",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MonthCloseId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    ManagerUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    BranchNetSdg = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    ManagerShareSdg = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    OwnerShareSdg = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    LedgerEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonthCloseShares", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MonthCloseShares_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MonthCloseShares_MonthCloses_MonthCloseId",
                        column: x => x.MonthCloseId,
                        principalTable: "MonthCloses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MonthCloseShares_BranchId",
                table: "MonthCloseShares",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_MonthCloseShares_MonthCloseId_BranchId",
                table: "MonthCloseShares",
                columns: new[] { "MonthCloseId", "BranchId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MonthCloseShares");

            migrationBuilder.DropColumn(
                name: "PaidInFull",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "PaidUpfrontAmount",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "UpfrontPaymentId",
                table: "PurchaseInvoices");
        }
    }
}
