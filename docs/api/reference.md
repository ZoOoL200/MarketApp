# API endpoint tables

Generated from the updated API metadata. Base URL is your HTTPS API host; GUIDs in braces are path inputs. `*` marks a required URL/query parameter. Body types link conceptually to the matching schemas in [openapi.json](openapi.json). See [request examples and enums](requests-and-values.md) and [workflow diagrams](usage-guide.md).

Roles separated by `/` mean **any one**. `AND` means every group must be satisfied; branch assignment and active-session checks still apply. A role name alone never grants access to another manager’s branch. Development-only debug endpoints are intentionally excluded. Live specification: `GET /openapi/v1.json`, Stakeholder required.

## Accounting

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/stock-costs | Read inventory purchase costs | query: locationId<br>query: PageNumber<br>query: PageSize<br>query: Search | 200 PagedResultOfStockCostDto | Read inventory purchase costs | Stakeholder |
| POST /api/stock-costs/initialize | Fill missing opening cost | body: InitializeStockCostDto | 200 StockCostDto | Fill missing opening cost | Stakeholder |
| GET /api/reports/stakeholder-profit | Read stakeholder profit by branch | query: branchId<br>query: fromUtc<br>query: toUtc | 200 StakeholderProfitDto | Read stakeholder profit by branch | Stakeholder |
| GET /api/branches/{branchId}/sales/{saleId}/accounting | Read sale-time costs/profits | path: branchId *<br>path: saleId * | 200 SaleAccountingLineDto[] | Read sale-time costs/profits | Stakeholder |
| PUT /api/branches/{branchId}/sales/{saleId}/lines/{lineId}/purchase-cost | Record missing historical cost | path: branchId *<br>path: saleId *<br>path: lineId *<br>body: RecordHistoricalCostDto | 204 no body | Record missing historical cost | Stakeholder |

## AdminStakeholders

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| POST /api/admin/stakeholders | Create record | body: CreateStakeholderRequestDto | 201 UserDetailsDto<br>400 ProblemDetails<br>401 ProblemDetails<br>403 ProblemDetails<br>409 ProblemDetails | Create record | SystemAdmin |

## Auth

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/auth/profile | Read own full profile | None | 200 UserDetailsDto | Read own full profile | Signed-in user |
| POST /api/auth/login | Start session | body: LoginRequestDto | 200 AuthResponseDto | Start session | Anonymous |
| POST /api/auth/refresh | Rotate tokens | body: RefreshRequestDto | 200 AuthResponseDto | Rotate tokens | Anonymous |
| POST /api/auth/logout | End current session | None | 204 no body | End current session | Signed-in user |
| GET /api/auth/me | Read session identity | None | 200 CurrentUserResponse | Read session identity | Signed-in user |
| POST /api/auth/request-email-verification | Send confirmation email | None | 200 MessageResponse | Send confirmation email | Signed-in user |
| POST /api/auth/confirm-email | Confirm email | body: ConfirmEmailRequestDto | 204 no body | Confirm email | Anonymous |
| POST /api/auth/forgot-password | Request recovery email | body: ForgotPasswordRequestDto | 200 MessageResponse | Request recovery email | Anonymous |
| POST /api/auth/reset-password | Set new password | body: ResetPasswordRequestDto | 204 no body | Set new password | Anonymous |

## BranchExpenses

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/branches/{branchId}/expenses | List/search records | path: branchId *<br>query: PageNumber<br>query: PageSize<br>query: Search | 200 PagedResultOfExpenseDto | List/search records | Stakeholder / BranchManager |
| POST /api/branches/{branchId}/expenses | Create record | path: branchId *<br>body: CreateExpenseDto | 200 ExpenseDto | Create record | Stakeholder / BranchManager |
| POST /api/branches/{branchId}/expenses/{expenseId}/void | Void expense with audit | path: branchId *<br>path: expenseId *<br>body: VoidExpenseDto | 200 ExpenseDto | Void expense with audit | Stakeholder / BranchManager |

