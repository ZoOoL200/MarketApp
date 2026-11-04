# Request bodies and enum values

JSON is used except for multipart photo upload. Replace example ID placeholders with real GUIDs. Full field types and validation bounds are in [openapi.json](openapi.json). Required fields can also have service-level validation, such as nonempty GUIDs and branch assignment.

## Main inputs

| Procedure | Inputs | Rules |
|---|---|---|
| Login | userName, password | English username; preserve password exactly |
| Refresh | refreshToken | Replace both returned tokens; never reuse a consumed refresh token |
| Confirm email | userId, token | Encoded token from email link |
| Forgot password | userName | Generic response; account must have verified email |
| Reset password | userId, token, newPassword, confirmPassword | 4–1024 characters under current policy; new values match |
| Create stakeholder | userName, fullName, email, password | SystemAdmin only |
| Create staff | userName, fullName, email, password, roles[], branchIds[] | Manager/seller require branches. Prefer roles[] to legacy role |
| Update access | isActive, branchIds[] | Revokes current sessions; protected accounts cannot be modified through staff access |
| Operational roles | roles[] | Only PurchasingManager/WarehouseOperator; empty removes both and preserves other roles |
| Purchase | supplierId, inventoryLocationId, invoiceDate, lines[] | Central inventory location only; optional supplierInvoiceNumber, notes; date yyyy-MM-dd |
| Transfer | sourceLocationId, destinationLocationId, lines[] | Different locations; same branch or at least one central location; source responsibility required |
| Transfer return request | reason | Stock restored only on physical return confirmation |
| Price change | price, expectedRevision, reason | Load current revision; 0 for previously absent price row |
| Online sale | clientSaleId, inventoryLocationId, lines[] | Optional notes; branch in URL |
| Offline sync | soldAtUtc, sale | sale contains full online-sale body with original ID and revision |
| Reconciliation | originalSellerUserId, submission | Stakeholder only; submission contains the complete sync body |
| Healthy return | clientReturnId, reason, lines[] | Sale and branch in URL; remaining quantities only |
| Stock adjustment | clientAdjustmentId, inventoryLocationId, productId, quantityChange, reason | Signed nonzero change; cannot produce negative stock |
| Opening stock cost | clientChangeId, productId, inventoryLocationId, expectedQuantity, purchaseUnitCost, reason | Missing costs only; rejects changed stock quantity |
| Historical sale cost | purchaseUnitCost, reason | Missing historical costs only; does not change original baseline/selling price |
| Branch expense | clientExpenseId, category, amount, occurredAtUtc, description | Salary requires an active Seller employeeUserId assigned to this branch |
| Stakeholder expense | clientExpenseId, category, amount, occurredAtUtc, description | Optional branchId, paidTo, referenceNumber; independent ledger |
| Void expense | reason | Keeps the original record and audit |
| Photo upload | Multipart File, SortOrder | File bytes, not a local path string |

## Exactly what lines[] contains

| Request | Each array element | Limits |
|---|---|---|
| Purchase | productId, quantity, unitCost | 1–200 lines; quantity > 0, 3 decimal places; unitCost ≥ 0, 4 places |
| Transfer | productId, quantity, baselineUnitPrice | 1–200 lines; quantity > 0; repeated product lines must agree on baseline; branch-source transfers preserve current source baseline and do not revise prices |
| Sale | productId, quantity, sellingUnitPrice, priceRevision | 1–100 lines; revision from catalog; selling price at least allowed minimum |
| Return | salesInvoiceLineId, quantity, restock: true | 1–100 lines; original sale LINE ID, not product ID; healthy goods only |

Purchase example:

```json
{
  "supplierId": "SUPPLIER-GUID",
  "inventoryLocationId": "CENTRAL-LOCATION-GUID",
  "invoiceDate": "2026-10-30",
  "supplierInvoiceNumber": "SUP-1001",
  "lines": [{ "productId": "PRODUCT-GUID", "quantity": 10, "unitCost": 80 }]
}
```

Transfer example:

```json
{
  "sourceLocationId": "CENTRAL-LOCATION-GUID",
  "destinationLocationId": "BRANCH-LOCATION-GUID",
  "lines": [{ "productId": "PRODUCT-GUID", "quantity": 4, "baselineUnitPrice": 100 }]
}
```

Sale example: generate a real new clientSaleId GUID and retain it for retries.

```json
{
  "clientSaleId": "CLIENT-SALE-GUID",
  "inventoryLocationId": "BRANCH-LOCATION-GUID",
  "lines": [{ "productId": "PRODUCT-GUID", "quantity": 2, "sellingUnitPrice": 160, "priceRevision": 3 }]
}
```

Return example:

```json
{
  "clientReturnId": "CLIENT-RETURN-GUID",
  "reason": "Customer returned one unopened item",
  "lines": [{ "salesInvoiceLineId": "ORIGINAL-SALE-LINE-GUID", "quantity": 1, "restock": true }]
}
```

## All enum and controlled values

| Field | Values |
|---|---|
| Roles | SystemAdmin, Stakeholder, PurchasingManager, WarehouseOperator, BranchManager, Seller |
| Purchase status | Draft (1), Posted (2: awaiting receipt), Received (3) |
| Transfer status | Draft (1), InTransit (2), Received (3), Cancelled (4), ReturnRequested (5), Returned (6) |
| Stock movement | PurchaseReceipt (1), TransferOut (2), TransferIn (3), TransferReturn (4), Sale (5), SalesReturn (6), Adjustment (7) |
| Price-change type | ManualBaseline (1), ManualMinimumSellingPrice (2), TransferReceipt (3) |
| Branch expense category | Salary, Other |
| Stakeholder expense category | Rent, Other |
| Return restock | true only under the healthy-return rule |

Parenthesized numbers are internal enum values. Current public DTO status/type fields use string names; do not send numeric statuses. Status changes use action endpoints. Location type is nullable branchId (null = central), not an enum.

## Responses and retry rules

| Code | Action |
|---|---|
| 200/201/204 | Success; inspect body when present |
| 400 | Correct invalid inputs |
| 401 | Log in again: missing, expired or revoked session |
| 403/404 | Permission denied or record unavailable; respect branch scope |
| 409 | Reload stock/prices and review conflict; retain original payload for uncertain retries |
| 410 | Retired manager percentage-sharing API; use branch profit report |
| 429 | Wait before retrying |
| 500/503/timeout | Result may be uncertain; retain client ID and payload instead of creating a duplicate |

Stock quantities may reach zero. New purchase/sale/transfer lines must have positive quantities. Report UTC ranges use inclusive fromUtc and exclusive toUtc; the Web converts its inclusive end-date selection to next midnight. Default page size is generally 25. Sales/users/transfers allow at most 100; purchase and several master-data lists allow 200. Consult the per-endpoint OpenAPI bounds.

Purchase POST /{id}/post submits only. POST /{id}/receive is WarehouseOperator-only and adds stock once. Receipt returns receivedAtUtc and receivedByUserId (legacy receivers may be unknown). Stock movement quantityBefore/quantityAfter are nullable for legacy records; quantityChange remains present.
