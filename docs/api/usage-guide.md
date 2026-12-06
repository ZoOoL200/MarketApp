# Business workflows

Start with [endpoint tables](reference.md), [request bodies and enums](requests-and-values.md), and [installation and acceptance](../completion/README.md).

## Roles

| Role | Main responsibility |
|---|---|
| SystemAdmin | Create stakeholder accounts; assign their optional operational roles; own account |
| Stakeholder | Oversight, products/branches, baseline prices, staff, inventory corrections, expenses and profit reports |
| PurchasingManager | Suppliers, insert products, create central purchase invoices and submit them without adding stock |
| WarehouseOperator | Central locations only: receive purchases, ship/receive transfers, confirm returns and correct stock |
| BranchManager | Operate assigned branches only: internal/central transfers, receive, stock corrections, read-only branch prices, sales, healthy returns, branch expenses/reports |
| Seller | Seller-safe catalog/prices/stock and own sales via API; future desktop client |

Roles can be combined. A stakeholder who also purchases and handles warehouse stock needs those operational roles explicitly. Branch receipt needs BranchManager plus destination assignment, including multi-role users. Central receipt needs WarehouseOperator. Direct transfers between different branches are prohibited; use two transfers via central. Seller DTOs never expose baseline or purchase cost.

## Purchase → transfer → sale

```mermaid
flowchart TD
    A[Purchasing manager creates draft] --> B{Post invoice?}
    B -->|No| C[Draft: stock unchanged]
    B -->|Yes| Q[Posted: awaiting physical receipt]
    Q --> R[Warehouse confirms central receipt]
    R --> D[Purchase stock and cost recorded]
    D --> E[Warehouse prepares transfer]
    E --> F{Ship or cancel?}
    F -->|Cancel draft| G[Cancelled: stock unchanged]
    F -->|Ship| H[Source deducted; stock in transit]
    H --> I{Destination accepts?}
    I -->|Yes| J[Assigned manager receives]
    I -->|No| K[Request return]
    K --> L[Source operator confirms physical return]
    L --> M[Source stock restored]
    J --> N[Destination stock added]
    N --> O[Finance sets recommended selling price]
    O --> P[Sale records price and cost snapshots]
    P --> Q[Stock reduced; profits recorded]
```

Purchase draft creation does not receive stock. Posting receives it. In-transit stock is unavailable for sale at either location. A request to return does not restore stock until the products physically reach the source and return is confirmed. Once received, use a new authorized transfer to move stock back; do not rewrite the completed transfer.

For transfer preparation the Web suggests the branch baseline; if none exists, it suggests available source purchase cost. The warehouse operator reviews the value before saving. Receipt applies the transfer baseline only when the destination baseline has not changed since transfer creation. A newer manual baseline is preserved, and the recommended selling price is never overwritten by receipt.

## Sale and healthy return

```mermaid
flowchart TD
    A[Load branch catalog and revision] --> B[Enter quantity and selling price]
    B --> C{Stock and price valid?}
    C -->|No| D[Reject; review current data]
    D --> A
    C -->|Yes| E[Save sale with unique client ID]
    E --> F{Customer return?}
    F -->|No| G[Keep recorded sale]
    F -->|Yes| H{Healthy and within remaining quantity?}
    H -->|No| I[Reject return]
    H -->|Yes| J[Create return record]
    J --> K[Restock and reverse original-price profit]
```

Prices below the recommendation are allowed with a warning down to and including the baseline. Below baseline, the entire sale is rejected. Returns use original sale prices and reverse proportional profit. Full return keeps both sale and return audit records; it does not delete the original invoice. Later baseline/inflation price changes do not recalculate old sales.

Financial forms preserve the same client ID and original request while a response is uncertain. Retry from the same page. Closing/reloading during an uncertain operation requires checking recorded transactions before creating a new one. The Web is online; offline queue/sync belongs to the future seller app, using the existing API sync/reconciliation contracts.

## Profit and expenses

| Measure | Calculation |
|---|---|
| Stakeholder gross profit | Sold quantity × (sale-time baseline − sale-time purchase cost), less matching return reversals |
| Branch gross profit | Sold quantity × (actual sale price − sale-time baseline), less return reversals |
| Branch net profit | Branch gross profit − active branch expenses |
| Stakeholder expenses | Independent Rent/Other ledger; not subtracted from branch/manager profit |

Stakeholder report supports all branches or one branch. Managers see assigned branches. A report includes events occurring within its date range: a later return appears in its return period. Missing purchase costs make stakeholder profit incomplete until supported historical costs are recorded. Current inventory uses the existing weighted-average purchase-cost valuation, not FIFO; price settings remain independent.

## Expense procedure

```mermaid
flowchart TD
    A[Expense incurred] --> B{Who bears the expense?}
    B -->|Branch| C[Salary or Other]
    B -->|Stakeholder| D[Rent or Other]
    C --> E[Choose branch and employee for salary]
    E --> F[Branch expense reduces branch net profit]
    D --> G[Independent stakeholder ledger]
    F --> H{Incorrect entry?}
    G --> H
    H -->|Yes| I[Void with reason; retain audit]
    H -->|No| J[Keep entry]
```

## Account procedure

```mermaid
flowchart TD
    A[Administrator creates stakeholder] --> B[Stakeholder creates staff and assigns branches]
    B --> C[User logs in and requests verification]
    C --> D[Open email link and confirm]
    D --> E{Forgot password?}
    E -->|Yes| F[Request reset by username]
    F --> G[Open link from verified email]
    G --> H[Set new password; old sessions invalidated]
    E -->|No| I[Continue with assigned permissions]
    H --> I
```

Username is English; full name may be Arabic. Administrator and stakeholder account creation remain separate. Operational role/access changes revoke active API sessions. The portal menu follows the logged-in roles; API checks remain authoritative on every operation.

## Photos and stock corrections

Product creation/edit and photo upload/order/delete are stakeholder actions. Authorized readers download through the API; Web uses a protected media proxy. Keep original bytes in configured S3/local storage, metadata in the database. Opening-cost entry fills unknown inventory cost; a signed quantity adjustment records a reason for a physical count difference. Neither substitutes for normal purchase, transfer, sale or return procedures.

Only active branch-assigned Sellers appear in salary lookup. Stakeholders can monitor all transfer records; warehouse operators can monitor transfers involving central. No external email/push alerts are implemented by the scope update. See [Arabic scope guide](../completion/scope-update.md).
