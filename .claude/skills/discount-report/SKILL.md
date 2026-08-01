---
name: discount-report
description: Discount report at /admin/reports/discounts — how much discount was given per order, day and month for a period, split by fixed vs percent. Covers the KPIs (total discount, orders, average, effective rate), daily/monthly breakdowns, and the discounted-orders list. Use when working on discount reporting or DiscountReportService.
---

# Discount Report

Discount analytics at `GET /admin/reports/discounts`. Gated `reports.view`.

## Files
- Controller `Dashboard/DiscountReportController.php`; Service `app/Services/DiscountReportService.php`; Repo `DiscountReportRepository.php`
- Enum `FinancialPeriod` (Today/Week/Month/Year/All, default Month); View `dashboard/reports/discounts.blade.php`

## Report shape (`report($period)`)
- **KPIs**: `discount` (total given), `orders` (count with a discount), `avg` (discount/orders), `rate` (discount/subtotal×100, the effective discount rate), `fixed` + `percent` (split by `DiscountType`).
- **daily**: per-day breakdown; **monthly**: per-month; **orders**: the discounted orders themselves.

Data from `DiscountReportRepository`: `summary($from,$to)` (returns discount, orders, subtotal, by_type), `daily`, `monthly`, `orders`.

## Notes
Discount data originates on the `Sale` (`discount_type`, `discount_value`, `discount_amount`) set at checkout — see `pos-terminal`. This report only reads/aggregates. Related: `financials`, `pos-terminal`.
