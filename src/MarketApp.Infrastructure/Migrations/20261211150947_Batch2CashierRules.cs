using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Batch2CashierRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DailyClosing_Amounts",
                table: "DailyClosings");

            migrationBuilder.AddColumn<decimal>(
                name: "SurplusQuantity",
                table: "StockTransferLines",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "BankakExpensesSdg",
                table: "DailyClosings",
                type: "numeric(20,7)",
                precision: 20,
                scale: 7,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "CashierRegisters",
                type: "character varying(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PaymentMethod",
                table: "BranchExpenses",
                type: "integer",
                nullable: false,
                defaultValue: 1); // existing expenses were all paid in cash (PaymentMethod.Cash = 1)

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockTransferLines_Surplus",
                table: "StockTransferLines",
                sql: "\"SurplusQuantity\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DailyClosing_Amounts",
                table: "DailyClosings",
                sql: "\"CashSalesSdg\" >= 0 AND \"BankakSalesSdg\" >= 0 AND \"CashRefundsSdg\" >= 0 AND \"BankakRefundsSdg\" >= 0 AND\n\"DrawerExpensesSdg\" >= 0 AND \"BankakExpensesSdg\" >= 0 AND \"DrawerWithdrawalsSdg\" >= 0 AND \"CashFloatSdg\" >= 0 AND \"HeldCashSdg\" >= 0 AND \"CountedCashSdg\" >= 0 AND\n\"SalesCount\" >= 0 AND \"ReturnsCount\" >= 0 AND \"ExpensesCount\" >= 0");

            migrationBuilder.CreateIndex(
                name: "UX_CashierRegister_Branch_Code",
                table: "CashierRegisters",
                columns: new[] { "BranchId", "Code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_StockTransferLines_Surplus",
                table: "StockTransferLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DailyClosing_Amounts",
                table: "DailyClosings");

            migrationBuilder.DropIndex(
                name: "UX_CashierRegister_Branch_Code",
                table: "CashierRegisters");

            migrationBuilder.DropColumn(
                name: "SurplusQuantity",
                table: "StockTransferLines");

            migrationBuilder.DropColumn(
                name: "BankakExpensesSdg",
                table: "DailyClosings");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "CashierRegisters");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "BranchExpenses");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DailyClosing_Amounts",
                table: "DailyClosings",
                sql: "\"CashSalesSdg\" >= 0 AND \"BankakSalesSdg\" >= 0 AND \"CashRefundsSdg\" >= 0 AND \"BankakRefundsSdg\" >= 0 AND\n\"DrawerExpensesSdg\" >= 0 AND \"DrawerWithdrawalsSdg\" >= 0 AND \"CashFloatSdg\" >= 0 AND \"HeldCashSdg\" >= 0 AND \"CountedCashSdg\" >= 0 AND\n\"SalesCount\" >= 0 AND \"ReturnsCount\" >= 0 AND \"ExpensesCount\" >= 0");
        }
    }
}
