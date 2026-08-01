---
name: catalog-taxonomy
description: Categories and Companies — the two lookup taxonomies products belong to. Covers Category (slug auto-fill, is_active, allows_loose_sale) and Company (name-only, links to suppliers via pivot, no delete), their controllers, permissions, and the cached company lookup used by the till. Use when working on categories, companies, manufacturers, brands, product classification, or the company_supplier pivot.
---

# Categories & Companies (catalog taxonomy)

Two simple lookups a `Product` belongs to. Both are fat controllers with inline validation.

## Categories
- Controller `app/Http/Controllers/Dashboard/CategoryController.php`; Model `App\Models\Category`; Views `dashboard/categories/*`.
- Route `Route::resource('admin/categories')->except('show')->names('admin.categories')`. Permissions `categories.view|create|update|delete`.
- Fields: `name`, `slug`, `description`, `is_active` (bool), `allows_loose_sale` (bool). `slug` auto-fills from name in `booted()` `saving` if empty. `hasMany(Product)`.
- Note: loose-sale is enforced per-**product** (`Product.allows_loose_sale`) at the till; the Category flag is a catalog-level hint/default.

## Companies (manufacturers)
- Controller `app/Http/Controllers/Dashboard/CompanyController.php`; Model `App\Models\Company`; Views `dashboard/companies/*`.
- Route `Route::resource('admin/companies')->only(['index','create','store','edit','update'])->names('admin.companies')` — **no delete**. Permissions `companies.view|create|update` (no delete permission).
- Fields: `name` only. `hasMany(Product)`; `belongsToMany(Supplier)` via `company_supplier` pivot (a supplier supplies certain companies — used by the purchase builder to filter products by supplier).

## Cached company lookup
The POS/purchase grids resolve company names from a cached id→name map (`PosService::companies()`, key `pos.companies`, 1h TTL) instead of joining per query. **Flush it** with `PosService::flushCompanies()` whenever a product's company assignment changes (already done in ProductController create/update). If you add a path that reassigns companies, flush too.

## Extending
Both are index-as-DataTables (JSON on ajax, escape user data). New field → migration + `$fillable` + inline validation + form. Related: `products-inventory`, `suppliers`, `purchases`.
