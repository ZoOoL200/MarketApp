# Verification — 2026-11-17

Baseline: public commit 428259cee6616936dd169dd1f1ba7c1de1358267 plus the delivered Design, Monitoring, corrected monitoring.css, Finance Ledger, Exchange Rates and USD Pricing (Nov 17) packages. This is an incremental patch on the last delivered USD Pricing package.

.NET SDK 10.0.403, EF tool 10.0.14. Final Release solution build: zero warnings, zero errors.

Initial full-suite run: 272 passed, three failed, nine PostgreSQL-dependent tests skipped. The failures all exposed the same new manual-approval persistence issue: EF attached generated-key snapshot children as updates, rejected correctly by the append-only guard. Fixed by explicitly adding the new snapshot graph; the guard remains intact. Rebuilt and reran all purchase-currency API tests: 14 passed, one PostgreSQL-dependent test skipped, zero failures. Across these runs, 275 distinct tests passed: API 188, Application 16, Photos 15, Web 56. Nine PostgreSQL-dependent tests remain unverified here.

Coverage: current-rate capture; old invoice waiting for finance; idempotent approval including retry after receipt; changed request rejection; historical and current-rate independence; old invoices untouched; future-date and invalid-rate rejection; permission separation; audit redaction; immutable evidence; role-specific notification links; subprecision rollback; financial-only navigation; pending/legacy/captured rendering; purchasing cannot post pending invoices.

Migration: 20261117183224_AddPurchaseCurrencySnapshots. Generated without a live database connection. PostgreSQL review SQL generated and EF pending-model check passed. Up adds evidence tables and a false-by-default flag on existing invoices; it does not convert historical invoices. Append-only triggers use the Monitoring migration's existing function. Down refuses removal once purchase currency is in use.

Package verification: clean-baseline git apply check, actual application, byte comparison against all FullFiles, reverse applicability check and git whitespace check.

Limitations: PostgreSQL migrations/triggers and concurrency were not executed against a live database; Windows PowerShell installer execution and browser/device visual QA were not performed here. SQLite/HTML-render tests do not establish those results. Complete ACCEPTANCE-AR.md before deployment. No remote push, database update or deployment was performed.
