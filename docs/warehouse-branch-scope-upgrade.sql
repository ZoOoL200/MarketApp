START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261104070357_SeparatePurchaseReceiptAndStockSnapshots') THEN
    ALTER TABLE "PurchaseInvoices" DROP CONSTRAINT "CK_PurchaseInvoices_PostedAt";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261104070357_SeparatePurchaseReceiptAndStockSnapshots') THEN
    ALTER TABLE "PurchaseInvoices" DROP CONSTRAINT "CK_PurchaseInvoices_Status";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261104070357_SeparatePurchaseReceiptAndStockSnapshots') THEN
    ALTER TABLE "StockMovements" ADD "QuantityAfter" numeric(18,3);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261104070357_SeparatePurchaseReceiptAndStockSnapshots') THEN
    ALTER TABLE "StockMovements" ADD "QuantityBefore" numeric(18,3);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261104070357_SeparatePurchaseReceiptAndStockSnapshots') THEN
    ALTER TABLE "PurchaseInvoices" ADD "ReceivedAtUtc" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261104070357_SeparatePurchaseReceiptAndStockSnapshots') THEN
    ALTER TABLE "PurchaseInvoices" ADD "ReceivedByUserId" uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261104070357_SeparatePurchaseReceiptAndStockSnapshots') THEN
    UPDATE "PurchaseInvoices" SET "Status" = 3, "ReceivedAtUtc" = "PostedAtUtc" WHERE "Status" = 2;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261104070357_SeparatePurchaseReceiptAndStockSnapshots') THEN
    ALTER TABLE "StockMovements" ADD CONSTRAINT "CK_StockMovements_BalanceSnapshot" CHECK (("QuantityBefore" IS NULL AND "QuantityAfter" IS NULL) OR ("QuantityBefore" IS NOT NULL AND "QuantityAfter" IS NOT NULL AND "QuantityBefore" >= 0 AND "QuantityAfter" >= 0 AND "QuantityAfter" = "QuantityBefore" + "QuantityChange"));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261104070357_SeparatePurchaseReceiptAndStockSnapshots') THEN
    ALTER TABLE "PurchaseInvoices" ADD CONSTRAINT "CK_PurchaseInvoices_PostedAt" CHECK (("Status" = 1 AND "PostedAtUtc" IS NULL) OR ("Status" IN (2, 3) AND "PostedAtUtc" IS NOT NULL));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261104070357_SeparatePurchaseReceiptAndStockSnapshots') THEN
    ALTER TABLE "PurchaseInvoices" ADD CONSTRAINT "CK_PurchaseInvoices_ReceivedAt" CHECK (("Status" IN (1, 2) AND "ReceivedAtUtc" IS NULL AND "ReceivedByUserId" IS NULL) OR ("Status" = 3 AND "ReceivedAtUtc" IS NOT NULL));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261104070357_SeparatePurchaseReceiptAndStockSnapshots') THEN
    ALTER TABLE "PurchaseInvoices" ADD CONSTRAINT "CK_PurchaseInvoices_Status" CHECK ("Status" IN (1, 2, 3));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261104070357_SeparatePurchaseReceiptAndStockSnapshots') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261104070357_SeparatePurchaseReceiptAndStockSnapshots', '10.0.14');
    END IF;
END $EF$;
COMMIT;
