# Verification — 2026-11-19

Baseline: public scope commit 428259cee6616936dd169dd1f1ba7c1de1358267 plus delivered Design, Monitoring (corrected monitoring.css), Finance Ledger, Exchange Rates, USD Pricing and Purchase Currency packages. This patch contains only the additional bulk-pricing changes.

.NET SDK 10.0.403; EF tooling/runtime packages 10.0.14. Release solution build: 0 warnings, 0 errors.

Initial targeted run found a query-translation failure in the financial scope-options endpoint. Replaced the record constructor projection before SQL Distinct/OrderBy with an anonymous projection and mapped the records after materialization. The final full-suite run after this fix passed.

Model check: no changes since last migration. PostgreSQL SQL generated from AddPurchaseCurrencySnapshots to AddBulkPriceChanges and reviewed. New migration: 20261119102906_AddBulkPriceChanges. It creates one table/indexes, an append-only trigger and guarded rollback. No database connection/migration was used for code generation.

Tests use isolated SQLite unless MARKETAPP_TEST_POSTGRES is explicitly configured to a disposable PostgreSQL test database. Concurrency/PostgreSQL-specific tests are skipped here. No Windows PowerShell execution, real PostgreSQL migration/trigger execution, browser visual layout, or Render/Supabase deployment was performed. Manual acceptance remains required before deployment.

## Final full-suite results

| Project | Passed | Failed | Skipped |
|---|---:|---:|---:|
| Application | 16 | 0 | 0 |
| Photos | 15 | 0 | 0 |
| API | 212 | 0 | 10 |
| Web | 64 | 0 | 0 |
| Total | 307 | 0 | 10 |

Coverage includes authorization, preview without writes, category/branch intersection, inactive exclusion, fixed and percentage adjustment, missing baseline, no-op rejection, stale rate/revision/membership, full-batch rejection below the floor, persistent protection alert, immutable receipts, replay without repeated percentage increases, unchanged historical sales/stock, and read-only web rendering. PostgreSQL concurrent approval test is included but skipped in this environment.

Package verification: patch check and actual apply on a clean baseline; resulting files byte-compared against FullFiles; reverse applicability checked for already-applied detection. Git whitespace check passed. FullFiles are for review, not manual copying over a different version.
