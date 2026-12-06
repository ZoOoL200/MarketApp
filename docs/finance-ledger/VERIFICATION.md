# Verification — 2026-11-07

- Release build of MarketApp.slnx with .NET SDK 10.0.403: **0 errors, 0 warnings**.
- Full selected test suite: **209 passed, 0 failed, 6 skipped; 215 total**.
  - API: 145 passed, 6 PostgreSQL-only skipped.
  - Application: 16 passed.
  - Photos: 15 passed.
  - Web: 33 passed, including rendered financial balance and owner/finance/manager controls.
- New integration coverage: one-third after expenses, SDG balance, payment not a second expense, idempotent retries, rejected overpayment, stale account version, exact once-only reversal, late-return correction after payment, loss carry, retroactive expense invalidation, authorization, append-only EF guard, audit/outbox, dual-role manager salary rejection, branch-charged rent.
- EF Core reports no pending model changes after AddManagerEntitlementLedger.
- PostgreSQL migration SQL generated for review; it adds two tables, indexes, an append-only trigger and permits branch-charged Rent. No existing business rows are rewritten or moved.
- Patch compatibility is checked against the delivered monitoring + design baseline. The monitoring.css correction is outside this patch and remains unchanged.

## Not verified here

A PostgreSQL server was not available. The six PostgreSQL-only tests, including simultaneous manager payments, were not executed. The PostgreSQL migration and trigger were generated/reviewed but not executed against a live database. Run the PostgreSQL suite against a disposable database before staging deployment. No external database, Supabase, Render, user repository branch or secrets were changed.

Windows PowerShell installation/migration commands were reviewed but not executed on Windows. Full browser/device acceptance is deferred at the user's request. Server-rendered UI tests are not a substitute for that acceptance.

To test against disposable PostgreSQL locally, set MARKETAPP_TEST_POSTGRES privately, then run tools/Verify-MarketApp.ps1 -WithPostgres. Do not point this at a live/staging operational database: tests create and remove isolated test schemas and require sufficient permissions. Without the switch, the script uses SQLite and reports the six skipped tests.
