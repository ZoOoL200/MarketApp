using Microsoft.EntityFrameworkCore.Migrations;
#nullable disable
namespace MarketApp.Infrastructure.Migrations;
public partial class AddEnteredPurchaseUsd : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<decimal>(name: "EnteredUsd", table: "PurchaseInvoiceLines",
            type: "numeric(18,4)", precision: 18, scale: 4, nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "EnteredUsd", table: "PurchaseInvoiceLines");
}
