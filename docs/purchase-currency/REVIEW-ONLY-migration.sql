START TRANSACTION;
ALTER TABLE "PurchaseInvoices" ADD "RequiresCurrencySnapshot" boolean NOT NULL DEFAULT FALSE;

CREATE TABLE "PurchaseCurrencySnapshots" (
    "Id" uuid NOT NULL,
    "SdgPerUsd" numeric(18,6) NOT NULL,
    "ExchangeRateId" uuid,
    "Source" integer NOT NULL,
    "CapturedAtUtc" timestamp with time zone NOT NULL,
    "ApprovedByUserId" uuid,
    "Reason" character varying(1000),
    "ClientOperationId" uuid NOT NULL,
    "RequestHash" character varying(64),
    CONSTRAINT "PK_PurchaseCurrencySnapshots" PRIMARY KEY ("Id"),
    CONSTRAINT "CK_PurchaseCurrency_Rate" CHECK ("SdgPerUsd" > 0 AND "SdgPerUsd" <= 1000000000),
    CONSTRAINT "CK_PurchaseCurrency_Source" CHECK (("Source" = 1 AND "ExchangeRateId" IS NOT NULL) OR ("Source" = 2 AND "ApprovedByUserId" IS NOT NULL AND "Reason" IS NOT NULL)),
    CONSTRAINT "FK_PurchaseCurrencySnapshots_ExchangeRates_ExchangeRateId" FOREIGN KEY ("ExchangeRateId") REFERENCES "ExchangeRates" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_PurchaseCurrencySnapshots_PurchaseInvoices_Id" FOREIGN KEY ("Id") REFERENCES "PurchaseInvoices" ("Id") ON DELETE RESTRICT
);

CREATE TABLE "PurchaseCurrencyLines" (
    "Id" uuid NOT NULL,
    "PurchaseCurrencySnapshotId" uuid NOT NULL,
    "PurchaseInvoiceLineId" uuid NOT NULL,
    "Quantity" numeric(18,3) NOT NULL,
    "UnitCostSdg" numeric(18,4) NOT NULL,
    "UnitCostUsd" numeric(28,12) NOT NULL,
    CONSTRAINT "PK_PurchaseCurrencyLines" PRIMARY KEY ("Id"),
    CONSTRAINT "CK_PurchaseCurrencyLine_Values" CHECK ("Quantity" > 0 AND "UnitCostSdg" >= 0 AND "UnitCostUsd" >= 0),
    CONSTRAINT "FK_PurchaseCurrencyLines_PurchaseCurrencySnapshots_PurchaseCur~" FOREIGN KEY ("PurchaseCurrencySnapshotId") REFERENCES "PurchaseCurrencySnapshots" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_PurchaseCurrencyLines_PurchaseInvoiceLines_PurchaseInvoiceL~" FOREIGN KEY ("PurchaseInvoiceLineId") REFERENCES "PurchaseInvoiceLines" ("Id") ON DELETE RESTRICT
);

CREATE INDEX "IX_PurchaseCurrencyLines_PurchaseCurrencySnapshotId" ON "PurchaseCurrencyLines" ("PurchaseCurrencySnapshotId");

CREATE UNIQUE INDEX "IX_PurchaseCurrencyLines_PurchaseInvoiceLineId" ON "PurchaseCurrencyLines" ("PurchaseInvoiceLineId");

CREATE UNIQUE INDEX "IX_PurchaseCurrencySnapshots_ClientOperationId" ON "PurchaseCurrencySnapshots" ("ClientOperationId");

CREATE INDEX "IX_PurchaseCurrencySnapshots_ExchangeRateId" ON "PurchaseCurrencySnapshots" ("ExchangeRateId");

CREATE TRIGGER purchase_currency_header_append_only BEFORE UPDATE OR DELETE OR TRUNCATE ON "PurchaseCurrencySnapshots" FOR EACH STATEMENT EXECUTE FUNCTION market_reject_audit_mutation();

CREATE TRIGGER purchase_currency_line_append_only BEFORE UPDATE OR DELETE OR TRUNCATE ON "PurchaseCurrencyLines" FOR EACH STATEMENT EXECUTE FUNCTION market_reject_audit_mutation();

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261117183224_AddPurchaseCurrencySnapshots', '10.0.14');

COMMIT;
