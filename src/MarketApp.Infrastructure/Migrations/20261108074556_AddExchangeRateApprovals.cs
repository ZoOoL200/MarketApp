using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddExchangeRateApprovals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ExchangeRates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientOperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    SdgPerUsd = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    ApprovedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ApprovedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedByName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExchangeRates", x => x.Id);
                    table.CheckConstraint("CK_ExchangeRate_Positive", "\"SdgPerUsd\" > 0 AND \"SdgPerUsd\" <= 1000000000");
                });

            migrationBuilder.CreateTable(
                name: "ExchangeRateStates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    CurrentRateId = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExchangeRateStates", x => x.Id);
                    table.CheckConstraint("CK_ExchangeRateState_Singleton", "\"Id\" = 1");
                    table.ForeignKey(
                        name: "FK_ExchangeRateStates_ExchangeRates_CurrentRateId",
                        column: x => x.CurrentRateId,
                        principalTable: "ExchangeRates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "ExchangeRateStates",
                columns: new[] { "Id", "CurrentRateId", "Version" },
                values: new object[] { 1, null, 0 });

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_ApprovedAtUtc",
                table: "ExchangeRates",
                column: "ApprovedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_ClientOperationId",
                table: "ExchangeRates",
                column: "ClientOperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_Version",
                table: "ExchangeRates",
                column: "Version",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRateStates_CurrentRateId",
                table: "ExchangeRateStates",
                column: "CurrentRateId");
            if (ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL")
                migrationBuilder.Sql("""
                    CREATE TRIGGER exchange_rates_append_only
                    BEFORE UPDATE OR DELETE OR TRUNCATE ON "ExchangeRates"
                    FOR EACH STATEMENT EXECUTE FUNCTION market_reject_audit_mutation();
                    """);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            if (ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL")
                migrationBuilder.Sql("DROP TRIGGER IF EXISTS exchange_rates_append_only ON \"ExchangeRates\";");
            migrationBuilder.DropTable(
                name: "ExchangeRateStates");

            migrationBuilder.DropTable(
                name: "ExchangeRates");
        }
    }
}
