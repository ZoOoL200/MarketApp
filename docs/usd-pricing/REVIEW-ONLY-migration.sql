START TRANSACTION;
ALTER TABLE "BranchProductPriceHistory" DROP CONSTRAINT "CK_BranchPriceHistory_Source";

ALTER TABLE "StockTransferLines" ADD "BaselineUsd" numeric(28,12);

ALTER TABLE "StockTransferLines" ADD "ExchangeRateId" uuid;

ALTER TABLE "SalesInvoiceLines" ADD "BaselineUsdSnapshot" numeric(28,12);

ALTER TABLE "SalesInvoiceLines" ADD "ExchangeRateIdSnapshot" uuid;

ALTER TABLE "SalesInvoiceLines" ADD "MinimumSellingUsdSnapshot" numeric(28,12);

ALTER TABLE "SalesInvoiceLines" ADD "SdgPerUsdSnapshot" numeric(18,6);

ALTER TABLE "BranchProductPrices" ADD "BaselineUsd" numeric(28,12);

ALTER TABLE "BranchProductPrices" ADD "ExchangeRateId" uuid;

ALTER TABLE "BranchProductPrices" ADD "MinimumSellingUsd" numeric(28,12);

ALTER TABLE "BranchProductPrices" ADD "SdgPerUsd" numeric(18,6);

ALTER TABLE "BranchProductPriceHistory" ADD "BaselineUsd" numeric(28,12);

ALTER TABLE "BranchProductPriceHistory" ADD "ExchangeRateId" uuid;

ALTER TABLE "BranchProductPriceHistory" ADD "MinimumSellingUsd" numeric(28,12);

ALTER TABLE "BranchProductPriceHistory" ADD "SdgPerUsd" numeric(18,6);

CREATE TABLE "UsdPricingActivations" (
    "Id" integer NOT NULL,
    "ClientOperationId" uuid NOT NULL,
    "RequestHash" character varying(64) NOT NULL,
    "PreviewHash" character varying(64) NOT NULL,
    "ExchangeRateId" uuid NOT NULL,
    "ConvertedPrices" integer NOT NULL,
    "ActivatedByUserId" uuid NOT NULL,
    "ActivatedAtUtc" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_UsdPricingActivations" PRIMARY KEY ("Id"),
    CONSTRAINT "CK_UsdActivation_Singleton" CHECK ("Id" = 1),
    CONSTRAINT "FK_UsdPricingActivations_ExchangeRates_ExchangeRateId" FOREIGN KEY ("ExchangeRateId") REFERENCES "ExchangeRates" ("Id") ON DELETE RESTRICT
);

CREATE INDEX "IX_StockTransferLines_ExchangeRateId" ON "StockTransferLines" ("ExchangeRateId");

CREATE INDEX "IX_SalesInvoiceLines_ExchangeRateIdSnapshot" ON "SalesInvoiceLines" ("ExchangeRateIdSnapshot");

CREATE INDEX "IX_BranchProductPrices_ExchangeRateId" ON "BranchProductPrices" ("ExchangeRateId");

ALTER TABLE "BranchProductPrices" ADD CONSTRAINT "CK_UsdPrice_Values" CHECK (("BaselineUsd" IS NULL OR "BaselineUsd" >= 0) AND ("MinimumSellingUsd" IS NULL OR "MinimumSellingUsd" >= 0) AND ("BaselineUsd" IS NULL OR "MinimumSellingUsd" IS NULL OR "MinimumSellingUsd" >= "BaselineUsd") AND ("ExchangeRateId" IS NULL OR "SdgPerUsd" > 0));

CREATE INDEX "IX_BranchProductPriceHistory_ExchangeRateId" ON "BranchProductPriceHistory" ("ExchangeRateId");

ALTER TABLE "BranchProductPriceHistory" ADD CONSTRAINT "CK_BranchPriceHistory_Source" CHECK (("ChangeType" IN (1, 2, 4, 5, 6) AND "StockTransferLineId" IS NULL) OR ("ChangeType" = 3 AND "StockTransferLineId" IS NOT NULL));

CREATE UNIQUE INDEX "IX_UsdPricingActivations_ClientOperationId" ON "UsdPricingActivations" ("ClientOperationId");

CREATE INDEX "IX_UsdPricingActivations_ExchangeRateId" ON "UsdPricingActivations" ("ExchangeRateId");

ALTER TABLE "BranchProductPriceHistory" ADD CONSTRAINT "FK_BranchProductPriceHistory_ExchangeRates_ExchangeRateId" FOREIGN KEY ("ExchangeRateId") REFERENCES "ExchangeRates" ("Id") ON DELETE RESTRICT;

ALTER TABLE "BranchProductPrices" ADD CONSTRAINT "FK_BranchProductPrices_ExchangeRates_ExchangeRateId" FOREIGN KEY ("ExchangeRateId") REFERENCES "ExchangeRates" ("Id") ON DELETE RESTRICT;

ALTER TABLE "SalesInvoiceLines" ADD CONSTRAINT "FK_SalesInvoiceLines_ExchangeRates_ExchangeRateIdSnapshot" FOREIGN KEY ("ExchangeRateIdSnapshot") REFERENCES "ExchangeRates" ("Id") ON DELETE RESTRICT;

ALTER TABLE "StockTransferLines" ADD CONSTRAINT "FK_StockTransferLines_ExchangeRates_ExchangeRateId" FOREIGN KEY ("ExchangeRateId") REFERENCES "ExchangeRates" ("Id") ON DELETE RESTRICT;

CREATE TRIGGER usd_pricing_activation_append_only BEFORE UPDATE OR DELETE OR TRUNCATE ON "UsdPricingActivations" FOR EACH STATEMENT EXECUTE FUNCTION market_reject_audit_mutation();

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261117094531_AddUsdProductPricing', '10.0.14');

COMMIT;