## BranchOperations

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| POST /api/branches/{branchId}/sales/{saleId}/returns | Return healthy sold goods | path: branchId *<br>path: saleId *<br>body: CreateReturnDto | 200 ReturnDto | Return healthy sold goods | Stakeholder / BranchManager |
| GET /api/branches/{branchId}/sales-returns | List/search records | path: branchId *<br>query: PageNumber<br>query: PageSize<br>query: Search | 200 PagedResultOfReturnDto | List/search records | Stakeholder / BranchManager |
| GET /api/branches/{branchId}/reports/profit | Read branch gross/net profit | path: branchId *<br>query: fromUtc<br>query: toUtc | 200 BranchReportDto | Read branch gross/net profit | Stakeholder / BranchManager |

## BranchProductPrices

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/branches/{branchId}/product-prices/{productId} | Read one record | path: branchId *<br>path: productId * | 200 BranchProductPriceDto | Read one record | Stakeholder / BranchManager |
| PUT /api/branches/{branchId}/product-prices/{productId}/baseline | Set baseline price | path: branchId *<br>path: productId *<br>body: UpdateBranchPriceDto | 200 BranchProductPriceDto | Set baseline price | Stakeholder / BranchManager AND Stakeholder |
| PUT /api/branches/{branchId}/product-prices/{productId}/minimum-selling-price | Set manager selling minimum | path: branchId *<br>path: productId *<br>body: UpdateBranchPriceDto | 200 BranchProductPriceDto | Set manager selling minimum | Stakeholder / BranchManager |
| GET /api/branches/{branchId}/product-prices/{productId}/history | Read price audit | path: branchId *<br>path: productId *<br>query: PageNumber<br>query: PageSize | 200 PagedResultOfBranchProductPriceHistoryDto | Read price audit | Stakeholder / BranchManager |

## Branches

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/branches | List/search records | query: PageNumber<br>query: PageSize<br>query: IsActive<br>query: Search | 200 PagedResultOfBranchDto | List/search records | Stakeholder / PurchasingManager / WarehouseOperator / BranchManager / Seller |
| POST /api/branches | Create record | body: SaveBranchDto | 200 BranchDto | Create record | Stakeholder / PurchasingManager / WarehouseOperator / BranchManager / Seller AND Stakeholder |
| GET /api/branches/{id} | Read one record | path: id * | 200 BranchDto | Read one record | Stakeholder / PurchasingManager / WarehouseOperator / BranchManager / Seller |
| PUT /api/branches/{id} | Update record | path: id *<br>body: SaveBranchDto | 200 BranchDto | Update record | Stakeholder / PurchasingManager / WarehouseOperator / BranchManager / Seller AND Stakeholder |

## Categories

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/categories | List/search records | None | 200 CategoryDto[] | List/search records | Stakeholder |
| POST /api/categories | Create record | body: SaveCategoryDto | 200 CategoryDto | Create record | Stakeholder |
| GET /api/categories/{id} | Read one record | path: id * | 200 CategoryDto | Read one record | Stakeholder |
| PUT /api/categories/{id} | Update record | path: id *<br>body: SaveCategoryDto | 200 CategoryDto | Update record | Stakeholder |
| DELETE /api/categories/{id} | Delete record | path: id * | 204 no body | Delete record | Stakeholder |

## Health

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /health/live | List/search records | None | 200 HealthResponse | Process health probe | Anonymous |
| GET /health/ready | List/search records | None | 200 HealthResponse<br>503 no body | Authenticated dependency readiness check | Stakeholder |

## InventoryLocations

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/inventory-locations | List/search records | query: PageNumber<br>query: PageSize<br>query: BranchId<br>query: IsActive<br>query: CentralOnly<br>query: Search | 200 PagedResultOfInventoryLocationDto | List/search records | Stakeholder / PurchasingManager / WarehouseOperator / BranchManager / Seller |
| POST /api/inventory-locations | Create record | body: CreateInventoryLocationDto | 200 InventoryLocationDto | Create record | Stakeholder / PurchasingManager / WarehouseOperator / BranchManager / Seller AND Stakeholder |
| GET /api/inventory-locations/{id} | Read one record | path: id * | 200 InventoryLocationDto | Read one record | Stakeholder / PurchasingManager / WarehouseOperator / BranchManager / Seller |
| PUT /api/inventory-locations/{id} | Update record | path: id *<br>body: SaveInventoryLocationDto | 200 InventoryLocationDto | Update record | Stakeholder / PurchasingManager / WarehouseOperator / BranchManager / Seller AND Stakeholder |

