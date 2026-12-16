# Trial deployment: Render + Supabase

For the **trial period only**. Later the same two Docker images move to a paid host: only the environment variables change. Nothing in the code is specific to Render or Supabase except two optional settings (`ReverseProxy:UseRenderClientIp`, Supabase's S3 URL).

## Pieces

| Piece | Where | Notes |
|---|---|---|
| Database | Supabase PostgreSQL (new project, Frankfurt `eu-central-1`) | Connect through the **Session pooler** (IPv4, port 5432): Render cannot use Supabase's direct IPv6 host |
| API | Render Web Service, `Dockerfile`, Free plan for the trial (sleeps when idle; switch to Starter before real use) | Health check `/health/live`; deploy by hand (`autoDeploy: false`) |
| Web | Render Web Service, `Dockerfile.Web`, Free plan | Sessions are kept in memory: one instance only, and a restart signs users out |
| Photos | Supabase Storage bucket `product-photos` (private) via S3 API | Render's disk is wiped on every deploy, so photos must not use `Local` |
| Cashier | Windows app on each branch PC | First run: `MarketApp.Cashier.exe https://<api>.onrender.com/` (saved afterwards) |
| Email | none | A forgotten password is replaced by a one-time code from the owner or system admin |

## Steps (who does what)

1. **You:** create the Supabase project (Frankfurt) and keep its database password. Create a **private** Storage bucket `product-photos` and an S3 access key (Project settings > Storage > S3 connection).
2. **You:** run `tools\New-DeploymentSecrets.ps1` on your PC. It writes `deployment-secrets.txt` (JWT key, certificate and its password).
3. **Claude:** produces the schema script (`dotnet ef migrations script --idempotent`) from the release you will deploy. Review it, then run it in the Supabase SQL editor on the empty database.
4. **You:** in Render choose New > Blueprint and select this repository (`render.yaml`). Render asks for every `sync: false` value:
   - `ConnectionStrings__MarketDatabase`: `Host=<pooler host>;Port=5432;Database=postgres;Username=postgres.<project-ref>;Password=<db password>;SSL Mode=Require;Trust Server Certificate=true`
   - `Jwt__SigningKeyBase64`, `DataProtection__CertificateBase64`, `DataProtection__CertificatePassword`: from `deployment-secrets.txt`
   - `AllowedHosts`: the API host name only; `Cors__AllowedOrigins__0`: the web URL without a trailing slash
   - `PhotoStorage__ServiceUrl`, `__AccessKeyId`, `__SecretAccessKey`: from Supabase
   - Web: `MarketApi__BaseUrl` = the API URL with a trailing slash
   Delete `deployment-secrets.txt` after copying.
5. **First account**: the API creates the first SystemAdmin by itself at start-up when none exists, from `BootstrapSystemAdmin__UserName` and `BootstrapSystemAdmin__Password` (set in the Render dashboard, never in Git). Sign in with it, then create the owner and everyone else inside the app. After the first sign-in change that password from the Account page.
6. **Smoke test (Claude):** `/health/live`, login, create a product with a photo, a sale and a return on a test branch, then delete nothing: test data is removed by recreating the empty database before the opening balances.

## Each later release

1. Merge to master. 2. Generate and read the SQL for the new migrations. 3. Take a `pg_dump` backup. 4. Apply the SQL. 5. Deploy the API, then the Web, from the Render dashboard (Manual Deploy). A bad release is undone with Render's **Rollback**; the database is never rolled back after sales exist, it is corrected with documents.

## Backups

The Supabase free plan has no restorable backups. Schedule `pg_dump` daily on your PC (Windows Task Scheduler), keep the last 30, copy the Storage bucket weekly (`rclone`), and test one restore into a local database before go-live.
