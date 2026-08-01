---
name: authentication-profile
description: Authentication (laravel/ui scaffolding), login/registration, the post-login home routing (staff → dashboard, website users → profile), and the self-service profile screen (update name/email, change password). Covers the User model home path, the public storefront entry points, and the /home redirect. Use when working on login, registration, auth redirects, the profile page, or password changes.
---

# Authentication & Profile

Standard `laravel/ui` (Bootstrap 5) auth + a self-service profile. Website users vs staff diverge after login.

## Files
- Auth controllers `app/Http/Controllers/Auth/*` (laravel/ui defaults — Login, Register, Reset, Verify, etc.)
- `app/Http/Controllers/ProfileController.php`; Model `App\Models\User`
- Views `resources/views/auth/*`, `resources/views/profile.blade.php`, storefront `welcome.blade.php`, `shop.blade.php`
- `Auth::routes()` in `routes/web.php`

## Public + entry routes
- `GET /` → `welcome` (storefront landing), `GET /shop` → `shop` (name `shop`).
- `Auth::routes()` — login/register/password/verify.
- `GET /home` → `redirect(auth()->user()?->homePath() ?? '/login')` — legacy laravel/ui redirect target.

## Home routing (User model)
- `isStaff()` — holds any `Role::staff()` role.
- `homePath()` — staff → `/dashboard`, website users → `/profile`.
- So after login, staff land on the back-office dashboard; ordinary website users on their profile.

## Profile (auth middleware, ProfileController)
- `GET /profile` (show), `PUT /profile` (name + unique email), `PUT /profile/password` (updatePassword).
- Password change requires `current_password` and `confirmed` + `Password::defaults()`. Password hashed via the model `hashed` cast / `Hash::make`.

## User model essentials
`HasRoles`, `Notifiable`, `SoftDeletes`. Fillable `name, email, password, image`. `password` cast `hashed`, `email_verified_at` datetime. `avatarUrl()` — remote as-is else public disk. Avatars managed in `access-control` (admin) — profile screen here edits name/email/password only.

## Extending
Auth screens are the laravel/ui defaults — customize the Blade views, not the flow, unless needed. Role/permission assignment is out of scope here → see `access-control`. Related: `access-control`.
