START TRANSACTION;
CREATE TABLE "BulkPriceChanges" (
    "Id" uuid NOT NULL,
    "AppliedByUserId" uuid NOT NULL,
    "AppliedAtUtc" timestamp with time zone NOT NULL,
    "ExchangeRateId" uuid NOT NULL,
    "RequestHash" character varying(64) NOT NULL,
    "PreviewHash" character varying(64) NOT NULL,
    "MatchedCount" integer NOT NULL,
    "ChangedCount" integer NOT NULL,
    "Reason" character varying(400) NOT NULL,
    "ResultJson" text NOT NULL,
    CONSTRAINT "PK_BulkPriceChanges" PRIMARY KEY ("Id"),
    CONSTRAINT "CK_BulkPriceChange_Counts" CHECK ("ChangedCount" > 0 AND "MatchedCount" >= "ChangedCount" AND "MatchedCount" <= 5000),
    CONSTRAINT "FK_BulkPriceChanges_ExchangeRates_ExchangeRateId" FOREIGN KEY ("ExchangeRateId") REFERENCES "ExchangeRates" ("Id") ON DELETE RESTRICT
);

CREATE INDEX "IX_BulkPriceChanges_AppliedAtUtc" ON "BulkPriceChanges" ("AppliedAtUtc");

CREATE INDEX "IX_BulkPriceChanges_ExchangeRateId" ON "BulkPriceChanges" ("ExchangeRateId");

CREATE TRIGGER bulk_price_change_append_only BEFORE UPDATE OR DELETE OR TRUNCATE ON "BulkPriceChanges" FOR EACH STATEMENT EXECUTE FUNCTION market_reject_audit_mutation();

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261119102906_AddBulkPriceChanges', '10.0.14');

COMMIT;
