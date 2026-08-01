# Pharmacy — feature skills index

> **Read this first.** These skills are copied verbatim from the Laravel web app
> at `/var/www/html/pharmacy`. Every file path, route and class name in them
> refers to **that** repo, not this one. In this solution they serve one purpose:
> they are the **specification** for each feature the desktop client re-implements.
> Use them for the *domain rules* (FIFO batch order, money rounding, permission
> keys, idempotency, refund recomputation) and ignore the Laravel plumbing.
> For how those rules are expressed in C#/Avalonia, see `dotnet-stack` and
> `/CLAUDE.md` in this repo.

One skill per feature of the pharmacy inventory + back-office app. Each `SKILL.md` is self-contained: files, routes, permissions, domain model, key logic/gotchas, how to extend. Start with **architecture-conventions** — the others assume it.

| Skill | Feature |
|---|---|
| `architecture-conventions` | Layering, authorization, permission catalog, enums, DataTables, money rules (read first) |
| `access-control` | Users, fixed + dynamic roles, permission matrix, Access escalation guard |
| `authentication-profile` | Login/registration, home routing, self-service profile |
| `pos-terminal` | Point of sale: cart, FIFO stock, pack/loose, held sales, idempotency, credit sales |
| `sale-returns` | Returns/refunds with server-side refund recomputation + restock |
| `products-inventory` | Products + Quantity batches, pack/loose, pricing sources, low stock, bulk import |
| `catalog-taxonomy` | Categories + Companies (+ company↔supplier pivot, cached company lookup) |
| `purchases` | Purchase invoices + idempotent save-to-stock (batch creation) |
| `suppliers` | Suppliers + supply/payment ledger, supplier debt |
| `credit-customers` | Pay-later customers, dues ledger, outstanding balance |
| `inventory-report` | Per-product rollups + 12-month movement statement + period comparison |
| `expiry-management` | Stock batches by expiry status, inline date editing |
| `financials` | Revenue/COGS/gross-profit/margin, debt + receivables, trend (defines the profit rule) |
| `discount-report` | Discount given per order/day/month, fixed vs percent |
| `expenses` | Daily operating-expense register (separate from profit) |
| `search-insights` | Failed product searches → unmet demand, with prefix-collapse logging |
| `notifications` | DB notifications + scheduled low-stock / dues / monthly-report alerts |
| `dashboard-metrics` | Dashboard cards, sparklines, monthly-review chart, live-metrics JSON |
| `qz-receipt-printing` | Silent 80mm thermal receipts via QZ Tray + RSA request signing |
| `dotnet-stack` | **Desktop-only.** .NET/Avalonia/EF Core layout, XAML↔CSS map, theming, scaffolding |

Authoritative project doc for the desktop client: `/CLAUDE.md` (this repo).
Permission catalog still lives in the web repo at `config/permissions.php` — it is
the source of truth for permission key names on both sides.
