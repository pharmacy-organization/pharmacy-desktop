---
name: financials
description: Financials report at /admin/financials — revenue, COGS, gross profit, margin, discounts/tax, supplier debt and customer receivables for a period, with a 6-month trend and top products. Defines the app-wide profit rule (revenue − COGS; operating expenses reported separately). Use when working on financial reporting, profit/loss, revenue, COGS, margin, or FinancialService.
---

# Financials Report

Period P&L + debt/receivables at `GET /admin/financials`. Gated `reports.view`.

## Files
- Controller `Dashboard/FinancialController.php`; Service `app/Services/FinancialService.php`; Repo `FinancialRepository.php` (+ `ExpenseRepository`)
- Enum `FinancialPeriod`; View `dashboard/financials/index.blade.php`

## FinancialPeriod enum
Today | Week | Month | Year | All. `default()` = Month. `range()` → `[from, to)`; `previousRange()` → the previous comparable window (same length) for deltas. `label()`.

## The profit rule (app-wide)
**Profit is gross: revenue − COGS** (COGS = selling price − cost price on what actually sold). **Operating expenses (Expense records) are reported separately and NOT netted into profit.** This holds identically in `FinancialService`, `DashboardService`, and the trend charts (so `revenue = cost + profit` on the chart). Don't "fix" this by subtracting expenses from profit.

## Report shape (`FinancialService::report($period)`)
- **KPIs**: revenue, cogs, expenses (opex, reference only), profit, margin (profit/revenue×100), transactions, avg_sale, discount, tax, debt (supplier outstanding), receivables (customer outstanding) + receivable_customers.
- **deltas**: revenue + profit vs previous comparable window.
- **debt**: supplier debt breakdown; **suppliers_owed**: per-supplier.
- **trend**: last 6 months `[month, revenue, cogs, profit]`.
- **top_products**: best sellers in the window.

Aggregates come from `FinancialRepository`: `salesAggregate`, `cogsBetween`, `revenueBetween`, `supplierDebt`, `customerReceivables`, `topProducts`, `suppliersOwed`.

## Extending
Reuse `FinancialRepository` aggregates; keep the profit definition consistent everywhere. Related: `dashboard-metrics`, `expenses`, `suppliers`, `credit-customers`, `discount-report`.
