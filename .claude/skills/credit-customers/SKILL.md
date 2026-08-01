---
name: credit-customers
description: Credit (pay-later) customers and their dues ledger — customers billed on credit at the till and the payments that settle their balance. Covers the Customer model, outstanding-balance math (billed − paid), checkout payments vs later dues payments, the customer detail screen with monthly breakdown, POS type-ahead, and overdue-dues alerts. Use when working on credit customers, receivables, dues, customer ledgers, CustomerPayment, or CustomerService.
---

# Credit Customers (dues ledger)

Customers who buy on credit. Every credit sale ties to a `Customer`; payments settle the balance.

## Files
- Controller `Dashboard/CustomerController.php`; Service `app/Services/CustomerService.php`; Repo `CustomerRepository.php`
- Request `StoreCustomerPaymentRequest`; Models `Customer`, `CustomerPayment`
- Views `dashboard/customers/*`

## Routes & permissions
- `GET /admin/customers` (index, `customers.view`), `GET /admin/customers/{customer}` (show, `customers.view`)
- `POST /admin/customers/{customer}/payments` (storePayment, `customers.manage`)
- `GET /admin/pos/customers?q=` (type-ahead, gated `sales.create` — used by the till)

## Customer model
Fields: `name`, `phone`, `note`. `SoftDeletes`. `hasMany(Sale)`, `hasMany(CustomerPayment)`.
- `totalBilled()` = Σ sales.total; `totalPaid()` = Σ payments.amount; `outstanding()` = billed − paid (rounded).

## CustomerPayment
Fields: `customer_id`, `sale_id` (nullable), `user_id`, `amount`, `note`, `paid_at`. Two origins:
- **At checkout** (`recordPaymentForSale`): logged against the originating sale, note "Paid at checkout". Created by `PosService` for credit sales (amount = what was paid now, capped at total).
- **Later dues payment** (`recordPayment`): `sale_id = null`, note free-text, from the customer detail screen.

Billed = Σ sale totals; Paid = Σ ALL payments (both origins). This keeps dues + monthly totals consistent whether paid at checkout or later.

## Credit sale creation
Happens in POS checkout (`is_credit=true` in StoreSaleRequest). `CustomerService::resolve(name, phone)` firstOrCreate's the customer; `amount_paid = min(paid, total)`; a checkout payment is logged. See `pos-terminal`.

## Detail screen (`CustomerService::detail`)
Returns profile, account summary (billed/paid/outstanding/orders), order + payment history, month-by-month billed-vs-paid, and a month filter dropdown (months with any activity, newest first). Optional `?month=Y-m` scopes the lists + shows a per-month summary.

## Index
DataTable via `CustomerRepository::listingQuery()` — each row carries `sales_count`, `billed_sum`, `paid_sum`; outstanding + Due/Paid status computed in the column closures.

## Overdue alerts
`CustomerRepository::staleDues($since)` — credit customers who still owe and made no payment in the last month. Feeds `notify:customer-dues` (see `notifications`).

## Extending
Keep billed/paid derivation via the model helpers. Payment writes go through `CustomerService`. Related: `pos-terminal`, `notifications`, `financials`.
