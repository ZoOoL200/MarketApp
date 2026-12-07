using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TransfersGoodsRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReceiptNote",
                table: "StockTransfers",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReceivedByUserId",
                table: "StockTransfers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DamagedQuantity",
                table: "StockTransferLines",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ShortQuantity",
                table: "StockTransferLines",
                type: "numeric(18,3)",
                precision: 18,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "GoodsRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ClientRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ClosedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CloseReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    StockTransferId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GoodsRequests", x => x.Id);
                    table.CheckConstraint("CK_GoodsRequest_Status", "(\"Status\" = 'Open' AND \"ClosedAtUtc\" IS NULL AND \"StockTransferId\" IS NULL) OR\n(\"Status\" = 'Fulfilled' AND \"ClosedAtUtc\" IS NOT NULL AND \"StockTransferId\" IS NOT NULL) OR\n(\"Status\" IN ('Rejected','Cancelled') AND \"ClosedAtUtc\" IS NOT NULL AND \"StockTransferId\" IS NULL AND \"CloseReason\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_GoodsRequests_AspNetUsers_ClosedByUserId",
                        column: x => x.ClosedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GoodsRequests_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GoodsRequests_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GoodsRequests_StockTransfers_StockTransferId",
                        column: x => x.StockTransferId,
                        principalTable: "StockTransfers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GoodsRequestLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GoodsRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineNumber = table.Column<int>(type: "integer", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GoodsRequestLines", x => x.Id);
                    table.CheckConstraint("CK_GoodsRequestLine_Quantity", "\"Quantity\" > 0");
                    table.ForeignKey(
                        name: "FK_GoodsRequestLines_GoodsRequests_GoodsRequestId",
                        column: x => x.GoodsRequestId,
                        principalTable: "GoodsRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GoodsRequestLines_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockTransferLines_ReceiptLoss",
                table: "StockTransferLines",
                sql: "\"ShortQuantity\" >= 0 AND \"DamagedQuantity\" >= 0 AND \"ShortQuantity\" + \"DamagedQuantity\" <= \"Quantity\"");

            migrationBuilder.CreateIndex(
                name: "IX_GoodsRequestLines_GoodsRequestId_LineNumber",
                table: "GoodsRequestLines",
                columns: new[] { "GoodsRequestId", "LineNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GoodsRequestLines_ProductId",
                table: "GoodsRequestLines",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_GoodsRequests_BranchId_CreatedAtUtc",
                table: "GoodsRequests",
                columns: new[] { "BranchId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_GoodsRequests_ClientRequestId",
                table: "GoodsRequests",
                column: "ClientRequestId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GoodsRequests_ClosedByUserId",
                table: "GoodsRequests",
                column: "ClosedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_GoodsRequests_CreatedByUserId",
                table: "GoodsRequests",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_GoodsRequests_Number",
                table: "GoodsRequests",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GoodsRequests_Status_CreatedAtUtc",
                table: "GoodsRequests",
                columns: new[] { "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_GoodsRequests_StockTransferId",
                table: "GoodsRequests",
                column: "StockTransferId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GoodsRequestLines");

            migrationBuilder.DropTable(
                name: "GoodsRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockTransferLines_ReceiptLoss",
                table: "StockTransferLines");

            migrationBuilder.DropColumn(
                name: "ReceiptNote",
                table: "StockTransfers");

            migrationBuilder.DropColumn(
                name: "ReceivedByUserId",
                table: "StockTransfers");

            migrationBuilder.DropColumn(
                name: "DamagedQuantity",
                table: "StockTransferLines");

            migrationBuilder.DropColumn(
                name: "ShortQuantity",
                table: "StockTransferLines");
        }
    }
}
