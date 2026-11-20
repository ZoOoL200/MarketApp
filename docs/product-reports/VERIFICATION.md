# Verification — 2026-11-20

Baseline: delivered Bulk Pricing package, reconstructed local commit `6cba1563a77143e9190e71276faba40112da0d02`. The installer checks patch compatibility rather than requiring this local-only commit ID.

- .NET SDK 10.0.403, Linux.
- Release solution build: 0 errors, 0 warnings.
- Complete solution tests: **332 passed, 0 failed, 10 skipped**.
  - API: 229 passed, 10 skipped.
  - Application: 16 passed.
  - Photos: 15 passed.
  - Web: 72 passed.
- New report tests: 17 API + 8 Web passed.
- Coverage includes role gates on all three endpoints, dynamic branch assignments, omission of financial fields from manager JSON, global financial scope, pagination totals, branch-only expenses, expense-only branches, voided expenses, returns across periods, sale-time values after exchange-rate changes, unknown costs, current classification with inactive products/branches, clipped calendar periods, leap years, invalid ranges and unchanged sales profit after manager payment.
- Web tests check role navigation and initial page rendering with API stubs. They are not browser layout or click-through tests.
- No new migration, model or database schema change. No live database was accessed, migrated, or modified.
- The ten skipped tests require an explicitly configured disposable PostgreSQL database. SQLite tests do not verify PostgreSQL concurrency or live report query performance.
- Windows PowerShell installation and real browser/mobile dark/light acceptance remain user-side checks, listed in ACCEPTANCE-AR.md.

Packaging verification: patch apply-check on the clean delivered baseline, application and reverse-check, FullFiles byte comparison and SHA-256 manifest validation. No secrets or deployment configuration are included. No remote commits, push, merge or deployment performed.
