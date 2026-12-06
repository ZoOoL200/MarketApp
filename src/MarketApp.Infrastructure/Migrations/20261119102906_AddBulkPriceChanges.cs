using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBulkPriceChanges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BulkPriceChanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AppliedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    AppliedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExchangeRateId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PreviewHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MatchedCount = table.Column<int>(type: "integer", nullable: false),
                    ChangedCount = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    ResultJson = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BulkPriceChanges", x => x.Id);
                    table.CheckConstraint("CK_BulkPriceChange_Counts", "\"ChangedCount\" > 0 AND \"MatchedCount\" >= \"ChangedCount\" AND \"MatchedCount\" <= 5000");
                    table.ForeignKey(
                        name: "FK_BulkPriceChanges_ExchangeRates_ExchangeRateId",
                        column: x => x.ExchangeRateId,
                        principalTable: "ExchangeRates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BulkPriceChanges_AppliedAtUtc",
                table: "BulkPriceChanges",
                column: "AppliedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_BulkPriceChanges_ExchangeRateId",
                table: "BulkPriceChanges",
                column: "ExchangeRateId");
            migrationBuilder.Sql("CREATE TRIGGER bulk_price_change_append_only BEFORE UPDATE OR DELETE OR TRUNCATE ON \"BulkPriceChanges\" FOR EACH STATEMENT EXECUTE FUNCTION market_reject_audit_mutation();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT 1 FROM \"BulkPriceChanges\") THEN RAISE EXCEPTION 'Bulk price changes are in use. Restore a verified backup or use a planned forward migration.'; END IF; END $$;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS bulk_price_change_append_only ON \"BulkPriceChanges\";");
            migrationBuilder.DropTable(
                name: "BulkPriceChanges");
        }
    }
}
