# Admin Web App — Batch 2: owner dashboard and approvals inbox

Design screens: «الرئيسية» and «صندوق الموافقات» of `Admin Web App.dc.html` (owner role).

## Approvals inbox (`/approvals`, FinanceManager — the owner holds it)
One list of everything waiting for a decision, read from the existing API:

| Tab | Source | Decision on this screen |
|---|---|---|
| السحوبات | `GET api/withdrawals?Status=Pending` | اعتماد (`approve`; above the manager's balance it asks to confirm an advance, `AllowAdvance`) · رفض with a reason |
| الإقفالات | `GET api/daily-closings?Status=Submitted` | اعتماد (`confirm`, optional note) · إرجاع للعدّ with a reason (`return`) |
| طلبات البضاعة | `GET api/goods-requests?status=Open` | اعتماد وتجهيز شحنة → new transfer from the central store, prefilled; saving it fulfils the request · رفض with a reason |
| التحويلات | `GET api/transfer-reviews/finance` | opens «اعتماد التحويلات» (prices in USD are entered there) |
| المشتريات | `GET api/finance/purchase-costs?PendingOnly=true` | opens the purchase review |

If one source fails, the others still show and a warning names the missing one.

## Owner dashboard (`/` for the owner)
KPIs: today's net sales (SDG, ≈ USD at the approved rate), invoices and average, pending approvals by kind, connected branches (cashier registers).
Cards: sales of the last 7 days (net, all branches), branches today (connection, last sync, sales), first four pending approvals.
Sources: `api/sales-reports/{branch}?period=month`, `api/registers`, `api/finance/exchange-rates/current`, the inbox above.
The existing profit summary stays under the dashboard.

## Not in this batch
- «نقص في الفروع» (low stock) card: needs a low-stock query; comes with the stock batch.
- «استلام بفرق» (receipt with a difference) as an approval: the API records shortages and damage on receipt without an owner decision, so there is nothing to approve yet. Pending decision.
- Other roles keep their current home page until their batch.

## Verification
`dotnet test tests/MarketApp.Web.Tests`: 99 passed (5 new for this batch).
