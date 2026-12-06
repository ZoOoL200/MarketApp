START TRANSACTION;
CREATE TABLE "ExchangeRates" (
    "Id" uuid NOT NULL,
    "ClientOperationId" uuid NOT NULL,
    "RequestHash" character varying(64) NOT NULL,
    "Version" integer NOT NULL,
    "SdgPerUsd" numeric(18,6) NOT NULL,
    "ApprovedAtUtc" timestamp with time zone NOT NULL,
    "ApprovedByUserId" uuid NOT NULL,
    "ApprovedByName" character varying(150) NOT NULL,
    "Reason" character varying(1000) NOT NULL,
    CONSTRAINT "PK_ExchangeRates" PRIMARY KEY ("Id"),
    CONSTRAINT "CK_ExchangeRate_Positive" CHECK ("SdgPerUsd" > 0 AND "SdgPerUsd" <= 1000000000)
);

CREATE TABLE "ExchangeRateStates" (
    "Id" integer NOT NULL,
    "CurrentRateId" uuid,
    "Version" integer NOT NULL,
    CONSTRAINT "PK_ExchangeRateStates" PRIMARY KEY ("Id"),
    CONSTRAINT "CK_ExchangeRateState_Singleton" CHECK ("Id" = 1),
    CONSTRAINT "FK_ExchangeRateStates_ExchangeRates_CurrentRateId" FOREIGN KEY ("CurrentRateId") REFERENCES "ExchangeRates" ("Id") ON DELETE RESTRICT
);

INSERT INTO "ExchangeRateStates" ("Id", "CurrentRateId", "Version")
VALUES (1, NULL, 0);

CREATE INDEX "IX_ExchangeRates_ApprovedAtUtc" ON "ExchangeRates" ("ApprovedAtUtc");

CREATE UNIQUE INDEX "IX_ExchangeRates_ClientOperationId" ON "ExchangeRates" ("ClientOperationId");

CREATE UNIQUE INDEX "IX_ExchangeRates_Version" ON "ExchangeRates" ("Version");

CREATE INDEX "IX_ExchangeRateStates_CurrentRateId" ON "ExchangeRateStates" ("CurrentRateId");

CREATE TRIGGER exchange_rates_append_only
BEFORE UPDATE OR DELETE OR TRUNCATE ON "ExchangeRates"
FOR EACH STATEMENT EXECUTE FUNCTION market_reject_audit_mutation();

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261108074556_AddExchangeRateApprovals', '10.0.14');

COMMIT;
