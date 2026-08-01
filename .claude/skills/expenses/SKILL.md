---
name: expenses
description: Daily expenses register — operating spend (rent, salaries, utilities…) with period filtering. Covers the Expense model, ExpenseCategory enum, period summary (total/count/average), and how expenses feed the financial/dashboard trend charts as a separate line (NOT netted into profit). Use when working on expenses, operating costs, spend tracking, or ExpenseService.
---

# Expenses (daily register)

Operating spend, recorded per day and filtered by period. Reported separately from gross profit.

## Files
- Controller `Dashboard/ExpenseController.php`; Service `app/Services/ExpenseService.php`; Repo `ExpenseRepository.php`
- Requests `StoreExpenseRequest`, `UpdateExpenseRequest`; Model `Expense`; Enum `ExpenseCategory`
- Views `dashboard/expenses/*`

## Routes & permissions
`Route::resource('admin/expenses')->except(['show','create'])->names('admin.expenses')`. Perms `expenses.view|create|update|delete`. The add form lives on the index page (no separate create screen).

## Model & enum
`Expense`: `user_id`, `title`, `category` (cast to `ExpenseCategory`), `amount` (decimal:2), `note`, `spent_on` (date). `belongsTo(User)`.
`ExpenseCategory`: Rent, Utilities, Salaries, Inventory, Maintenance, Transport, Marketing, Other. `default()` = Other; `label()` = ucfirst.

## Validation
`spent_on` `before_or_equal:today`; category via `Enum` rule. `StoreExpenseRequest::prepareForValidation` defaults category=Other, spent_on=today. `amount` min:0.

## Period filtering
Index uses `FinancialPeriod` (today/week/month/year/all, default month). `ExpenseService::datatableQuery($period)` scopes the table via `ExpenseRepository::betweenQuery`. `summary($period)` → total, count, average.

## Relation to profit
Expenses are **operating spend, reported separately** — they are NOT subtracted from gross profit anywhere. Profit = revenue − COGS (see `financials`/`dashboard-metrics`). The expenses series appears as its own line on the dashboard monthly-review and is summed via `ExpenseRepository::totalBetween` for the financial reports' "expenses" KPI.

## Extending
New category → add to `ExpenseCategory` enum. Store/update flow through `ExpenseService`. Related: `financials`, `dashboard-metrics`.
