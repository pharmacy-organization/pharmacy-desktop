---
name: access-control
description: Authorization admin — users, fixed + dynamic roles, the permission catalog, the staff permission matrix, and the privilege-escalation guard (App\Support\Access). Covers user CRUD with role/permission assignment, RoleController (dynamic roles/permissions), RolePermissionController (staff matrix), super_admin protection, and the "never grant more than you hold" rules. Use when working on users, roles, permissions, staff access, or Access.
---

# Access Control (users, roles, permissions)

The app's central concern. Read `architecture-conventions` first for the Gate::before bypass + catalog basics.

## Files
- Controllers `Dashboard/UserController.php`, `Dashboard/RoleController.php`, `Dashboard/RolePermissionController.php`
- Support `app/Support/Access.php`; Enum `App\Enums\Role`; Config `config/permissions.php`
- Model `App\Models\User` (Spatie `HasRoles` + `SoftDeletes`); Views `dashboard/users*`, `dashboard/roles/*`, `dashboard/staff.blade.php`

## Routes
- Users: `GET /admin/users` (`users.view`), `POST/PUT/DELETE /admin/users…` + `PUT /admin/users/{u}/role` (`users.manage`).
- Staff matrix: `GET /admin/staff`, `PUT /admin/staff/roles/{role}` (RolePermissionController).
- Dynamic roles: `GET|POST|PUT|DELETE /admin/roles…`, `POST /admin/permissions`, `GET /admin/permissions/data` (all `roles.manage`).

## Roles
- **Fixed** (`App\Enums\Role`): super_admin, admin, pharmacist, helper. `Role::staff()` = all four (dashboard access). Seeded with `config('permissions.defaults')`.
- **Dynamic**: admins with `roles.manage` create standalone roles/permissions at runtime via `RoleController` (not tied to the catalog). `super_admin` is protected — never editable/deletable/assignable (`PROTECTED_ROLES`).

## App\Support\Access — who may grant what
Central escalation guard; keeps controllers thin:
- `manageableRoles($user)` — roles whose permission set the user may edit. super_admin → all dynamic roles; others → roles where they hold `access.manage_<role>` (via `manageGate($role)`).
- `assignableRoles($user)` — roles the user may assign to others. super_admin → all; others → need `users.manage`, then = their manageable roles.
- `grantablePermissions($user)` — permissions the user may toggle. super_admin → whole catalog (`allPermissions()`); everyone else → capped at permissions they already hold. **This is the anti-escalation cap.**
- `PROTECTED_ROLES = ['super_admin']`.

## Preserve-locked-permissions rule
When editing a role's or user's permissions (`RolePermissionController::update`, `UserController::update`), controllers **keep permissions the editor isn't allowed to touch** and only replace the grantable ones:
```php
$selected = array_intersect($input, $grantable);
$locked = $current->pluck('name')->reject(fn($n) => in_array($n, $grantable));
$model->syncPermissions(array_unique([...$locked, ...$selected]));
```
So an admin can never strip a super_admin-only permission. Always follow this pattern for any new permission-editing action.

## User admin specifics (UserController)
- Index hides users holding a protected role (`whereDoesntHave roles in PROTECTED_ROLES`).
- Guards on every mutating action: `abort_if($user->hasRole('super_admin'), 403)`; can't delete yourself; role validated `Rule::in(assignableRoles)`.
- Create: `email_verified_at = now()`, assigns one role. Avatar upload to `avatars` public disk (replace deletes old). Soft-deletes on destroy.

## Adding a permission
`config/permissions.php` catalog → add to role `defaults` → `php artisan db:seed --class=RolesAndPermissionsSeeder` → gate with `->can('group.action')` in the controller/Form Request. Never Spatie route middleware (breaks Gate::before).

## Extending
New "management" gate for a role → `access.manage_<role>` naming (matches `Access::manageGate`). Related: `architecture-conventions`, `authentication-profile`.
