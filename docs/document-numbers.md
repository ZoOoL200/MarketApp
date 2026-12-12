# Readable document numbers (2026-12-12)

Approved by Ahmed on 2026-12-12: documents that showed only a GUID get a readable reference that follows the
sales receipt numbers (`KRT-20261212-0001`) with a document-type prefix. The GUID stays the internal key.

| Document | Format | Example |
|---|---|---|
| Purchase invoice (central) | `PO-{yyyyMMdd}-{0001}` | `PO-20261212-0001` |
| Goods receipt of a purchase (central) | `GR-{yyyyMMdd}-{0001}` | `GR-20261212-0002` |
| Transfer / shipment | `TR-{source branch}-{yyyyMMdd}-{0001}`, or `TR-{yyyyMMdd}-{0001}` out of the central warehouse | `TR-KRT-20261212-0001` |
| Second leg through the central warehouse | parent number + `-2` | `TR-KRT-20261212-0001-2` |
| Expense (branch and owner share one counter) | `EX-{branch}-{yyyyMMdd}-{0001}`, or `EX-{yyyyMMdd}-{0001}` for a general owner expense | `EX-KRT-20261212-0003` |
| Manager withdrawal | `WD-{branch}-{yyyyMMdd}-{0001}` | `WD-PZU-20261212-0001` |
| Daily closing | `DC-{branch}-{yyyyMMdd}-{0001}` | `DC-KRT-20261212-0001` |
| Goods request of a branch | `RQ-{branch}-{yyyyMMdd}-{0001}` | `RQ-KRT-20261212-0001` |
| Purchase correction (unchanged rule) | invoice number + `-C{n}` | `PO-20261212-0001-C1` |

A "shipment" in the cashier and web screens is a stock transfer, so it carries the `TR` number. `GR` is the goods
receipt; the branch goods request uses `RQ` (it used `GR-{guid}` before).

## Rules

- The day is the Sudan business day (`Africa/Khartoum`), like the sales receipts.
- The sequence restarts every day for each prefix and is given by the server only.
- `DocumentSequences(Prefix, LastValue)` holds the last number of each prefix. `DocumentSequences.NextAsync` advances it
  with one atomic `INSERT … ON CONFLICT DO UPDATE … RETURNING`, on the connection and inside the transaction that saves
  the document. Two users saving the same kind of document for the same branch and day queue on that row, so they can
  never get the same number. The services save in serializable transactions; a user who loses that race gets the
  existing "retry" conflict (409), never a duplicate. The unique index on every `Number` column is the last guard.
- A number is never reused: the counter only moves forward, also when a document is voided, cancelled or removed.
  If the saving transaction rolls back, the counter rolls back with it, so a failed save leaves no gap.
- Search: transfers, daily closings, withdrawals, branch expenses, owner expenses, the expense register and purchase
  invoices (also by a `GR-` receipt number) accept part of a number, in any letter case.
- Notification cards end with the document number (`… · TR-KRT-20261212-0001`).
- `Number` columns are now up to 64 characters (a branch code can be 32).

## Backfill (migration `DocumentNumbers`)

Existing documents are renumbered in chronological order per prefix (purchase and transfer: created time; receipt:
received time; expense: recorded time; withdrawal: requested time; closing: submitted time; goods request: created
time), then each counter is set to the highest number used, so new documents continue from there. This also replaces
the earlier `WR-{branch}-00001` and `DC-{branch}-00001` numbers.

Free-text notes written before the migration (manager ledger reasons such as "سحب WR-KRT-00001", cost history reasons,
supplier payment notes) keep the old reference. They are history and the manager ledger is append-only; each entry
still links to its document by Id.

## Not changed

No business rule, amount or permission changed. Sales receipts and returns keep their numbers.
