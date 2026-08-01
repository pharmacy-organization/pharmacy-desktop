---
name: notifications
description: System notifications and scheduled alerts — low-stock, overdue customer dues, and the end-of-month sales report. Covers the database notifications, the notification bell/inbox, dedupe-against-unread logic, recipients, the monthly-report CSV builder, and the three scheduled artisan commands. Use when working on notifications, alerts, scheduled tasks, low-stock/dues warnings, the monthly report, NotificationService, or MonthlyReportService.
---

# Notifications & Scheduled Alerts

Database notifications (Laravel `notifications` table) surfaced in the dashboard inbox, plus three scheduled generators.

## Files
- Controller `Dashboard/NotificationController.php` (per-user; **no permission gate** beyond auth)
- Services `app/Services/NotificationService.php`, `MonthlyReportService.php`; Repos `NotificationRepository.php`, `MonthlyReportRepository.php`
- Notifications `app/Notifications/{LowStock,CustomerDues,MonthlyReport}Notification.php` (all `via: ['database']`)
- Commands `app/Console/Commands/{NotifyLowStock,NotifyCustomerDues,GenerateMonthlyReport}.php`; schedule in `routes/console.php`
- Views `dashboard/notifications/*`

## Routes (auth only, own notifications)
- `GET /dashboard/notifications` (index, paginated 20)
- `POST /dashboard/notifications/read` (readAll)
- `GET /dashboard/notifications/{notification}/read` (mark read → redirect to `data.url` or back)
- `GET /dashboard/notifications/{notification}/download` (monthly-report CSV from `local` disk)

## Notification payloads (`toArray`)
Each stores a `type`, a `title`, `message`, and usually a `url`:
- `low_stock` — product_id, url → inventory. "X is down to N pack(s)."
- `customer_dues` — customer_id, url → customer. "X owes … and has not paid in over a month."
- `monthly_report` — period, file (CSV path), totals. Downloaded via the download route.

## Generation (NotificationService)
`recipients()` = who gets alerts (from `NotificationRepository`). Each generator **skips if there are no recipients** and **dedupes against unread** alerts so a daily run doesn't repeat:
- `notifyLowStock($threshold=5)` — `ProductRepository::lowStock`; skips products with an unread `low_stock` alert (matched on `product_id`).
- `notifyCustomerDues()` — `CustomerRepository::staleDues(now−1 month)` (owe money, no payment in a month); dedupe on `customer_id`.
- `notifyMonthlyReport($report)` — sends to all recipients (no dedupe).

## Monthly report (MonthlyReportService::generate)
Builds a per-day sales-summary CSV for a month (`MonthlyReportRepository::dailySalesSummary`), stores it at `reports/sales-YYYY-MM.csv` on the `local` disk, returns period label + path + headline totals (orders/subtotal/discount/tax/total). Then `notifyMonthlyReport` alerts recipients with the download link.

## Scheduled commands (`routes/console.php`)
```
notify:low-stock        dailyAt 07:00   (--threshold=5)
notify:customer-dues    dailyAt 07:05
report:monthly          lastDayOfMonth 23:30   (month? arg, default current)
```
Requires the scheduler running (`schedule:run` cron / `composer dev` queue). Run manually e.g. `php artisan report:monthly 2026-06`.

## Extending
New alert type → new Notification class (`via database`) + a `NotificationService` generator with unread-dedupe + (optionally) a command + schedule entry. Related: `products-inventory`, `credit-customers`, `dashboard-metrics`.
