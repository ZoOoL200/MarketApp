START TRANSACTION;
ALTER TABLE "BranchExpenses" DROP CONSTRAINT "CK_BranchExpense_Category";

CREATE TABLE "BranchFinanceAccounts" (
    "BranchId" uuid NOT NULL,
    "ManagerUserId" uuid NOT NULL,
    "StartUtc" timestamp with time zone NOT NULL,
    "ThroughUtc" timestamp with time zone NOT NULL,
    "CumulativeNetSdg" numeric(24,4) NOT NULL,
    "EntitlementSdg" numeric(24,4) NOT NULL,
    "AvailableSdg" numeric(24,4) NOT NULL,
    "Sequence" integer NOT NULL,
    "Version" integer NOT NULL,
    CONSTRAINT "PK_BranchFinanceAccounts" PRIMARY KEY ("BranchId"),
    CONSTRAINT "FK_BranchFinanceAccounts_Branches_BranchId" FOREIGN KEY ("BranchId") REFERENCES "Branches" ("Id") ON DELETE RESTRICT
);

CREATE TABLE "ManagerLedgerEntries" (
    "Id" uuid NOT NULL,
    "ClientOperationId" uuid NOT NULL,
    "RequestHash" character varying(64) NOT NULL,
    "BranchId" uuid NOT NULL,
    "ManagerUserId" uuid NOT NULL,
    "Sequence" integer NOT NULL,
    "Kind" character varying(20) NOT NULL,
    "ChangeSdg" numeric(24,4) NOT NULL,
    "AvailableAfterSdg" numeric(24,4) NOT NULL,
    "EntitlementSdg" numeric(24,4) NOT NULL,
    "CumulativeNetSdg" numeric(24,4) NOT NULL,
    "ThroughUtc" timestamp with time zone NOT NULL,
    "ReversesEntryId" uuid,
    "CreatedByUserId" uuid NOT NULL,
    "CreatedAtUtc" timestamp with time zone NOT NULL,
    "Reason" character varying(1000) NOT NULL,
    "Reference" character varying(150),
    CONSTRAINT "PK_ManagerLedgerEntries" PRIMARY KEY ("Id"),
    CONSTRAINT "CK_ManagerLedger_Kind" CHECK (("Kind" = 'Settlement' AND "ReversesEntryId" IS NULL) OR ("Kind" = 'Payment' AND "ChangeSdg" < 0 AND "ReversesEntryId" IS NULL) OR ("Kind" = 'Reversal' AND "ChangeSdg" > 0 AND "ReversesEntryId" IS NOT NULL)),
    CONSTRAINT "FK_ManagerLedgerEntries_BranchFinanceAccounts_BranchId" FOREIGN KEY ("BranchId") REFERENCES "BranchFinanceAccounts" ("BranchId") ON DELETE RESTRICT,
    CONSTRAINT "FK_ManagerLedgerEntries_ManagerLedgerEntries_ReversesEntryId" FOREIGN KEY ("ReversesEntryId") REFERENCES "ManagerLedgerEntries" ("Id") ON DELETE RESTRICT
);

ALTER TABLE "BranchExpenses" ADD CONSTRAINT "CK_BranchExpense_Category" CHECK ("Category" IN ('Salary','Rent','Other'));

CREATE INDEX "IX_BranchFinanceAccounts_ManagerUserId" ON "BranchFinanceAccounts" ("ManagerUserId");

CREATE UNIQUE INDEX "IX_ManagerLedgerEntries_BranchId_Sequence" ON "ManagerLedgerEntries" ("BranchId", "Sequence");

CREATE UNIQUE INDEX "IX_ManagerLedgerEntries_ClientOperationId" ON "ManagerLedgerEntries" ("ClientOperationId");

CREATE INDEX "IX_ManagerLedgerEntries_ManagerUserId_CreatedAtUtc" ON "ManagerLedgerEntries" ("ManagerUserId", "CreatedAtUtc");

CREATE UNIQUE INDEX "IX_ManagerLedgerEntries_ReversesEntryId" ON "ManagerLedgerEntries" ("ReversesEntryId");

CREATE TRIGGER manager_ledger_append_only
BEFORE UPDATE OR DELETE OR TRUNCATE ON "ManagerLedgerEntries"
FOR EACH STATEMENT EXECUTE FUNCTION market_reject_audit_mutation();

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261107142304_AddManagerEntitlementLedger', '10.0.14');

COMMIT;
