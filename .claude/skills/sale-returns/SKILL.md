---
name: sale-returns
description: Sale returns / refunds — handing stock back and refunding a completed order. Covers the returnable snapshot, server-side refund recomputation with the discount/tax factor, restocking, partial/full returns, and marking a sale Returned. Use when working on refunds, returns, SaleReturn/SaleReturnItem, SaleReturnService, or the returns modal on the order detail screen.
---

# Sale Returns / Refunds

Return items from a completed sale, restock, and record a refund. Gated by `sales.refund`.

## Files
- Controller `app/Http/Controllers/Dashboard/SaleReturnController.php`
- Service `app/Services/SaleReturnService.php`
- Repo `app/Repositories/SaleReturnRepository.php`
- Request `app/Http/Requests/StoreSaleReturnRequest.php`
- Models `SaleReturn`, `SaleReturnItem`
- Triggered from the order detail screen (`resources/views/dashboard/sales/show.blade.php`, SaleController@show)

## Routes (`sales.refund`)
- `GET /admin/sales/{sale}/returnable` → JSON snapshot for the return modal
- `POST /admin/sales/{sale}/returns` → process the return (StoreSaleReturnRequest)

## Data model
`SaleReturn`: `reference` (e.g. RET-…), `sale_id`, `user_id`, `subtotal` (gross of lines returned), `total_amount` (actual refund), `reason`. Has many `SaleReturnItem` (`sale_item_id`, `product_id`, `product_name`, `sale_mode`, `unit_price`, `quantity`, `line_total`).

## Returnable snapshot (`returnable()`)
Returns `{found, refundable, reference, subtotal, total, factor, items[]}`. Each item exposes `returnable` = `SaleItem::returnableQuantity()` (sold − already returned). `refundable` = sale is Completed **and** something is still returnable.

## Refund math — the factor
Discount/tax adjustment: `factor = sale.total / sale.subtotal` (1.0 if subtotal 0). It's the fraction of each gross line the customer actually paid after order-level discount + tax. Refund = `round(grossSubtotal * factor, 2)`, where grossSubtotal = Σ(unit_price × qty returned). Refund is **always recomputed server-side** from stored line prices — never trusted from the client.

## Processing (`processReturn`, in a transaction)
1. Reload sale; reject if not `isRefundable`.
2. Per line: validate qty ≤ `returnableQuantity()`; `repo->restock(product_id, batch_id, loose, qty)` (restocks the **source batch** the line was sold from — falls back to the latest batch only for legacy lines with no `batch_id`); `repo->incrementReturned(item, qty)`.
3. Reject if nothing selected.
4. Create the `SaleReturn` + items with `repo->nextReference()`.
5. If `sale->fresh('items')->isFullyReturned()`, `repo->markReturned($sale)` → status becomes `Returned`.

Restock respects pack vs loose (loose returns go back to units) and targets the batch the units were sold from, so FIFO ordering stays correct and a batch's `remaining` can never exceed its own `quantity`. Partial returns are allowed and repeatable until fully returned.

## Extending
Keep refund recomputation server-side. New refund rules go in `SaleReturnService`; data access in the repo. Related: `pos-terminal`.
