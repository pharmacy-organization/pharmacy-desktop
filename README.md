# Pharmacy Desktop

Cross-platform (Windows + Linux) desktop client for the pharmacy system.
Deliberately a **separate codebase** from the Laravel web app at
`/var/www/html/pharmacy` — the two share **only the MariaDB database**.

Business logic is duplicated between web and desktop on purpose. When a rule
changes on one side, change it on the other.

## Hard rules

1. **Laravel owns the schema.** `php artisan migrate` is the only thing that
   changes table structure. Never add EF Core migrations to this solution —
   re-run the scaffold below instead.
2. **Money is `decimal`, never `double`/`float`.** MariaDB `DECIMAL` maps to
   C# `decimal`; floats break COGS and profit math.
3. **Least-privilege DB user.** The connection string ships with the client,
   so treat it as public. The desktop user must not hold `DROP`/`ALTER`/
   `CREATE`. Bind MariaDB to the LAN, never `0.0.0.0` on a public host; put
   off-site tills on a VPN rather than forwarding port 3306.
4. **Permissions are Spatie's.** Roles and permissions live in `roles`,
   `permissions`, `model_has_roles`, `model_has_permissions` and
   `role_has_permissions`. The `super_admin` role bypasses every check (this
   mirrors `Gate::before` in the web app's `AppServiceProvider`).

## Layout

| Project | Role |
| --- | --- |
| `src/Pharmacy.Desktop` | Avalonia UI, styles, view models |
| `src/Pharmacy.Data` | EF Core `PharmacyDbContext` + scaffolded entities |
| `src/Pharmacy.Core` | Domain logic ported from the web app's `app/Services` |

Theme files under `src/Pharmacy.Desktop/Theme` are direct ports of the web
repo's stylesheets — `Tokens.axaml` mirrors `theme.css`'s `:root`, `Auth.axaml`
ports `auth.css`, `Shell.axaml` ports `dashboard.css`. Keep them in lockstep.
`Views/ThemeGalleryView.axaml` renders every ported style as a visual check.

## What exists so far

- **Login** (`Views/LoginView.axaml`) — the app's entry point. Checks
  credentials against the shared `users` table with BCrypt, loads the user's
  Spatie roles/permissions, and rejects accounts with no back-office role.
- **Dashboard shell** (`Views/ShellView.axaml`) — sidebar + topbar + content
  host. Sidebar entries are filtered by the same permission keys the Blade
  `@can` directives use, so each role sees what it sees on the web.
- **Icons** — the web app's inline SVGs are ported to `Theme/Icons.axaml` as
  path geometries and drawn by `Controls/Icon`, a stroke-only renderer that
  scales a 24x24 viewBox to the control's bounds. No SVG library is involved
  (`Avalonia.Svg.Skia` has no Avalonia 12 build).

Feature pages are not built yet; selecting a nav item shows a placeholder.

### Line height

CSS `line-height: 1.6` is a ratio and rescales with font size; Avalonia's
`LineHeight` is absolute pixels. `Base.axaml` sets the 24px body value, so any
style that raises `FontSize` above the 15px base **must** set its own
`LineHeight` or tall glyphs clip.

## Stack

.NET 10 · Avalonia 12.1.1 · CommunityToolkit.Mvvm · EF Core 9 + Pomelo 9
(Pomelo has no EF Core 10 build yet, so the data layer is pinned to 9).

## Setup

```bash
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$HOME/.dotnet:$HOME/.dotnet/tools:$PATH"

cp src/Pharmacy.Desktop/appsettings.json src/Pharmacy.Desktop/appsettings.Local.json
# then fill in the real MariaDB credentials — appsettings.Local.json is gitignored

dotnet build
dotnet run --project src/Pharmacy.Desktop
```

`PHARMACY_ConnectionStrings__Pharmacy` overrides the file at runtime, which is
how deployed tills should be configured.

## Re-scaffolding after a Laravel migration

```bash
dotnet ef dbcontext scaffold \
  "Server=127.0.0.1;Port=3306;Database=pharmasync;User Id=USER;Password=PASS;" \
  Pomelo.EntityFrameworkCore.MySql \
  --project src/Pharmacy.Data --startup-project src/Pharmacy.Data \
  --context PharmacyDbContext --context-dir Context --output-dir Entities \
  --namespace Pharmacy.Data.Entities --context-namespace Pharmacy.Data.Context \
  --no-onconfiguring --force \
  --table products --table quantities --table categories  # …etc
```

Laravel's own infrastructure tables (`migrations`, `cache`, `cache_locks`,
`jobs`, `job_batches`, `failed_jobs`, `sessions`, `password_reset_tokens`) are
intentionally excluded.

## Known scaffold quirks

- `quantities.quantity` becomes `Quantity.Quantity1` — the property cannot
  share its name with the class. Referenced as `Quantity1` throughout.
- `is_active` columns on `categories`, `discounts` and `suppliers` scaffold as
  `bool?` because they carry a DB default. Treat `null` as the default value.
