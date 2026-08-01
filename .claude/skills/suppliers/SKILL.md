---
name: suppliers
description: Suppliers and their supply/payment ledger — vendors the pharmacy buys from and what it owes them. Covers the Supplier model, company links (which manufacturers a supplier supplies), the per-supplier supply records with up-front + later payments, receipt images, running paid/remaining totals, and the delete guard. Use when working on suppliers, vendors, supplier debt, supply records, or SupplierSupply.
---

# Suppliers & Supply Ledger

Vendors + a running ledger of supplies and payments. Own delete guard; soft deletes.

## Files
- Controllers `Dashboard/SupplierController.php` (fat, inline validation), `Dashboard/SupplierSupplyController.php`
- Models `Supplier`, `SupplierSupply`, `SupplierSupplyPayment`
- Views `dashboard/suppliers/*`

## Routes & permissions
- `Route::resource('admin/suppliers')->names('admin.suppliers')` (full incl. show). Perms `suppliers.view|create|update|delete`.
- Supply sub-resource (all gated `suppliers.update`):
  - `POST /admin/suppliers/{supplier}/supplies` (store)
  - `POST /admin/suppliers/{supplier}/supplies/{supply}/pay` (pay)
  - `DELETE /admin/suppliers/{supplier}/supplies/{supply}` (destroy)

## Supplier model
Fields: `name`, `phone`, `email`, `address`, `notes`, `is_active`. `SoftDeletes`.
- `supplies()` — hasMany `SupplierSupply` (latest supplied_at first).
- `companies()` — belongsToMany `Company` via `company_supplier` pivot (which manufacturers this supplier supplies; drives the purchase-builder product filter). Synced on create/update from the `companies[]` field.
- **Delete guard**: cannot delete a supplier that has any supply records (returns an error flash).

## SupplierSupply (a delivery/invoice)
Fields: `supplier_id`, `reference`, `description`, `total_amount`, `paid_amount`, `remaining_amount`, `receipt_image`, `supplied_at`. `SoftDeletes`.
- On store: `remaining_amount = max(0, total − paid)`. If `paid_amount > 0`, the up-front payment is logged as the first `SupplierSupplyPayment` ("Initial payment").
- `recordPayment(amount, paidAt?, note?)` — appends a payment and recomputes `paid_amount`/`remaining_amount`. Used by the `pay` action (validated `amount ≤ remaining_amount`).
- `receiptUrl()` — remote as-is else public disk. Deleted file cleaned up on destroy (unless remote).
- `payments()` — hasMany `SupplierSupplyPayment` (`amount`, `note`, `paid_at`), newest first, soft-deletes.

## Detail screen (show)
Loads all supplies for the account summary (total/paid/remaining across everything), then filters the displayed table by `period` (day/week/month/all) against a reference `date`. Redirects use `->withFragment('supplies')` to land back on the ledger section.

## Supplier debt reporting
Outstanding supplier debt (Σ remaining_amount) feeds the Financials report and dashboard "suppliers owed" — see `financials`, `dashboard-metrics`.

## Extending
New supply field → inline validation in SupplierSupplyController + model `$fillable`. Keep the delete guard. Related: `purchases`, `catalog-taxonomy`, `financials`.
