---
name: pos-terminal
description: Point-of-sale (till) feature — recording sales at /admin/pos. Covers the full-screen POS terminal, real-time product search, FIFO per-batch stock deduction and pricing, pack vs loose (per-unit) selling, held/parked sales and recall, checkout idempotency, credit (pay-later) sales, tax/discount math, and thermal receipt printing. Use when working on selling, the cart, checkout, cashier flow, Sale/SaleItem, PosService, or StoreSaleRequest.
---

# POS Terminal (Sales)

Full-screen till at `GET /admin/pos`. Records `Sale` + `SaleItem` rows. Gated by `sales.create`.

## Files
- Controller `app/Http/Controllers/Dashboard/PosController.php` (all actions gate `sales.create`)
- Service `app/Services/PosService.php` (orchestration, idempotency, transaction)
- Repo `app/Repositories/SaleRepository.php` (FIFO sell, reference minting, held queries)
- Request `app/Http/Requests/StoreSaleRequest.php`
- Models `Sale`, `SaleItem`; Enums `SaleStatus`, `SaleUnit`, `DiscountType`
- View `resources/views/dashboard/pos/index.blade.php`; JS `public/js/pos.js`, `public/js/qz-print.js`, `public/js/no-double-submit.js`

## Routes (all `sales.create`)
- `GET /admin/pos` → terminal
- `GET /admin/pos/products?q=&company=` → live product search JSON
- `GET /admin/pos/customers?...` → credit-customer type-ahead (CustomerController@search)
- `GET /admin/pos/held` → held-sales recall list
- `POST /admin/pos/held/{sale}/resume` → resume a held sale into the cart
- `DELETE /admin/pos/held/{sale}` → discard held sale
- `POST /admin/pos/sales` → record sale (StoreSaleRequest)

## Sale model shape
Header: `reference` (INV-000123), `idempotency_key`, `user_id` (cashier), `customer_id`/`customer_name`, `subtotal`, `discount_type`/`discount_value`/`discount_amount`, `tax_rate`/`tax_amount`, `total`, `amount_paid`, `status`.
Lines (`SaleItem`): `product_id`, `batch_id`, `product_name` (snapshot), `sale_mode` (pack|unit), `unit_price`, `base_price`, `quantity`, `returned_quantity`, `line_total`.

`Sale::balanceDue()` = total − amount_paid. `Sale::isFullyReturned()`. `SaleItem::returnableQuantity()` = quantity − returned_quantity; `uplift()`/`upliftTotal()` = charged above batch base price.

## Enums
- `SaleStatus`: Completed | Held | Returned. `affectsStock()` true only for Completed. `sellable()` = [completed, held] (what a cashier may set).
- `SaleUnit`: Pack | Unit. `isLoose()`, `label()` ("pack"/"per unit").
- `DiscountType`: Fixed | Percent. `amountOf($subtotal, $value)` → clamped discount amount.

## Checkout math (PosService::persistSale, server-side only)
1. Each line resolves priced **segments** via `resolveSegments()`. Completed sales deduct stock; held sales just quote current price.
2. `subtotal` = Σ segment line_totals.
3. `discountAmount = discountType->amountOf(subtotal, discount_value)`.
4. `taxable = subtotal − discountAmount`; `taxAmount = taxable * taxRate/100`; `total = taxable + taxAmount`.
5. Ordinary sale: `amount_paid = total` (fully paid). Credit sale (`is_credit`): resolve/create customer, `amount_paid = min(amount_paid, total)`, log a `CustomerPayment` "Paid at checkout".

Prices are always resolved from the catalogue — the client sends `product_id`, `quantity`, `sale_mode` and (optionally) `unit_price`. This prevents till tampering.

**Per-line discounted price** (`items.*.unit_price`): a one-off price for this order only; it never edits the product/batch price. `PosService::applyOverride()` applies it per segment as a **ceiling** (`min(override, segment price)`, floored at 0), so a client-sent markup is ignored and FIFO tier prices below it stay as they are. The line is recorded at the discounted price — it lowers `subtotal`, it does **not** show in `discount_amount`. Held sales keep it; `resumeHeld()` returns it as `items[].override` when the held price is under the current price. Cart UI: a **Price** input beside Qty on each line (blank = catalogue price), `public/js/pos.js` `setPrice()`/`priceOf()`.

## FIFO stock + per-batch pricing (SaleRepository)
- `sellFromBatches(product, qty)` (packs): consume batches oldest-first (`sortBy('id')`), decrement `remaining`. Each unit charged **max(latest in-stock batch price, that batch's own price)** — never below current price; a dearer old batch keeps its price. One segment per batch drawn, carrying `batch_id` + `base_price` for audit. Segments sorted highest price first.
- `sellUnitsFromBatches(product, units)` (loose/tablets): FIFO; within a batch drain `loose_remaining` first, else open whole packs (`remaining--`, `loose_remaining += units_per_pack`). Same max-price rule using `unit_selling_price`.
- Stock is locked with `withBatchesForUpdate()` (`lockForUpdate`) inside the transaction so concurrent checkouts of the same product can't oversell.

## Pack vs loose
Loose (per-unit) selling is **opt-in per product** (`Product.allows_loose_sale`). A loose line is rejected if the product no longer allows loose. `Quantity.unitsRemaining()` = loose_remaining + remaining×units_per_pack. Till advertises `unit_price`, `units_per_pack`, `unit_stock` only for loose products.

## Held (parked) sales
Status=Held sales don't touch stock. Recall bar lists them (`heldSales()`). `resumeHeld()` re-prices lines from the current catalogue, dropping out-of-stock/deleted/no-longer-loose lines (reported back). Recording a sale with `resume_id` deletes the original held record.

## Idempotency (double-submit safety)
`idempotency_key` (client-generated, ≤64 chars). `recordSale()`: fast-path returns the existing sale for the key; on a raced unique-index violation (SQLSTATE 23000) it returns the winner. Reference minted from the row's own auto-increment id (`INV-` + zero-padded), never `max(id)`, so concurrent checkouts never collide. See also `public/js/no-double-submit.js`.

## Receipt printing
Silent 80mm thermal via QZ Tray — see `qz-receipt-printing` skill. Falls back to `window.print()` if QZ isn't running.

## Extending
New sellable behaviour → add to `PosService`/`SaleRepository`, keep pricing server-side. New status/mode → extend the enum, not literals. Validation → `StoreSaleRequest`. Related: `sale-returns`, `credit-customers`, `qz-receipt-printing`.
