using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OwnerExpenseCurrency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "AmountUsd",
                table: "StakeholderExpenses",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "StakeholderExpenses",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "SDG");

            migrationBuilder.AddColumn<decimal>(
                name: "CurrencyPerUsd",
                table: "StakeholderExpenses",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalAmount",
                table: "StakeholderExpenses",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "SdgPerUsd",
                table: "StakeholderExpenses",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            // Existing owner expenses were recorded in SDG.
            migrationBuilder.Sql("UPDATE \"StakeholderExpenses\" SET \"OriginalAmount\" = \"Amount\";");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AmountUsd",
                table: "StakeholderExpenses");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "StakeholderExpenses");

            migrationBuilder.DropColumn(
                name: "CurrencyPerUsd",
                table: "StakeholderExpenses");

            migrationBuilder.DropColumn(
                name: "OriginalAmount",
                table: "StakeholderExpenses");

            migrationBuilder.DropColumn(
                name: "SdgPerUsd",
                table: "StakeholderExpenses");
        }
    }
}
