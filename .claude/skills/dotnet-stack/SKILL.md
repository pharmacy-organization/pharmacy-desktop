---
name: dotnet-stack
description: The desktop client's stack and conventions — .NET 10 / C#, Avalonia UI + XAML (the CSS equivalent), MVVM with CommunityToolkit.Mvvm, EF Core 9 + Pomelo against the shared MariaDB, database-first scaffolding, theming from Theme/*.axaml, and the money/decimal rule. Read this before touching ANY file in /var/www/html/pharmacy-desktop. The feature skills in this repo describe the Laravel web app and are specification only.
---

# .NET Desktop Stack

Conventions for `/var/www/html/pharmacy-desktop`, the native Windows + Linux
client. Sibling repo `/var/www/html/pharmacy` is the Laravel web app; the two
share **only the MariaDB database `pharmasync`**.

## What each piece is

| Piece | What it is | Web-stack analogue |
| --- | --- | --- |
| **C#** | The language. Compiled, statically typed. | PHP |
| **.NET 10** | Runtime + SDK + base class library. `dotnet` is its CLI. | PHP runtime + Composer + `artisan` |
| **Avalonia 12.1.1** | Cross-platform UI framework. Draws its own widgets with Skia — no browser, no HTML. | Blade + Bootstrap + the browser |
| **XAML** (`.axaml`) | XML dialect describing UI *and* styling. Layout + CSS in one file type. | Blade markup + CSS |
| **MVVM** | UI pattern: View (XAML) binds to a ViewModel (C# state), which calls services. | Blade view ← controller data |
| **CommunityToolkit.Mvvm** | Source generators for MVVM boilerplate (`[ObservableProperty]`, `[RelayCommand]`). | — |
| **EF Core 9** | ORM. `DbContext` + entity classes + LINQ queries. | Eloquent |
| **Pomelo** | The MySQL/MariaDB driver EF Core plugs into. | PDO MySQL driver |
| **NuGet** | Package registry; deps declared in `.csproj`. | Composer + `composer.json` |
| **`.slnx`** | Solution file — lists the projects that build together. | — |

## Project layout

```
Pharmacy.Desktop.slnx
src/Pharmacy.Desktop/   Avalonia UI: App.axaml, Theme/, Views/, ViewModels/, AppHost.cs
src/Pharmacy.Data/      EF Core: Context/PharmacyDbContext.cs, Entities/ (31 scaffolded), DependencyInjection.cs
src/Pharmacy.Core/      Domain logic ported from the web app's app/Services. No UI, no EF.
```

Dependency direction is one-way: `Desktop → Data → Core`. Core references
nothing. Never let `Pharmacy.Core` reference Avalonia or EF Core.

## Layering (mirrors the web app's Controller → Service → Repository)

- **View** (`Views/*.axaml`) — markup and styling only. No logic in code-behind
  beyond `InitializeComponent()`.
- **ViewModel** (`ViewModels/*.cs`) — screen state + commands. Calls a service.
  No EF queries, no `DbContext`.
- **Service** (`Pharmacy.Core`) — business rules, transactions. The C# twin of
  `app/Services/*.php`. Rules come from the feature skills in this repo.
- **Repository / DbContext** (`Pharmacy.Data`) — all data access. Inject
  `IDbContextFactory<PharmacyDbContext>` and create a short-lived context per
  unit of work; a `DbContext` is **not** thread-safe and must not be a singleton.

## XAML is the CSS equivalent

| CSS | Avalonia XAML |
| --- | --- |
| `class="btn btn-primary"` | `Classes="btn btn-primary"` |
| `.btn-primary { ... }` | `<Style Selector="Button.btn.btn-primary">` |
| `:hover` / `:disabled` | `:pointerover` / `:disabled` |
| `var(--blue)` | `{DynamicResource Blue}` |
| `:root { --blue: … }` | `Theme/Tokens.axaml` ResourceDictionary |
| `transition: background .2s` | `<BrushTransition Property="Background" Duration="0:0:0.2"/>` |

**Gotcha:** Fluent's `Button` paints its background on an inner part, so hover
rules must pierce the template:

```xml
<Style Selector="Button.btn.btn-primary:pointerover /template/ ContentPresenter#PART_ContentPresenter">
  <Setter Property="Background" Value="{DynamicResource BlueDark}" />
</Style>
```

Two things XAML comments cannot contain: `--` (so never quote `var(--x)`), and
resolvable-type gaps like a bare `<TimeSpan>` without a `sys:` namespace.

## Theming

`Theme/Tokens.axaml` is a direct port of `public/css/theme.css`'s `:root` in the
web repo — **keep the two in lockstep**. `Base.axaml` (defaults, type ramp),
`Buttons.axaml` (`.btn-*`), `Cards.axaml` (product/service cards) follow. All are
merged in `App.axaml`. `Views/ThemeGalleryView.axaml` renders every ported style
as a visual regression check — update it when you add a style.

The web app has a second, competing token set in `public/css/master.css` (teal).
It is **storefront-only**. The dashboard — and therefore this app — uses the
blue/green `theme.css` set. Do not port master.css.

Fonts: Public Sans TTFs are embedded under `Assets/Fonts` (Avalonia cannot load
the woff2 files the web repo ships).

## Database

Connection is direct to MariaDB — **no API layer**. This is a deliberate user
decision; do not re-propose one.

- **Laravel owns the schema.** Never add EF Core migrations. After a
  `php artisan migrate` in the web repo, re-run the scaffold command in
  `/README.md`.
- **Money is `decimal`**, never `double`/`float`. MariaDB `DECIMAL` → C#
  `decimal`. Round to 2 dp everywhere money is derived, matching the web app.
- **Least privilege.** The connection string ships inside the client, so treat
  it as public. The desktop DB user gets `SELECT, INSERT, UPDATE, DELETE` only —
  no `DROP`/`ALTER`/`CREATE`. Bind MariaDB to the LAN; put off-site tills on a
  VPN rather than forwarding 3306.
- **Concurrency.** Web and desktop write the same tables at once. Stock
  deduction must take the same row locks the web app does
  (`ProductRepository` uses `lockForUpdate()` on quantity batches, ordered by
  `id` for FIFO) — in EF Core that means an explicit transaction plus a raw
  `SELECT … FOR UPDATE`. Reuse the `idempotency_keys` table for checkout.

### Scaffold quirks

- `quantities.quantity` → `Quantity.Quantity1` (a property cannot share its
  class's name).
- `is_active` on `categories`, `discounts`, `suppliers` scaffolds as `bool?`
  because it carries a DB default. Treat `null` as the default.
- Entity property names are PascalCase renames of snake_case columns; check
  `Entities/*.cs` rather than assuming (`RetailPrice`, `UnitSellingPrice`,
  `CostPrice`, `Remaining`, `LooseRemaining`).

## Authorization

Same Spatie tables as the web app: `roles`, `permissions`, `model_has_roles`,
`model_has_permissions`, `role_has_permissions`. Permission **keys** come from
the web repo's `config/permissions.php` — that file stays the single source of
truth; the desktop side only reads the granted rows.

`super_admin` bypasses every check, mirroring `Gate::before` in the web app's
`AppServiceProvider`. Implement that as a single short-circuit in the C#
permission check, not as a per-screen special case.

Passwords are Laravel bcrypt hashes → verify with `BCrypt.Net-Next` in
`Pharmacy.Core`.

## Config

`AppHost.Build()` (composition root) layers, in order: `appsettings.json`
(placeholders, committed) → `appsettings.Local.json` (real credentials,
gitignored) → env vars prefixed `PHARMACY_`. It throws if the connection string
still contains `REPLACE_ME`. Deployed tills should be configured via
`PHARMACY_ConnectionStrings__Pharmacy`.

## Commands

`DOTNET_ROOT` is **not** exported in non-interactive shells — set it first or
`dotnet ef` fails with a bogus "missing runtime" error.

```bash
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$HOME/.dotnet:$HOME/.dotnet/tools:$PATH"

dotnet build                                   # build all projects
dotnet run --project src/Pharmacy.Desktop      # run the app
dotnet format                                  # format / lint
dotnet add src/X package Y                     # add a NuGet package
```

## Known ecosystem gaps (Avalonia 12)

- `Avalonia.Svg.Skia` stops at 11.3.0 — no 12 build. Icons: inline `Path`
  geometry or an icon font.
- LiveCharts has no stable Avalonia 12 build. Charts are deferred.
- There is no DataTables equivalent. Admin grids use `Avalonia.Controls.DataGrid`
  with server-side paging written by hand; build one reusable grid shell and
  reuse it, rather than re-solving paging per screen.