## ManagerProfitShares

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/branches/{branchId}/manager-profit-shares | Retired: use branch profit report (410) | path: branchId * | 410 ProblemDetails | Retired: use branch profit report (410) | Stakeholder |
| POST /api/branches/{branchId}/manager-profit-shares | Retired: use branch profit report (410) | path: branchId * | 410 ProblemDetails | Retired: use branch profit report (410) | Stakeholder |

## ProductPhotos

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/products/{productId}/photos | List/search records | path: productId * | 200 ProductPhotoDto[] | List/search records | Stakeholder / PurchasingManager / WarehouseOperator / BranchManager / Seller |
| POST /api/products/{productId}/photos | Create record | path: productId *<br>multipart: object | 201 ProductPhotoDto | Create record | Stakeholder / PurchasingManager / WarehouseOperator / BranchManager / Seller AND Stakeholder |
| GET /api/products/{productId}/photos/{photoId}/content | Download photo bytes | path: productId *<br>path: photoId * | 200 no body | Download photo bytes | Stakeholder / PurchasingManager / WarehouseOperator / BranchManager / Seller |
| PUT /api/products/{productId}/photos/{photoId}/order | Change photo order | path: productId *<br>path: photoId *<br>body: UpdateProductPhotoOrderRequest | 204 no body | Change photo order | Stakeholder / PurchasingManager / WarehouseOperator / BranchManager / Seller AND Stakeholder |
| DELETE /api/products/{productId}/photos/{photoId} | Delete record | path: productId *<br>path: photoId * | 204 no body | Delete record | Stakeholder / PurchasingManager / WarehouseOperator / BranchManager / Seller AND Stakeholder |

## Products

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/products | List/search records | query: PageNumber<br>query: PageSize<br>query: CategoryId<br>query: IsActive<br>query: Search | 200 PagedResultOfProductDto | List/search records | Stakeholder / PurchasingManager / WarehouseOperator / BranchManager |
| POST /api/products | Create record | body: SaveProductDto | 200 ProductDto | Create record | Stakeholder / PurchasingManager / WarehouseOperator / BranchManager AND Stakeholder |
| GET /api/products/{id} | Read one record | path: id * | 200 ProductDto | Read one record | Stakeholder / PurchasingManager / WarehouseOperator / BranchManager |
| PUT /api/products/{id} | Update record | path: id *<br>body: SaveProductDto | 200 ProductDto | Update record | Stakeholder / PurchasingManager / WarehouseOperator / BranchManager AND Stakeholder |

## PurchaseInvoices

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/purchase-invoices | List/search records | query: PageNumber<br>query: PageSize<br>query: Search<br>query: Status | 200 PagedResultOfPurchaseInvoiceDto | List/search records | Stakeholder / PurchasingManager |
| POST /api/purchase-invoices | Create record | body: CreatePurchaseInvoiceDto | 200 PurchaseInvoiceDto | Create record | Stakeholder / PurchasingManager AND PurchasingManager |
| GET /api/purchase-invoices/{id} | Read one record | path: id * | 200 PurchaseInvoiceDto | Read one record | Stakeholder / PurchasingManager |
| POST /api/purchase-invoices/{id}/post | Receive purchase into stock | path: id * | 200 PurchaseInvoiceDto | Receive purchase into stock | Stakeholder / PurchasingManager AND PurchasingManager |

