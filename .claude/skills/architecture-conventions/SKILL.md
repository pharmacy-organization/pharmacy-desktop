---
name: architecture-conventions
description: Cross-cutting conventions for the pharmacy app — the Controller→Service→Repository layering, authorization via Gate::before + controller-level ->can(), the permission catalog + Spatie roles, backed enums, DataTables index pattern, and money/rounding rules. Read this before touching ANY admin controller, service, repository, permission, role, or enum. Referenced by every feature skill.
---

# Architecture & Conventions

Foundational patterns shared by every feature. Feature skills assume this.

## Stack
Laravel 13 (PHP 8.3), `laravel/ui` (Bootstrap 5), Vite. DB: SQLite default (`database/database.sqlite`), `:memory:` in tests. Money is Rupees (`Rs`), stored as `decimal:2`. Single-tenant — no org/workspace tenancy.

Key packages: `spatie/laravel-permission` (roles/permissions), `yajra/laravel-datatables-oracle` (server-side admin tables), `maatwebsite/excel` (product import).

## Layering: Controller → Service → Repository
Target for **new** feature code. One responsibility per layer; never skip a layer.

- **Controller** (`app/Http/Controllers`, admin under `Dashboard/`) — thin HTTP glue: authorize, take a Form Request, call a Service, return response/view. No business logic, no DB queries.
- **Form Request** (`app/Http/Requests`) — all validation + `authorize()` (use `->can(...)`). Pass `$request->validated()` to the service.
- **Service** (`app/Services`) — business logic, orchestration, `DB::transaction`. Depends on repositories (constructor-injected). Never uses the query builder directly.
- **Repository** (`app/Repositories`) — all data access behind intent-named methods. Returns models/collections, not query builders (except explicit `*Query()` methods feeding DataTables).
- **Enum** (`app/Enums`) — every status/type/constant is a backed enum. No magic strings.

Existing fat controllers (`ProductController`, `CategoryController`, `CompanyController`, `SupplierController`, etc.) predate the convention — validation/queries inline. When you touch one substantially, refactor toward the layers; don't add more inline logic.

## Authorization (critical)
1. **Permission catalog** `config/permissions.php` = single source of truth. `catalog` groups permissions for the matrix UI; `defaults` lists per-role grants. `RolesAndPermissionsSeeder` creates one Spatie permission per catalog key.
   - **Add a permission**: add key to `config/permissions.php` catalog → add to relevant role `defaults` → re-seed (`php artisan db:seed --class=RolesAndPermissionsSeeder`) → gate it with `->can('group.action')`.
2. **Fixed roles** in `App\Enums\Role`: `super_admin`, `admin`, `pharmacist`, `helper`. `Role::staff()` = roles that get the dashboard. Admins can also create **dynamic** roles at runtime (RoleController).
3. **super_admin bypass**: `AppServiceProvider::boot()` registers `Gate::before(fn ($user, $ability) => $user->hasRole('super_admin') ? true : null)`. super_admin passes every `can()`/`@can`.
4. **Enforce inside controllers, NOT route middleware**: `abort_unless($request->user()->can('x.y'), 403)` at the top of each action, or in a Form Request `authorize()`. Spatie's `permission`/`role` route middleware does **not** consult `Gate::before`, so it would break the super_admin bypass. Never use Spatie route middleware.
5. **Privilege-escalation guard** `App\Support\Access` — who may grant what (see `access-control` skill). Nobody grants more than they hold.

## DataTables index pattern
Admin index screens use server-side Yajra. The `index` action returns JSON on `$request->ajax()`, the Blade view otherwise:
```php
if ($request->ajax()) {
    $query = Model::query()->select('models.*')->withCount(...);
    return DataTables::eloquent($query)
        ->addColumn('action', fn ($m) => view('...._actions', ['m' => $m])->render())
        ->editColumn('field', fn ($m) => e($m->field))   // ESCAPE user data
        ->rawColumns(['action', ...])                     // only pre-escaped HTML
        ->toJson();
}
return view('dashboard....index', [...]);
```
Always `e(...)` user data in column closures; only list truly-HTML columns in `rawColumns`.

## Routing
Admin routes in `routes/web.php` under `Route::middleware('auth')`, named `admin.*`. Resource routes use `->names('admin.*')`, typically `->except('show')`. POS/sales/customers endpoints are hand-declared.

## Money & rounding
- `round($x, 2)` everywhere money is derived. Totals/prices resolved **server-side** from the catalogue — never trusted from the client (POS, purchases, returns all re-price server-side).
- Percent deltas: `(curr - prev) / abs(prev) * 100`, guarding `prev == 0`.

## Images / uploads
Model `imageUrl()`/`avatarUrl()`/`receiptUrl()` helpers: a remote `http(s)` value is used as-is (seeded data); an uploaded path resolves via `Storage::disk('public')->url(...)`. On replace, delete the old file unless it's a remote URL. Uploads: `$file->store('products'|'avatars', 'public')`.

## Testing / commands
`composer dev` (serve+queue+logs+vite), `composer test`, `php artisan test --filter=X`, `vendor/bin/pint` (format). Seed roles: `php artisan db:seed --class=RolesAndPermissionsSeeder`.
