using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MarketApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DocumentNumbers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Number",
                table: "WithdrawalRequests",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40);

            migrationBuilder.AlterColumn<string>(
                name: "Number",
                table: "StockTransfers",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40);

            migrationBuilder.AddColumn<string>(
                name: "Number",
                table: "StakeholderExpenses",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Number",
                table: "PurchaseReceipts",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AlterColumn<string>(
                name: "Number",
                table: "PurchaseInvoices",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40);

            migrationBuilder.AlterColumn<string>(
                name: "Number",
                table: "PurchaseCorrections",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40);

            migrationBuilder.AlterColumn<string>(
                name: "Number",
                table: "GoodsRequests",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40);

            migrationBuilder.AlterColumn<string>(
                name: "Number",
                table: "DailyClosings",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(40)",
                oldMaxLength: 40);

            migrationBuilder.AddColumn<string>(
                name: "Number",
                table: "BranchExpenses",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "DocumentSequences",
                columns: table => new
                {
                    Prefix = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LastValue = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentSequences", x => x.Prefix);
                    table.CheckConstraint("CK_DocumentSequences_LastValue", "\"LastValue\" > 0");
                });

            // Give every existing document its readable number before the unique indexes are created.
            migrationBuilder.Sql(BackfillSql);

            migrationBuilder.CreateIndex(
                name: "IX_StakeholderExpenses_Number",
                table: "StakeholderExpenses",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseReceipts_Number",
                table: "PurchaseReceipts",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BranchExpenses_Number",
                table: "BranchExpenses",
                column: "Number",
                unique: true);
        }

        // Backfill (Ahmed 2026-12-12): existing documents are renumbered in chronological order per prefix,
        // {TYPE}-{BRANCH}-{yyyyMMdd}-{0001} or {TYPE}-{yyyyMMdd}-{0001}, Sudan business day, then the counters are set
        // to the highest number used so new documents continue from there. Free-text notes written earlier
        // (ledger reasons, cost history) keep the old reference: they are history, and the ledger is append-only.
        internal const string BackfillSql = """
            CREATE TEMP TABLE doc_numbers (tbl text NOT NULL, id uuid NOT NULL, prefix text NOT NULL, at timestamptz NOT NULL, new_number text);

            INSERT INTO doc_numbers (tbl, id, prefix, at)
            SELECT 'PurchaseInvoices', i."Id", 'PO-' || to_char(i."CreatedAtUtc" AT TIME ZONE 'Africa/Khartoum', 'YYYYMMDD'), i."CreatedAtUtc"
            FROM "PurchaseInvoices" i;

            INSERT INTO doc_numbers (tbl, id, prefix, at)
            SELECT 'PurchaseReceipts', r."Id", 'GR-' || to_char(r."ReceivedAtUtc" AT TIME ZONE 'Africa/Khartoum', 'YYYYMMDD'), r."ReceivedAtUtc"
            FROM "PurchaseReceipts" r;

            INSERT INTO doc_numbers (tbl, id, prefix, at)
            SELECT 'StockTransfers', t."Id",
                   'TR-' || COALESCE(b."Code" || '-', '') || to_char(t."CreatedAtUtc" AT TIME ZONE 'Africa/Khartoum', 'YYYYMMDD'), t."CreatedAtUtc"
            FROM "StockTransfers" t
            JOIN "InventoryLocations" l ON l."Id" = t."SourceLocationId"
            LEFT JOIN "Branches" b ON b."Id" = l."BranchId"
            WHERE t."ParentTransferId" IS NULL;

            INSERT INTO doc_numbers (tbl, id, prefix, at)
            SELECT 'BranchExpenses', e."Id", 'EX-' || b."Code" || '-' || to_char(e."CreatedAtUtc" AT TIME ZONE 'Africa/Khartoum', 'YYYYMMDD'), e."CreatedAtUtc"
            FROM "BranchExpenses" e JOIN "Branches" b ON b."Id" = e."BranchId";

            INSERT INTO doc_numbers (tbl, id, prefix, at)
            SELECT 'StakeholderExpenses', e."Id",
                   'EX-' || COALESCE(b."Code" || '-', '') || to_char(e."CreatedAtUtc" AT TIME ZONE 'Africa/Khartoum', 'YYYYMMDD'), e."CreatedAtUtc"
            FROM "StakeholderExpenses" e LEFT JOIN "Branches" b ON b."Id" = e."BranchId";

            INSERT INTO doc_numbers (tbl, id, prefix, at)
            SELECT 'WithdrawalRequests', w."Id", 'WD-' || b."Code" || '-' || to_char(w."RequestedAtUtc" AT TIME ZONE 'Africa/Khartoum', 'YYYYMMDD'), w."RequestedAtUtc"
            FROM "WithdrawalRequests" w JOIN "Branches" b ON b."Id" = w."BranchId";

            INSERT INTO doc_numbers (tbl, id, prefix, at)
            SELECT 'DailyClosings', c."Id", 'DC-' || b."Code" || '-' || to_char(c."SubmittedAtUtc" AT TIME ZONE 'Africa/Khartoum', 'YYYYMMDD'), c."SubmittedAtUtc"
            FROM "DailyClosings" c JOIN "Branches" b ON b."Id" = c."BranchId";

            INSERT INTO doc_numbers (tbl, id, prefix, at)
            SELECT 'GoodsRequests', g."Id", 'RQ-' || b."Code" || '-' || to_char(g."CreatedAtUtc" AT TIME ZONE 'Africa/Khartoum', 'YYYYMMDD'), g."CreatedAtUtc"
            FROM "GoodsRequests" g JOIN "Branches" b ON b."Id" = g."BranchId";

            -- One sequence per prefix, oldest first; branch and owner expenses share the EX counter.
            UPDATE doc_numbers d
            SET new_number = d.prefix || '-' || CASE WHEN n.rn < 10000 THEN lpad(n.rn::text, 4, '0') ELSE n.rn::text END
            FROM (SELECT tbl, id, row_number() OVER (PARTITION BY prefix ORDER BY at, tbl, id) AS rn FROM doc_numbers) n
            WHERE n.tbl = d.tbl AND n.id = d.id;

            UPDATE "PurchaseInvoices" x SET "Number" = d.new_number FROM doc_numbers d WHERE d.tbl = 'PurchaseInvoices' AND d.id = x."Id";
            UPDATE "PurchaseReceipts" x SET "Number" = d.new_number FROM doc_numbers d WHERE d.tbl = 'PurchaseReceipts' AND d.id = x."Id";
            UPDATE "StockTransfers" x SET "Number" = d.new_number FROM doc_numbers d WHERE d.tbl = 'StockTransfers' AND d.id = x."Id";
            UPDATE "BranchExpenses" x SET "Number" = d.new_number FROM doc_numbers d WHERE d.tbl = 'BranchExpenses' AND d.id = x."Id";
            UPDATE "StakeholderExpenses" x SET "Number" = d.new_number FROM doc_numbers d WHERE d.tbl = 'StakeholderExpenses' AND d.id = x."Id";
            UPDATE "WithdrawalRequests" x SET "Number" = d.new_number FROM doc_numbers d WHERE d.tbl = 'WithdrawalRequests' AND d.id = x."Id";
            UPDATE "DailyClosings" x SET "Number" = d.new_number FROM doc_numbers d WHERE d.tbl = 'DailyClosings' AND d.id = x."Id";
            UPDATE "GoodsRequests" x SET "Number" = d.new_number FROM doc_numbers d WHERE d.tbl = 'GoodsRequests' AND d.id = x."Id";

            -- Derived numbers follow their parent: the second leg of a transfer through the central warehouse (-2)
            -- and purchase corrections (-C1, -C2, ...).
            UPDATE "StockTransfers" c SET "Number" = p."Number" || '-2'
            FROM "StockTransfers" p WHERE c."ParentTransferId" = p."Id";
            UPDATE "PurchaseCorrections" c SET "Number" = i."Number" || COALESCE(substring(c."Number" from '-C[0-9]+$'), '-C1')
            FROM "PurchaseInvoices" i WHERE c."PurchaseInvoiceId" = i."Id";

            INSERT INTO "DocumentSequences" ("Prefix", "LastValue")
            SELECT prefix, count(*) FROM doc_numbers GROUP BY prefix;

            DROP TABLE doc_numbers;
            """;

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DocumentSequences");

            migrationBuilder.DropIndex(
                name: "IX_StakeholderExpenses_Number",
                table: "StakeholderExpenses");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseReceipts_Number",
                table: "PurchaseReceipts");

            migrationBuilder.DropIndex(
                name: "IX_BranchExpenses_Number",
                table: "BranchExpenses");

            migrationBuilder.DropColumn(
                name: "Number",
                table: "StakeholderExpenses");

            migrationBuilder.DropColumn(
                name: "Number",
                table: "PurchaseReceipts");

            migrationBuilder.DropColumn(
                name: "Number",
                table: "BranchExpenses");

            migrationBuilder.AlterColumn<string>(
                name: "Number",
                table: "WithdrawalRequests",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "Number",
                table: "StockTransfers",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "Number",
                table: "PurchaseInvoices",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "Number",
                table: "PurchaseCorrections",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "Number",
                table: "GoodsRequests",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "Number",
                table: "DailyClosings",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64);
        }
    }
}