## Sales

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/branches/{branchId}/catalog | List/search records | path: branchId *<br>query: PageNumber<br>query: PageSize<br>query: Search | 200 PagedResultOfCatalogProductDto | Prepare seller-safe branch sale data | Stakeholder / BranchManager / Seller |
| GET /api/branches/{branchId}/catalog/locations | List/search records | path: branchId *<br>query: PageNumber<br>query: PageSize<br>query: Search | 200 PagedResultOfCatalogLocationDto | Prepare seller-safe branch sale data | Stakeholder / BranchManager / Seller |
| GET /api/branches/{branchId}/catalog/stock | List/search records | path: branchId *<br>query: locationId<br>query: PageNumber<br>query: PageSize<br>query: Search | 200 PagedResultOfCatalogStockDto | Prepare seller-safe branch sale data | Stakeholder / BranchManager / Seller |
| POST /api/branches/{branchId}/sales | Create record | path: branchId *<br>body: CreateSaleDto | 201 SaleDto<br>200 SaleDto | Create record | Stakeholder / BranchManager / Seller |
| GET /api/branches/{branchId}/sales | List/search records | path: branchId *<br>query: PageNumber<br>query: PageSize<br>query: Search | 200 PagedResultOfSaleDto | List/search records | Stakeholder / BranchManager / Seller |
| POST /api/branches/{branchId}/sales/sync | Submit queued offline sale | path: branchId *<br>body: SyncSaleDto | 201 SaleDto<br>200 SaleDto | Submit queued offline sale | Stakeholder / BranchManager / Seller |
| POST /api/branches/{branchId}/sales/reconcile | Resolve offline sale submission | path: branchId *<br>body: ReconcileSaleDto | 201 SaleDto<br>200 SaleDto | Resolve offline sale submission | Stakeholder / BranchManager / Seller AND Stakeholder |
| GET /api/branches/{branchId}/sales/{saleId} | Read one record | path: branchId *<br>path: saleId * | 200 SaleDto | Read one record | Stakeholder / BranchManager / Seller |

## SellingPrices

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/branches/{branchId}/selling-prices/{productId} | Read one record | path: branchId *<br>path: productId * | 200 SellerProductPriceDto | Read one record | Stakeholder / BranchManager / Seller |

## StakeholderExpenses

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| POST /api/stakeholder-expenses | Create record | body: CreateStakeholderExpenseDto | 200 StakeholderExpenseDto | Create record | Stakeholder |
| GET /api/stakeholder-expenses | List/search records | query: PageNumber<br>query: PageSize<br>query: BranchId<br>query: Category<br>query: FromUtc<br>query: ToUtc<br>query: Search<br>query: IncludeVoided | 200 StakeholderExpensePageDto | List/search records | Stakeholder |
| GET /api/stakeholder-expenses/{expenseId} | Read one record | path: expenseId * | 200 StakeholderExpenseDto | Read one record | Stakeholder |
| POST /api/stakeholder-expenses/{expenseId}/void | Void expense with audit | path: expenseId *<br>body: VoidStakeholderExpenseDto | 200 StakeholderExpenseDto | Void expense with audit | Stakeholder |

## Stock

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/stock/balances | List/search records | query: PageNumber<br>query: PageSize<br>query: ProductId<br>query: InventoryLocationId | 200 PagedResultOfStockBalanceDto | List/search records | Stakeholder / WarehouseOperator / BranchManager |
| GET /api/stock/movements | List/search records | query: PageNumber<br>query: PageSize<br>query: ProductId<br>query: InventoryLocationId | 200 PagedResultOfStockMovementDto | List/search records | Stakeholder / WarehouseOperator / BranchManager |

## StockAdjustments

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| POST /api/stock-adjustments | Create record | body: CreateAdjustmentDto | 200 AdjustmentDto | Create record | Stakeholder |
| GET /api/stock-adjustments | List/search records | query: PageNumber<br>query: PageSize<br>query: Search | 200 PagedResultOfAdjustmentDto | List/search records | Stakeholder |

