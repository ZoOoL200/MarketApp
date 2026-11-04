# Verification record — 4 November 2026

Incremental update on the delivered October 30 baseline, originally based on GitHub master `772b1eb60613ad7641488983fe2613e868b2c401`.

| Check | Result |
|---|---|
| Full Release solution build | Succeeded; zero warnings/errors |
| API tests | 123 passed; 5 PostgreSQL-dependent tests skipped |
| Application tests | 16 passed |
| Photo tests | 15 passed |
| Web component/client tests | 18 passed |
| Total | 172 passed; 5 skipped; 0 failed |
| Receipt response follow-up | Passed after adding receipt audit fields to immediate response |
| EF model consistency | No pending model changes |
| Migration | Included; generated PostgreSQL upgrade SQL; legacy Posted-to-Received data conversion tested on SQLite |
| Endpoint reference | 96 operations from current OpenAPI metadata |

Tests cover purchase submission without stock changes, exclusive warehouse receipt, repeated receipt without double credit, product creation by purchasing, central-only purchases, branch/warehouse isolation, direct cross-branch rejection even for a manager assigned to both branches, two-stage routing through central, internal transfers without baseline changes, physical returns, salary scoping, branch stock/location operations, and before/after snapshots for purchase/sale/return/transfer/adjustment.

Component tests verify purchasing-only users do not see or request stock, receipt buttons follow role/state, managers' branch names use their assignments, and movement columns preserve unknown legacy values. Tests render components in process; they are not browser interaction tests.

Not executed here: the full migration against PostgreSQL, the five PostgreSQL-dependent tests, real browser/SignalR interactions, live email/S3, or PowerShell installation on Windows. No staging service or real business database was modified. Test locally with a backup, then use a disposable PostgreSQL test database for the skipped checks before deployment. The ZIP installer runs build/tests on your machine.

Skipped PostgreSQL tests: concurrent returns, concurrent duplicate offline sync, real JWT login/logout revocation, refresh-token reuse revocation, and concurrent sales overselling.

---

## Historical October 30 verification

# Verification record — 30 October 2026

Base: `772b1eb60613ad7641488983fe2613e868b2c401`.

| Check | Result |
|---|---|
| Full solution build | Succeeded, zero warnings and errors |
| API tests | 115 passed; 5 PostgreSQL-only tests skipped |
| Application tests | 16 passed |
| Photo tests | 15 passed |
| Web component/client tests | 12 passed |
| Total automated results | 158 passed, 5 skipped, 0 failed |
| Endpoint reference | 94 operations exported from updated OpenAPI metadata |
| Database schema | No migrations/schema changes introduced |

Web tests verify in-process rendering for the new screens, session invalidation, role navigation and absence of automatic retries for uncertain writes. Email tests verify that generated confirmation/reset links round-trip their tokens and reset tokens cannot be reused.

Not verified here: five PostgreSQL-dependent tests, actual desktop/mobile browser layout and interactive SignalR behavior, live email delivery, current Supabase/S3/Render configuration, or deployment. No staging services or business databases were modified. Run the acceptance checklist with your test accounts before production.

Skipped PostgreSQL tests: concurrent returns, concurrent duplicate offline sync, real JWT login/logout session revocation, refresh-token reuse revocation, concurrent sales overselling. Use the dedicated test database instructions in README.md.
