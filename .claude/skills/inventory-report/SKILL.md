---
name: inventory-report
description: Inventory report at /admin/inventory — per-product stock rollups plus a 12-month movement statement and period comparison. Covers the InventoryPeriod enum, the opening+received−sold+returned=closing reconstruction anchored to live stock, headline totals (remaining/stock value/low/out), and the pieces-based accounting. Use when working on inventory reporting, stock movement, stock valuation, or InventoryService.
---

# Inventory Report

Read-only stock analytics at `GET /admin/inventory`. Gated `inventory.view`.

## Files
- Controller `Dashboard/InventoryController.php`; Service `app/Services/InventoryService.php`; Repo `InventoryRepository.php`
- Enum `InventoryPeriod`; View `dashboard/inventory/index.blade.php`

## InventoryPeriod enum
All | Day | Week | Month | Year. `fromRequest($v)` falls back to All (default = all-time, unwindowed). `currentWindow()`/`previousWindow()` return `[from, to)` or null for All. `label()` for the filter bar.

## Per-product table
`InventoryService::datatableQuery($period)` → `InventoryRepository::rollupQuery($from, $to)`: per-product `packs_in`, `remaining`, `sold`, `stock_value`. `remaining` is always live; `packs_in`/`sold` scope to the window when one is selected. Remaining cell coloured (0=danger, ≤10=warn, else ok).

## Monthly movement statement (`monthlyMovement`)
12 months (oldest first), all in **pieces**: `opening + received − sold + returned = closing`. Closing is anchored to actual current stock (`currentPieces()`) and unwound backwards month by month (`opening = closing − received + sold − returned`), so the latest month's closing equals the live figure exactly. Earlier months are reconstructed and can drift if batches were edited/deleted mid-window — there is **no stock ledger** kept.

## Period comparison cards (`periodComparison`)
Current vs previous window received/sold pieces + percent deltas. All-time falls back to this-month vs last-month.

## Headline summary (`summary`)
`products`, `packs_in`, `remaining`, `sold`, `stock_value` (cost), `retail_value`, `low`, `out`, `low_threshold` (=10 here — note: distinct from the product-level default of 5). Remaining/value/level counts always live; packs_in/sold scope to the period when set.

## Extending
All data access in `InventoryRepository`; period math in `InventoryPeriod`. Pieces = loose-unit accounting. Related: `products-inventory`, `financials`.
