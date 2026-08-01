---
name: expiry-management
description: Expiry management at /admin/expiry — stock batches grouped by expiry status with inline date editing. Covers the ExpiryStatus enum (expired / expiring-soon within 90 days / in-date / unset), status badges + colors, per-batch expiry set/clear, and the status filter + summary counts. Use when working on product expiry, expiry dates, expiring stock, or the Quantity.expiry_date field.
---

# Expiry Management

Track stock batches by expiry state; set/clear each batch's date. Gated `products.expiry`.

## Files
- Controller `Dashboard/ExpiryController.php`; Service `app/Services/ExpiryService.php`; Repo `QuantityRepository.php`
- Request `UpdateExpiryRequest`; Enum `ExpiryStatus`; operates on `Quantity` batches
- View `dashboard/expiry/*`

## Routes
- `GET /admin/expiry` (index, DataTable of batches, optional `?status=` filter)
- `PUT /admin/expiry/{quantity}` (update — set/clear `expiry_date`, returns JSON)
Both gated `products.expiry`.

## ExpiryStatus enum
Derived from a batch's `expiry_date` vs today (`ExpiryStatus::forDate($date)`):
- `Expired` — date < today
- `ExpiringSoon` — within `SOON_DAYS` (=90) days
- `Ok` — beyond 90 days ("In date")
- `Unset` — no date

`label()`, `colors()` → `[bg, text]`, `badge()` → ready HTML pill. `Quantity::expiryStatus()` wraps `forDate`.

## Behaviour
- Index: `ExpiryService::batchesQuery($status)` filters via `QuantityRepository::expiryQuery`; `summary()` gives counts per status for the cards.
- Update: `setExpiry($quantity, $date)` — `expiry_date` validated `nullable|date`; null clears it.

## Extending
Change the "soon" horizon via `ExpiryStatus::SOON_DAYS`. New status logic lives in the enum. Expiry is per-`Quantity` batch, not per-product. Related: `products-inventory`, `purchases`.
