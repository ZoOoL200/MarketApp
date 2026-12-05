using Microsoft.EntityFrameworkCore.Migrations;
namespace MarketApp.Infrastructure.Migrations;

public partial class BranchOperations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE "BranchRequests" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "BranchId" uuid,
                "InventoryLocationId" uuid,
                "ProductId" uuid,
                "Kind" text NOT NULL,
                "Quantity" numeric NOT NULL,
                "ExpectedStock" numeric NOT NULL,
                "Amount" numeric NOT NULL,
                "Reason" text NOT NULL,
                "Status" text NOT NULL,
                "CreatedByUserId" uuid NOT NULL,
                "CreatedAtUtc" timestamp with time zone NOT NULL,
                "ReviewerId" uuid,
                "ReviewedAtUtc" timestamp with time zone
            );
            CREATE TABLE "RegisterPolicies" (
                "Id" integer NOT NULL PRIMARY KEY,
                "Hours" integer NOT NULL
            );
            CREATE INDEX "IX_BranchRequests_Status_CreatedAtUtc" ON "BranchRequests" ("Status","CreatedAtUtc");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("RegisterPolicies");
        migrationBuilder.DropTable("BranchRequests");
    }
}