## StockTransfers

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/stock-transfers | List/search records | query: PageNumber<br>query: PageSize<br>query: Search | 200 PagedResultOfStockTransferDto | List/search records | Stakeholder / WarehouseOperator / BranchManager |
| POST /api/stock-transfers | Create record | body: CreateStockTransferDto | 200 StockTransferDto | Create record | Stakeholder / WarehouseOperator / BranchManager AND WarehouseOperator |
| GET /api/stock-transfers/{id} | Read one record | path: id * | 200 StockTransferDto | Read one record | Stakeholder / WarehouseOperator / BranchManager |
| POST /api/stock-transfers/{id}/ship | Deduct source stock; begin transit | path: id * | 200 StockTransferDto | Deduct source stock; begin transit | Stakeholder / WarehouseOperator / BranchManager AND WarehouseOperator |
| POST /api/stock-transfers/{id}/receive | Accept stock at assigned destination | path: id * | 200 StockTransferDto | Accept stock at assigned destination | Stakeholder / WarehouseOperator / BranchManager AND BranchManager |
| POST /api/stock-transfers/{id}/cancel | Cancel draft transfer | path: id * | 200 StockTransferDto | Cancel draft transfer | Stakeholder / WarehouseOperator / BranchManager AND WarehouseOperator |
| POST /api/stock-transfers/{id}/request-return | Mark in-transit goods for return | path: id *<br>body: RequestStockTransferReturnDto | 200 StockTransferDto | Mark in-transit goods for return | Stakeholder / WarehouseOperator / BranchManager AND WarehouseOperator / BranchManager |
| POST /api/stock-transfers/{id}/confirm-return | Restore physically returned stock | path: id * | 200 StockTransferDto | Restore physically returned stock | Stakeholder / WarehouseOperator / BranchManager AND WarehouseOperator |

## Suppliers

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/suppliers | List/search records | query: PageNumber<br>query: PageSize<br>query: IsActive<br>query: Search | 200 PagedResultOfSupplierDto | List/search records | Stakeholder / PurchasingManager |
| POST /api/suppliers | Create record | body: SaveSupplierDto | 200 SupplierDto | Create record | Stakeholder / PurchasingManager AND PurchasingManager |
| GET /api/suppliers/{id} | Read one record | path: id * | 200 SupplierDto | Read one record | Stakeholder / PurchasingManager |
| PUT /api/suppliers/{id} | Update record | path: id *<br>body: SaveSupplierDto | 200 SupplierDto | Update record | Stakeholder / PurchasingManager AND PurchasingManager |

## TransferPreparation

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/transfer-preparation/branches/{branchId}/products/{productId} | Read one record | path: branchId *<br>path: productId * | 200 TransferBaselineResponse | Suggest destination baseline before transfer | WarehouseOperator |
| GET /api/transfer-preparation/source-costs | Read transfer source costs | query: locationId<br>query: PageNumber<br>query: PageSize<br>query: Search | 200 PagedResultOfStockCostDto | Read transfer source costs | WarehouseOperator |

## UserDirectory

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/admin/stakeholders | List/search records | query: PageNumber<br>query: PageSize<br>query: Search | 200 PagedResultOfUserDetailsDto | List/search records | SystemAdmin |
| GET /api/branches/{branchId}/staff | Read branch staff names | path: branchId * | 200 StaffLookupDto[] | Read branch staff names | Stakeholder / BranchManager |

## UserRoles

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| PUT /api/users/{id}/operational-roles | Set purchasing/warehouse roles | path: id *<br>body: UpdateOperationalRolesDto | 200 UserDetailsDto | Set purchasing/warehouse roles | Stakeholder |
| PUT /api/admin/stakeholders/{id}/operational-roles | Set purchasing/warehouse roles | path: id *<br>body: UpdateOperationalRolesDto | 200 UserDetailsDto | Set purchasing/warehouse roles | SystemAdmin |

## Users

| URL | Purpose | Inputs | Outputs | Main scenario | Access |
|---|---|---|---|---|---|
| GET /api/users | List/search records | query: PageNumber<br>query: PageSize<br>query: Search | 200 PagedResultOfUserDetailsDto | List/search records | Stakeholder |
| POST /api/users | Create record | body: CreateUserRequestDto | 201 UserDetailsDto | Create record | Stakeholder |
| PUT /api/users/{id}/access | Change staff access/branches | path: id *<br>body: UpdateUserAccessDto | 200 UserDetailsDto | Change staff access/branches | Stakeholder |
| GET /api/users/{id} | Read one record | path: id * | 200 UserDetailsDto | Read one record | Stakeholder |
