# Verification — 2026-11-17

Baseline: public commit 428259cee6616936dd169dd1f1ba7c1de1358267 plus the delivered Design (Nov 5), Monitoring (Nov 6), corrected monitoring.css, Finance Ledger (Nov 7), and Exchange Rates (Nov 8) packages. This patch is incremental on that baseline; the installer checks compatibility and refuses to force mismatches.

Runtime: .NET SDK 10.0.403, EF tool 10.0.14. Release solution build succeeded with zero warnings and zero errors.

Test execution: initial full solution run had 250 passed, eight PostgreSQL-dependent skipped, and one test assertion failure. The assertion used the fixture's single-stock helper after adding a second inventory location. It was corrected to assert the destination location explicitly; no production logic was changed to satisfy it. All USD tests were then rebuilt and rerun successfully. Across these runs, 251 distinct tests passed (API 174, Application 16, Photos 15, Web 46); eight remain skipped.

Coverage includes activation freshness/idempotency, financial role isolation, old sale/entitlement preservation, FX rollback on overflow, sales/returns snapshots, stale catalog rejection, below-floor alerts without stock changes, finance edits, USD transfer agreement across FX, legacy transfer receipt, offline reconciliation against original currency history, manager SDG input conversion, and role-appropriate notification links.

Migration: 20261117094531_AddUsdProductPricing. Generated without connecting to a live database. PostgreSQL SQL generated for review; EF reports no pending model changes. Up adds nullable currency fields and singleton activation evidence without rewriting business data. Down refuses deletion if activation exists. The activation append-only trigger uses the function introduced by the Monitoring migration.

Not verified here: live PostgreSQL migration/trigger execution and concurrent transaction tests, Windows execution of the PowerShell installer, browser/device visual QA, or the user's real data. SQLite tests do not prove PostgreSQL behavior. Complete ACCEPTANCE-AR.md before deployment. No database was migrated and no remote commit, push, or deployment was performed.

Package validation: git apply --check on a clean reconstructed baseline, actual application, byte comparison against FullFiles, and reverse application check. The patch contains only this update, not a replacement application.
