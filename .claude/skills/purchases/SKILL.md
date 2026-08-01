---
name: purchases
description: Purchase invoices — recording stock bought from suppliers and pushing it into product stock. Covers the invoice builder grid (product search filtered by supplier/company), server-side line totals, per-item edit/delete with recomputed totals, and the idempotent save-to-stock that appends Quantity batches. Use when working on purchase invoices, buying/restocking, PurchaseInvoice/PurchaseInvoiceItem, PurchaseService, or save-to-stock.
---

# Purchase Invoices

Record what the pharmacy buys, then push it into stock as new `Quantity` batches. Own tables (separate from sales).

## Files
- Controller `app/Http/Controllers/Dashboard/PurchaseController.php`
- Service `app/Services/PurchaseService.php`; Repo `app/Repositories/PurchaseRepository.php`
- Requests `StorePurchaseRequest`, `UpdatePurchaseRequest`
- Models `PurchaseInvoice`, `PurchaseInvoiceItem`; Views `dashboard/purchases/*`; JS `public/js/purchase.js`, CSS `public/css/purchase.css`

## Routes
- `Route::resource('admin/purchases')->only(['index','create','store','edit','update','show'])`
- `GET admin/purchases/products?q=&company=&supplier=` → builder grid search
- `POST admin/purchases/{purchase}/save-to-stock`
- `PATCH admin/purchases/{purchase}/items/{item}` (updateItem), `DELETE .../items/{item}` (destroyItem)
Permissions: `purchases.view|create|update`. (No delete-invoice permission; deleting the last item deletes the invoice.)

## Data model
`PurchaseInvoice`: `reference`, `user_id`, `supplier_id`, `company_id`, `subtotal`, `total`, `stock_saved_at`. `stockSaved()` = stock_saved_at not null. Has many `PurchaseInvoiceItem` (`product_id`, `product_name` snapshot, `quantity`, `cost_price`, `selling_price`, `line_total`).

## Builder grid search
`PurchaseService::search(term, companyId, supplierId)`: if a supplier is given, restrict to products whose company is one the supplier supplies (via `company_supplier` pivot; a supplier with no companies → empty). No filter → default 50 rows; any filter → all matches. Rows carry suggested cost/selling prices from the product's display batch to prefill the add modal.

## Totals (server-side)
`buildLines()` snapshots product names from the catalogue (not client), computes `line_total = cost_price × quantity`, `subtotal = Σ line_totals`, `total = subtotal`. Store/update run in a transaction; update replaces all lines. `updateItem`/`deleteItem` recompute invoice totals; deleting the last line deletes the invoice (returns null).

## Save to stock (idempotent)
`saveToStock()`: no-op if already `stockSaved()`. In a transaction, for each item with a `product_id`, append a `Quantity` batch: `quantity=remaining=qty`, `cost_price`, `retail_price=selling_price`, `amount=sell×qty`, `cost_amount=cost×qty`. For loose-sale products it also sets `units_per_pack` (from the product's established batches) and `unit_selling_price = sell / units_per_pack`. Then stamps `stock_saved_at`. This is the primary restock path alongside bulk import.

## Extending
Keep totals server-side. New line field → both requests + `buildLines` + save-to-stock mapping. Related: `products-inventory`, `suppliers`, `inventory-report`.
