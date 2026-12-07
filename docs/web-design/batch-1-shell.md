# Admin Web App — Batch 1: design tokens and shell

Source: Ahmed's Claude Design files `Admin Web App.dc.html`, `Admin Web App Dark.dc.html`, `Design System.dc.html` (v0.1).

## What changed
- `wwwroot/css/wa-tokens.css`: the design-system colours (light and dark), fonts and status colours as `--wa-*` variables. The old `--market-*` variables now point at them, so pages that are not redesigned yet already use the brand palette.
- `wwwroot/css/wa-shell.css`: sidebar (green #0A3D1C, 248px), top bar (breadcrumb, `$1 = … ج.س` rate chip, notifications, dark-mode toggle, avatar), mobile bottom bar (4 destinations, under 640px), drawer under 1080px, and shared components for the next batches (`wa-btn`, `wa-card`, `wa-kpi`, `wa-pill`, `wa-tabs`, `wa-seg`, `wa-table`, `wa-field`, `wa-alert`).
- `Services/AdminNavigation.cs`: the sidebar sections of the design per role. Design role → app role: owner = Stakeholder, manager = BranchManager, keeper = WarehouseOperator, accountant = FinanceManager, purchasing = PurchasingManager, auditor = SystemAuditor.
  Every link is filtered by `PortalNavigation` (the same role lists as the pages), and every page that exists today and is not in the design yet stays reachable under «أقسام أخرى».
- Design screens without their own page yet point to the closest existing page until their batch lands: صندوق الموافقات → branch-requests, طلباتي → manager-ledger, الإقفالات والتوريد → finance-reports, استلام المشتريات → purchase-invoices.
- Account pages (login, forgot/reset password, confirm email) use the tokens and the full logo.
- Fonts: Noto Kufi Arabic, Noto Sans Arabic, IBM Plex Mono and Material Symbols Outlined from Google Fonts (as in the design). Self-hosting them is a possible follow-up if branch connections are slow.
- Page titles say «ود الاستاذ» instead of «ماركت».

## Not changed
No API, business rule or authorization change. Page content is unchanged; each screen is redesigned in its own batch.

## Verification
- `dotnet build src/MarketApp.Web` succeeds.
- `dotnet test tests/MarketApp.Web.Tests`: 94 passed (13 new shell/navigation tests).
- Visual check by rendering the shell (owner light/dark, manager on 390px, drawer open) against the design screenshots.
