---
name: dashboard-metrics
description: The main dashboard at /dashboard — summary cards (daily/weekly/monthly/annual revenue, profit, suppliers, receivables), the 6-month monthly-review chart, inventory-by-category, and the polled live-metrics JSON. Covers DashboardService card/delta/spark builders and the access-summary tiles. Use when working on the dashboard home, KPI cards, sparklines, or DashboardService.
---

# Dashboard (home + live metrics)

Landing page for staff at `GET /dashboard` (invokable controller). Auth only — **no specific permission gate** (any authenticated user with a home path here).

## Files
- Controller `Dashboard/DashboardController.php` (`__invoke` renders, `metrics` returns JSON)
- Service `app/Services/DashboardService.php`; Repos `DashboardRepository`, `FinancialRepository`, `ExpenseRepository`
- View `dashboard/index.blade.php`

## Routes
- `GET /dashboard` (`__invoke`)
- `GET /dashboard/metrics` (`metrics` — same payload, polled by the page to refresh cards/charts live)

## Page data (`__invoke`)
Access/identity tiles + metrics:
- `roles`, `permissions` (super_admin → whole catalog via `Access::allPermissions()`), `canManageAccess` (super_admin or has manageable roles), `canManageUsers` (super_admin or `users.view`).
- `stats`: users count, staff count, role count, permission count.
- `...metrics()` spread in.

## Metrics payload (`DashboardService::metrics`)
Same shape for initial render and the polled refresh:
- `sales`: seven cards — `daily`, `weekly`, `monthly`, `annual` (revenue vs prior period), `suppliers` (active vendor count, added-this-month spark), `receivables` (outstanding credit; note: rising exposure flagged as "down"/bad), `revenue` (profit this month).
- `chart`: `monthlyReview` — last 6 months `[label, revenue, profit, expenses]`.
- `inventory`: inventory-by-category breakdown.

## Card / delta / spark helpers
- `card(curr, prev, sub, spark)` → `{value: 'Rs …', delta, up, sub, spark}`.
- `delta(curr, prev)` → percent-change label + direction, guarding `prev==0`.
- `spark(points)` → int series, min 2 points.
- Profit here follows the app rule: **revenue − COGS** (`costsBetween` = `FinancialRepository::cogsBetween`); operating expenses shown separately on the review chart, never netted into profit. See `financials`.

## Extending
New card → add a `*Card()` builder returning the `card()` shape and wire into `metrics()['sales']`. Keep profit = revenue − COGS. Related: `financials`, `expenses`, `inventory-report`.
