using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ExpenseRegister : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "AmountSdg",
                table: "WithdrawalRequests",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,2)",
                oldPrecision: 18,
                oldScale: 2);

            migrationBuilder.AddColumn<Guid>(
                name: "ConvertedToWithdrawalId",
                table: "BranchExpenses",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_BranchExpenses_ConvertedToWithdrawalId",
                table: "BranchExpenses",
                column: "ConvertedToWithdrawalId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_BranchExpenses_WithdrawalRequests_ConvertedToWithdrawalId",
                table: "BranchExpenses",
                column: "ConvertedToWithdrawalId",
                principalTable: "WithdrawalRequests",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BranchExpenses_WithdrawalRequests_ConvertedToWithdrawalId",
                table: "BranchExpenses");

            migrationBuilder.DropIndex(
                name: "IX_BranchExpenses_ConvertedToWithdrawalId",
                table: "BranchExpenses");

            migrationBuilder.DropColumn(
                name: "ConvertedToWithdrawalId",
                table: "BranchExpenses");

            migrationBuilder.AlterColumn<decimal>(
                name: "AmountSdg",
                table: "WithdrawalRequests",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,4)",
                oldPrecision: 18,
                oldScale: 4);
        }
    }
}
