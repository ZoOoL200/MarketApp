# Acceptance checklist

Use a local/disposable database and test accounts. Record the branch, product and invoice numbers used.

| Test | Expected result |
|---|---|
| Log in as SystemAdmin | Stakeholder accounts and own account only; no inventory/profit access |
| Log in as purchasing-only user | Suppliers/purchases usable; transfer and profit actions denied |
| Log in as warehouse-only user | Stock and transfers usable; purchase posting and profit reports denied |
| Log in as assigned manager | Only assigned branches, locations and transfers involving those branches appear |
| Seller-only login to Web | Management portal rejects it; API seller access remains available |
| Stakeholder + manager, receiving unassigned destination | Receive still denied; additional stakeholder role cannot bypass destination assignment |
| Unauthenticated direct page URL | Login prompt; authenticated wrong-role URL goes to access-denied |
| Confirm email | Account page sends a link; confirmation button confirms email; no token is shown in the page body |
| Reset password | Verified email receives a link; new password works; old reset link/session cannot be reused |
| Create purchase: 10 units at 80 | Draft and posting do not change stock; WarehouseOperator receives into central (+10); repeat receipt does not add again |
| Transfer 4, baseline 100 | Ship subtracts source 4; in-transit stock unavailable at either location |
| Receive transfer | Adds destination 4; repeat receive does not add again |
| Change baseline after creating another transfer | Receipt preserves the newer baseline; minimum selling price unchanged |
| Cancel draft | No stock movement |
| Request return after shipping | No stock restored until the responsible source operator confirms physical return |
| Finance sets recommendation 150 with baseline 100; manager sells 2 at 160 | Sale allowed; below 150 warns; below 100 rejected; stock drops by 2 |
| Change current prices after sale | Prior sale retains its recorded prices and profit |
| Healthy return of 1 sold unit | Stock rises by 1; refund 160; profits reversed using original snapshots |
| Excess quantity or damaged return | Rejected; no extra stock or profit change |
| Salary 20 for an active assigned Seller | Reduces branch net profit only; another branch's sellers and empty employee are rejected |
| Stakeholder rent 500 | Appears in separate ledger; does not reduce manager/branch profit |
| Unknown purchase cost | Stakeholder report warns incomplete; authorized historical cost entry resolves it |
| Lost response / retry a sale or expense | Same client request ID used; no duplicate financial transaction |
| Photos | Existing upload/order/delete/download works against configured storage |
| Search/paging | Arabic product/user names and English invoice numbers; next page and empty results |
| Desktop/mobile browser | Check 1440px, 768px and 390px widths, RTL order, table scrolling, keyboard and long Arabic names |
| Restart Web | Login required again; no unexpected transaction retry |

Example profit with known purchase cost 80, baseline 100, sale price 160: two units produce stakeholder profit 40 and branch gross profit 120. Returning one unit leaves 20 and 60. A branch salary expense of 20 leaves branch net profit 40. Stakeholder rent remains a separate ledger entry.

Automated coverage includes API workflow, authorization/branch isolation, immutable price snapshots, return/profit rules, photo validation, component rendering and web client session behavior. In-process component rendering does not verify browser layout, SignalR reconnection, cloud email delivery or S3 credentials. Complete this checklist before production.

For additional scope cases, follow [November 4 acceptance scenarios](scope-update.md).
