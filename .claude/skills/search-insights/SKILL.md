---
name: search-insights
description: Search insights at /admin/searches — medicines customers searched for at the till/storefront that returned no products, so admins see unmet demand. Covers miss logging with normalization and prefix-collapsing, the grouped period report, and dismissing a term. Use when working on failed searches, unmet demand, ProductSearch, or ProductSearchService.
---

# Search Insights (failed searches)

Logs product searches that found nothing → demand for medicines not stocked. Gated `searches.view` / `searches.delete`.

## Files
- Controller `Dashboard/SearchInsightController.php`; Service `app/Services/ProductSearchService.php`; Repo `ProductSearchRepository.php`
- Model `ProductSearch`; View `dashboard/searches/*`

## Routes & permissions
- `GET /admin/searches` (index, `searches.view`; grouped DataTable per period)
- `DELETE /admin/searches` (destroy, `searches.delete`; dismiss a term by `normalized_term`)

## Miss logging (`logMiss`)
Called by `PosService::searchProducts` when a till search returns zero rows.
- Ignores terms shorter than `MIN_LENGTH` (=2) — mid-typing noise.
- `normalized_term` = trimmed, lowercased, single-spaced — groups query variants.
- **Prefix collapse**: if the user's last miss within `COLLAPSE_WINDOW` (=15s) is a prefix of the new term (they kept typing: "pena"→"penado"→"penadol"), the existing row is promoted to the fuller term instead of inserting a new one. So only the complete search is stored, not every keystroke.
`ProductSearch`: `term`, `normalized_term`, `user_id`.

## Report
`datatableQuery($period)` — grouped `term` + `searches` count + `last_searched`, scoped by `FinancialPeriod`. `summary($period)` → total + distinct. Delete form (only if `searches.delete`) purges all rows for a `normalized_term` (`purge()` → `deleteByNormalizedTerm`).

## Extending
Tune `MIN_LENGTH`/`COLLAPSE_WINDOW` in the service. Related: `pos-terminal`.
