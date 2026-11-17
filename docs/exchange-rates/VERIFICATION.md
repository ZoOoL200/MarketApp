# Verification — 2026-11-08

- .NET SDK 10.0.403 Release solution build: 0 errors, 0 warnings.
- Full selected test suite: **228 passed, 0 failed, 7 skipped; 235 total**.
  - API: 158 passed, 7 PostgreSQL-only skipped.
  - Application: 16 passed.
  - Photos: 15 passed.
  - Web: 39 passed.
- New coverage: unset initial rate, successive approvals and history, exact retries, reused IDs with different payloads, stale version, invalid values/precision, private financial permissions, audit value omission, immutable EF guard, idempotent notification delivery and role-specific links, preserved existing prices/invoices/manager entitlement, navigation and rendered unset-state warning.
- Added PostgreSQL concurrency test: simultaneous approvals using the same version permit exactly one winner. This test was not executed here.
- Migration generated: AddExchangeRateApprovals. API rebuilt after adding its append-only trigger; no errors/warnings. EF reports no pending model changes.
- Generated PostgreSQL review SQL adds two tables, their indexes and FK, one empty state row and the ExchangeRates append-only trigger. No live database migration was executed.
- The installer patch was applied to a clean copy of the previously delivered finance-ledger baseline and its resulting files compared with this source.

## Remaining verification before deployment

A PostgreSQL server was not available. All seven PostgreSQL-only tests were skipped, including rate approval concurrency. Trigger enforcement and migration execution must be verified on disposable PostgreSQL, then the intended environment with a backup and reviewed deployment procedure. With MARKETAPP_TEST_POSTGRES set privately to a disposable test database, tools/Verify-MarketApp.ps1 -WithPostgres runs that suite. Never use an operational database for these tests.

Windows PowerShell scripts were reviewed but not executed on Windows. Full browser/device acceptance is deferred at the user's request. Rendered component tests do not replace browser acceptance. No Supabase/Render/user database was modified, no push or deployment performed.

## Deliberate scope

This is the exchange-rate approval registry, not the completed USD product-pricing conversion. ProductPricingConnected remains false. Approval does not recalculate purchase/sales/transfer prices or historical invoices, nor revalue manager SDG entitlement. The page explains this limitation. Product/USD integration, minimum-price enforcement against USD references, and category/global repricing remain for the next package.
