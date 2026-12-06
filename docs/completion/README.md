> **4 November update:** if you applied the warehouse/branch scope package, follow [scope-update.md](scope-update.md). That package includes a required migration and supersedes the older purchase/transfer rules below.

# MarketApp API and Web update — 30 October 2026

Based on GitHub master `772b1eb60613ad7641488983fe2613e868b2c401`.
This updates the existing API, Application, Infrastructure and Web projects in the same solution. It does not create another application or change your hosting/database automatically.

## What is included

| Area | Delivered behavior |
|---|---|
| Arabic management portal | RTL layout, responsive grids and scrollable tables; role-specific navigation |
| Accounts | All five management roles can log in; seller-only accounts use the seller client. Own-profile endpoint, email confirmation and password reset links |
| Purchasing | PurchasingManager creates suppliers and purchase invoices and posts invoices; Stakeholder can review |
| Transfers | WarehouseOperator prepares and ships; assigned BranchManager receives. Return request and physical source return remain separate actions |
| Pricing | Stakeholder changes baseline; finance sets the recommendation; assigned managers can read it. Revision checks and price history |
| Sales | Online branch-manager sale entry; sale lists, details, partial/full healthy returns; immutable request IDs for retries |
| Expenses | Branch Salary/Other; separate Stakeholder Rent/Other ledger; void with reason |
| Reports | Branch profit and stakeholder profit, with branch/date filters and missing-cost warnings |
| Inventory | Scoped quantities and movement history; stakeholder adjustments and missing opening-cost entry |
| Users | Administrator creates stakeholders; stakeholder creates staff; branch assignments and operational-role changes |
| Security | Server-side web tokens, branch filtering before pagination, destination assignment enforced even on multi-role users |
| Maintenance | .NET packages updated to 10.0.14; Web included in solution builds; web health endpoint and Dockerfile.Web |

Existing profit, stock valuation, transfer-price revision, photo storage and offline API rules are preserved. No FIFO was added. The existing weighted-average inventory purchase cost remains the purchase-cost source for sale snapshots; baseline/minimum prices are separate. The desktop/offline client itself is a separate future project.

## Apply in Visual Studio

1. Save all files. Commit your current tracked changes. Keep a normal database backup as part of your deployment practice.
2. Extract the update ZIP into a separate folder, for example `C:\Users\Admin\Downloads\MarketApp-Update`.
3. Open the Visual Studio **Terminal**, choose **PowerShell**, and move to your existing repository folder containing `MarketApp.sln`.
4. Run, adjusting the extracted folder path:

```powershell
& "$HOME\Downloads\MarketApp-Update\Apply-MarketApp-Update.ps1"
```

The script validates the patch, refuses conflicting/unsaved tracked edits, creates a local update branch, applies the patch, builds and runs tests. It does not commit, push, run migrations or deploy. It checks all native command exit codes.

If Windows blocks the downloaded script, inspect its text, then use `Unblock-File` on that script only. If your execution policy still prohibits scripts, run the reviewed file once with `powershell -NoProfile -ExecutionPolicy Bypass -File "...\Apply-MarketApp-Update.ps1"`; this does not change your machine-wide policy.

**The October 30 package alone required no new migration. The November 4 scope package DOES require its included migration.** Your database must already have the migrations in the base repository. Do not run Add-Migration for this package. If `git apply --check` fails, stop and share the error; do not force it or replace your repository.

## Start locally

The development Web configuration now points to the local API by default.
Existing user-secrets/environment settings can override it, so verify those settings too.

```powershell
# Terminal 1: existing API configuration and local test database
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project src/MarketApp.Api --launch-profile https

# Terminal 2: management Web
$env:MarketApi__BaseUrl = "https://localhost:7126/"
dotnet run --project src/MarketApp.Web --launch-profile https
```

Use the actual HTTPS addresses printed by your launch profiles if they differ. Trust the local development certificate with `dotnet dev-certs https --trust` if needed.

For clickable account emails, set this **on the API**, using your existing API user-secrets:

```powershell
dotnet user-secrets set "WebApp:PublicUrl" "https://localhost:7244/" --project src/MarketApp.Api
```

The API's existing email provider must also be configured. In staging, `WebApp__PublicUrl` must be the real HTTPS Web URL, not localhost. Missing configuration preserves the old raw-token email format for compatibility. Email confirmation uses a confirmation button after opening the link; password recovery requires a previously verified email. Resetting a password invalidates existing API sessions.

Users with only Stakeholder can review purchasing/transfers but cannot perform those operational actions. Use SystemAdmin to assign PurchasingManager/WarehouseOperator to a stakeholder when that same person also performs those jobs. Existing users are not silently promoted. A receiving manager also needs a destination branch assignment.

## Verify before deployment

See [acceptance.md](acceptance.md), [endpoint tables](../api/reference.md), [request examples and enum values](../api/requests-and-values.md), and [workflow diagrams](../api/usage-guide.md).

The automated suite uses isolated SQLite by default. Five tests require PostgreSQL; a normal green run with five skips does not validate PostgreSQL concurrency. To run those, use a **separate disposable test database**, set `MARKETAPP_TEST_POSTGRES` privately in your terminal, then run:

```powershell
.\tools\Verify-MarketApp.ps1 -WithPostgres
```

Never point tests at staging or business data. Tests create/drop their own schemas but still require database permissions. Use the test output to verify there are zero skipped tests.

## Hosting later

Deploy API and Web as separate services built from this same repository. Use `Dockerfile` for API, `Dockerfile.Web` for Web. Set `MarketApi__BaseUrl` on Web and `WebApp__PublicUrl` on API. Do not put database, JWT, S3 or email secrets in the Web project.

Web requires HTTPS, WebSocket/SignalR support, and a trusted reverse proxy. If TLS is terminated by a proxy, set `ReverseProxy__KnownProxies__0` to its actual upstream IP and confirm HTTPS recognition. Only forwarded scheme is accepted from explicitly trusted/loopback proxies; do not enable blanket trust. Platform-specific proxy addresses must be verified on your hosting service before deployment. The existing API proxy configuration is unchanged.

The current web session store is in-memory: use **one Web instance**. Restarts cause users to log in again. Multiple replicas require shared sessions and Data Protection configuration before enabling scaling. Free-host sleeping/restarts may disconnect active Blazor sessions.

Health checks: Web `/health/live`; API `/health/live` and authenticated readiness endpoint. These changes have not been deployed to Render or applied to Supabase.

After acceptance: review `git diff`, commit to the update branch, merge through your normal Git workflow, and deploy to staging first. Do not merge merely because compilation succeeded.
