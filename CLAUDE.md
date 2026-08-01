# CLAUDE.md

Guidance for Claude Code (claude.ai/code) working in this repository.

## What this is

The **native desktop client** for the pharmacy system — Windows + Linux, .NET 10
+ Avalonia. A deliberately **separate codebase** from the Laravel web app at
`/var/www/html/pharmacy`. The two share **only the MariaDB database
`pharmasync`**, connecting to it directly — there is no API layer between them.

Business logic is **duplicated on purpose**. The user chose this and accepts it:
when a rule changes on one side it is changed by hand on the other. Do not
re-propose an API/shared-service layer as if it were an open question.

The user is new to .NET — this is their first project in it. Explain unfamiliar
.NET/Avalonia concepts when they come up.

## Hard rules

1. **Laravel owns the schema.** `php artisan migrate` in the web repo is the only
   thing that changes table structure. Never add EF Core migrations here —
   re-run the scaffold command in `README.md` instead.
2. **Money is `decimal`, never `double`/`float`.** MariaDB `DECIMAL` maps to C#
   `decimal`; floats break COGS and profit math. Round to 2 dp wherever money is
   derived, matching the web app.
3. **Least-privilege DB user.** The connection string ships inside the client, so
   treat it as public. The desktop user must not hold `DROP`/`ALTER`/`CREATE`.
   Bind MariaDB to the LAN, never `0.0.0.0` on a public host; put off-site tills
   on a VPN rather than forwarding port 3306.
4. **Permissions are Spatie's.** `roles`, `permissions`, `model_has_roles`,
   `model_has_permissions`, `role_has_permissions`. `super_admin` bypasses every
   check, mirroring `Gate::before` in the web app's `AppServiceProvider`.
   Permission **keys** come from the web repo's `config/permissions.php`, which
   stays the single source of truth.

## Stack

.NET 10 (C#) · Avalonia 12.1.1 · CommunityToolkit.Mvvm 8.4.2 · EF Core 9 +
Pomelo.EntityFrameworkCore.MySql 9 · BCrypt.Net-Next 4.0.3.

EF Core is pinned to **9**, not 10 — Pomelo has no EF Core 10 build. The target
framework is still `net10.0`; EF Core 9 runs fine on it.

## Commands

`DOTNET_ROOT` is not exported in non-interactive shells (it lives in
`~/.bashrc`). Export it first or `dotnet ef` fails with a misleading
"missing runtime" error.

```bash
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$HOME/.dotnet:$HOME/.dotnet/tools:$PATH"

dotnet build                                # build the whole solution
dotnet run --project src/Pharmacy.Desktop   # run the app
dotnet format                               # format / lint
dotnet add src/Pharmacy.Desktop package X   # add a NuGet package
```

Re-scaffolding after a Laravel migration: see `README.md`.

## Layout & layering

```
src/Pharmacy.Desktop/   Avalonia UI — App.axaml, Theme/, Views/, ViewModels/, AppHost.cs
src/Pharmacy.Data/      EF Core — Context/PharmacyDbContext.cs, Entities/ (31 scaffolded)
src/Pharmacy.Core/      Domain logic ported from the web app's app/Services
```

Dependencies flow one way: `Desktop → Data → Core`. `Pharmacy.Core` references
nothing — never give it Avalonia or EF Core.

This mirrors the web app's Controller → Service → Repository layering:

- **View** (`*.axaml`) — markup + styling. Code-behind holds only
  `InitializeComponent()`.
- **ViewModel** — screen state and commands. No `DbContext`, no queries.
- **Service** (`Pharmacy.Core`) — business rules and transactions. The C# twin of
  `app/Services/*.php`.
- **Data** (`Pharmacy.Data`) — all data access. Inject
  `IDbContextFactory<PharmacyDbContext>` and create a short-lived context per
  unit of work. A `DbContext` is not thread-safe and must never be a singleton.

## Theming

`Theme/Tokens.axaml` is a direct port of `public/css/theme.css`'s `:root` in the
web repo — **keep the two in lockstep**. Then `Base.axaml` (defaults, type ramp),
`Buttons.axaml` (`.btn-*`), `Cards.axaml`. All merged in `App.axaml`.
`Views/ThemeGalleryView.axaml` renders every ported style as a visual check —
update it whenever you add one.

The web repo's `public/css/master.css` holds a **second, competing** teal token
set. It is storefront-only; the dashboard uses `theme.css`. Do not port it.

Two porting gotchas that bite every new screen:

- **Line height.** CSS `line-height: 1.6` is a ratio; Avalonia's `LineHeight`
  is absolute pixels. `Base.axaml` sets the 24px body value, so any style that
  raises `FontSize` above the 15px base must set its own `LineHeight` (font
  size × 1.6) or tall glyphs clip.
- **Icons.** The web app's inline SVGs live in `Theme/Icons.axaml` as path
  geometries, drawn by `Controls/Icon` — stroke-only, authored in the SVG
  24x24 viewBox, scaled to the control's bounds. SVG `rect`/`circle`/`line`
  become path segments because a `StreamGeometry` has no such primitives.

XAML is the CSS equivalent: `Classes=` ≈ `class=`, `<Style Selector="…">` ≈ a CSS
rule, `:pointerover` ≈ `:hover`, `{DynamicResource X}` ≈ `var(--x)`,
`<Transitions>` ≈ `transition`. Fluent's `Button` paints its background on an
inner part, so hover rules must pierce with
`/template/ ContentPresenter#PART_ContentPresenter`.

## Concurrency with the web app

Both clients write the same tables simultaneously. Stock deduction must take the
same row locks the web app does — `ProductRepository` locks quantity batches with
`lockForUpdate()` ordered by `id` for FIFO. In EF Core that means an explicit
transaction plus a raw `SELECT … FOR UPDATE`. Reuse the `idempotency_keys` table
for checkout, as `PosService` and `PurchaseService` do.

## Config

`AppHost.Build()` layers `appsettings.json` (placeholders, committed) →
`appsettings.Local.json` (real credentials, gitignored) → env vars prefixed
`PHARMACY_`, and throws if the connection string still contains `REPLACE_ME`.
Deployed tills are configured through `PHARMACY_ConnectionStrings__Pharmacy`.

## Scaffold quirks

- `quantities.quantity` → `Quantity.Quantity1` (a property cannot share its
  class's name).
- `is_active` on `categories`, `discounts`, `suppliers` scaffolds as `bool?`
  because it carries a DB default. Treat `null` as the default value.
- Property names are PascalCase renames of snake_case columns — read
  `Entities/*.cs` rather than assuming.

## Skills

`.claude/skills/` holds one skill per feature, **copied from the Laravel repo**.
Their file paths, routes and class names refer to **that** repo — they are the
**specification** for what this client re-implements, not a description of this
code. Take the domain rules from them (FIFO order, money rounding, permission
keys, idempotency, refund recomputation) and ignore the Laravel plumbing.
`dotnet-stack` is the one skill that describes *this* repo; read it first.

## Working style

- After completing a task, do **not** explain what was done. Report only that
  it's done (and what changed, minimally). Provide explanation, rationale, or
  walkthroughs **only when explicitly asked** — the exception is genuinely new
  .NET/Avalonia concepts, which are worth a sentence since this is the user's
  first .NET project.
