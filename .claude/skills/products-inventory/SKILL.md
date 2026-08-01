---
name: products-inventory
description: Product catalogue and stock batches — the core inventory data. Covers Product + Quantity (batch) models, pack vs loose (per-unit) selling, units_per_pack / loose_remaining mechanics, per-batch cost/retail/unit pricing, low-stock thresholds, product images, the multi-add create form and multi-batch edit form, and bulk product import. Use when working on products, medicines, stock batches, quantities, pricing sources, low stock, or ProductRepository.
---

# Products & Inventory (stock batches)

The catalogue: `Product` with many `Quantity` batches. Central to POS, purchases, inventory, expiry.

## Files
- Controller `app/Http/Controllers/Dashboard/ProductController.php` (fat: inline validation/queries), `ProductImportController.php`
- Repo `app/Repositories/ProductRepository.php`, `QuantityRepository.php`
- Import `app/Services/ImportProductsService.php`, `app/Imports/ProductsImport.php`, request `ImportProductsRequest`
- Models `Product`, `Quantity`; Views `resources/views/dashboard/products/*`

## Routes
`Route::resource('admin/products')->except('show')->names('admin.products')` + `GET/POST admin/products/import`. Permissions: `products.view|create|update|delete|import`, plus `products.expiry` (see `expiry-management`).

## Product model
Fields: `name`, `code` (barcode/import key, unique nullable), `formula`, `image`, `category_id`, `company_id`, `low_stock_threshold`, `allows_loose_sale`. `SoftDeletes`, `HasFactory`.
- `remainingStock()` = Σ batch `remaining` (whole packs). `unitStock()` = Σ `unitsRemaining()`. `looseRemaining()` = Σ loose tablets in opened packs.
- `allowsLooseSale()` — opt-in per product for per-unit selling.
- `lowStockThreshold(default=5)` (own threshold else `DEFAULT_LOW_STOCK_THRESHOLD`=5); `isLowStock()` = remaining < threshold.
- `imageUrl()` — remote URL as-is, else public disk, else null.

## Quantity (batch) model
A batch = one purchase lot. Fields: `quantity` (packs bought), `remaining` (packs left), `units_per_pack`, `loose_remaining` (loose tablets from opened packs), `cost_price`, `retail_price` (pack sell), `unit_selling_price` (per-tablet sell), `amount`, `cost_amount`, `expiry_date`.
- `unitsPerPack()` ≥ 1. `unitsRemaining()` = loose_remaining + remaining×units_per_pack.
- `expiryStatus()` → `ExpiryStatus` enum.

## Pricing sources (ProductRepository)
The till/purchase grid quote from the **display batch** = newest batch with pack stock, else newest with loose stock, else newest overall:
- `priceFromBatches` (retail_price), `costPriceFromBatches` (cost_price), `unitPriceFromBatches` (unit_selling_price), `unitsPerPackFromBatches`.
Actual charge at checkout is resolved per-batch FIFO (see `pos-terminal`). `unit_selling_price` is derived on write as `retail_price / units_per_pack`.

## Create vs Edit forms
- **Create** (`store`): add MANY products at once, each with ONE starting batch. `products[]` array; each has product fields + one batch's fields. Image via `store('products','public')`.
- **Edit** (`update`): ONE product with MANY batches. `quantities[]` — rows with `id` are updated, rows without are created, and batches missing from the payload are deleted (`whereKeyNot($keptIds)->delete()`). New image replaces + deletes old (unless remote).
- Both call `PosService::flushCompanies()` after (company lookup cache).

## Low stock
`ProductRepository::lowStock($threshold)` — products whose Σ remaining < their own `low_stock_threshold` (fallback = arg), via correlated subquery (not HAVING, keeps ONLY_FULL_GROUP_BY happy). Feeds low-stock notifications + the index `low_stock` filter. Index DataTable also computes per-row low badge.

## Bulk import (ImportProductsService)
Excel/CSV via maatwebsite/excel. Per row (heading-keyed): match by `product_code` → existing product gets a new batch ("batched"); else create product + first batch ("created"); bad rows recorded + skipped ("skipped") without aborting the chunk (per-row transaction). Resolves `category_id`/`company_id` to existing ids only. `units_per_pack` defaults 1. Controller sniffs SpreadsheetML-as-.xls and forces the XML reader; bumps time/memory limits. Reports created/batched/skipped + skip reasons via flash.

## Extending
New product field → migration + `$fillable` + create/edit validation + form. New pricing rule → `ProductRepository`. Loose-sale changes ripple into POS/returns/purchases. Related: `pos-terminal`, `purchases`, `expiry-management`, `inventory-report`.
