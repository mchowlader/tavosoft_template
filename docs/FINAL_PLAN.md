# TavoSoft Platform — Final Locked Core Template Plan (4 Phases)

**Version:** 2.1 (Locked — Domain-Agnostic Reusable Core Template)  
**Owner:** MCH (TavoSoft)  
**Goal:** Build and finish a lean, industrial-standard, security-hardened, mobile-app-grade **Reusable Core Platform Template (`TavoSoft.Platform`)** covering all universal building blocks every client project needs (User Onboarding, Visitor Registration, Account Management, Dynamic Role & Permission RBAC, Security & Audit Baseline, Mobile-App-Feel Responsive UI Shell, and 1 Golden Reference CRUD Feature) — with zero client-specific domain bloat and zero over-engineering.

> **Founder & Architect Lock Rule:** Stay strictly inside the active Phase. Do NOT add client-specific business modules (E-commerce, Inventory, Clinic, etc.) into the core template, and do NOT pull deferred enterprise complexity into Phases 1–4. Every Phase requires `0 warnings`, 100% passing real-PostgreSQL tests, and a PASS from an independent Black-Box QA subagent before moving on.

## Section Index (Read Only Needed Range)
- Live Phase Tracker: `L19-L28`
- Phase 1 — Core Foundation & Real PostgreSQL Harness: `L33-L43`
- Phase 2 — Identity, Onboarding, Dynamic RBAC & Audit: `L46-L63`
- Phase 3 — Mobile-App-Feel UI Shell & Admin Screens: `L66-L82`
- Phase 4 — Golden Reference Feature (`Categories`) & Sign-Off: `L85-L97`
- Explicitly Deferred Scope: `L100-L106`

---

## Live Phase Tracker

| Phase | Title | Status | Gate |
| :--- | :--- | :--- | :--- |
| **Phase 0** | Clean 3-Project Bootstrap, Rules & Skill Lock | `DONE` | Build `0 warnings`, Arch Boundary tests PASS, `0` vulns |
| **Phase 1** | Core Foundation & Real PostgreSQL Harness | `DONE` | 36/36 PASS on real PostgreSQL 18, 20/20 QA findings fixed, 0 warnings, 0 vulns |
| **Phase 2** | Identity, User Onboarding, Visitor Registration, Dynamic Permission RBAC & Audit | `DONE` | 57/57 PASS on real PostgreSQL 18 (44 Unit/Arch + 13 PostgresIntegration), 16/16 QA findings fixed, 0 warnings, 0 vulns, Black-Box QA PASS |
| **Phase 3** | Mobile-App-Feel UI Shell + Auth, Onboarding, Account, Staff, Roles & Audit UI | `DONE` | 69/69 PASS on real PostgreSQL 18 (Classic MVC `Controllers/` + `ViewModels/` + `Views/` + pure `Features/` Handlers, global CSRF, zero-logic Controllers, arch/AuthZ matrix & Web UI integration tests), 9/9 + 5/5 Black-Box QA findings fixed, 0 warnings, 0 vulns, Black-Box QA PASS |
| **Phase 4** | Golden Reference Feature (`Categories`) & Template v1.0 Sign-Off | `DONE` | 73/73 PASS on real PostgreSQL 18 (`Categories` CRUD, search/filter/sort, pagination, soft-delete unique reuse, `xmin` concurrency on update & delete, AuthZ matrix, progressive htmx/_Form), Anti-AI-Slop Design System (`DESIGN_SYSTEM.md` + `ArchitectureBoundaryTests` enforcement), `HOW-TO-ADD-A-FEATURE.md`, 5/5 QA findings fixed, 0 warnings, 0 vulns, Final Template v1.0 Black-Box QA PASS |
| **v1.1** | Production Ops, Template Cloning & Day-1 Primitives (Steps 3–5) | `DONE` | Non-root multi-stage `Dockerfile` + `docker-compose.prod.yml` + EF migration bundle script, semantic feature composition (`PlatformFeatureExtensions`), `.template.config/template.json` + `scripts/new-client.ps1`, streaming CSV export (UTF-8 BOM + formula-injection guard), BD phone/money formatters (`Contracts`), `@media print` utilities, bilingual `EN/BN` UI, docs synced |
| **v1.2** | App-Wise Storage, Customer Admin, Signup Toggle & Outbox Worker | `DONE` | Unified `IFileStorage` (`<StorageRoot>/<ApplicationName>/{public,private}` outside publish), `Auth:AllowPublicRegistration` toggle, `AppUser.LastLoginAtUtc` + Customer Directory (`customers.view`, `customers.disable`), DataProtection-encrypted `email_outbox` + `PlatformMaintenanceWorker` retry/cleanup, EF migration, tests & Black-Box QA |

---

## Detailed Phase Scope & Acceptance Criteria

### Phase 1 — Core Foundation & Real PostgreSQL Harness
**Scope:**
1. `TavoSoft.App`: Clean thin `Program.cs` composition (`AddXxx` / `MapXxx`), Options pattern with `ValidateDataAnnotations().ValidateOnStart()`, Response Compression (Brotli + Gzip) + `MapStaticAssets()`, and `Database:AutoMigrate = false` production guard.
2. `Common/`: `Result<T>` & typed `AppError`, `DtoValidator` (shared server-side `DataAnnotations` validation helper), `IRequestContext` (real IP, UserAgent, RequestId, UserId), `IClock` (`SystemClock` + `Asia/Dhaka` display helper), `PagedRequest`/`PagedResult<T>` (strict DB+UI pagination contract, max page size 100, 64-bit offset overflow check).
3. `Data/`: `AppDbContext` (EF Core + Npgsql with `EnableRetryOnFailure` + `TransactionRunner` execution strategy helper, `snake_case` naming, `Guid` v7 IDs, UTC timestamps, `ApplyConfigurationsFromAssembly`, `IAuditableEntity` with mandatory `created_by`, `created_at_utc`, `updated_by`, `updated_at_utc`, `ISoftDeletable` with global query filter + `is_deleted`/`deleted_at_utc`/`deleted_by`, auto-stamped via `SaveChangesInterceptor`, `error_logs` table + entity config, baseline EF Core migration).
4. **Standard Serilog + Global Exception Handler:** Standard Serilog (`Serilog.AspNetCore` with Console + Rolling File sinks, `RequestId`/`TraceId` enrichment, redaction of cookies/passwords/Authorization headers) + Global `IExceptionHandler` writing unhandled 5xx exceptions from anywhere in the app to PostgreSQL `error_logs` (isolated DI scope with safe Serilog fallback if DB is unreachable; returns clean error/ProblemDetails with `RequestId` and zero stack traces to clients).
5. Security & Ops Baseline: `UseForwardedHeaders` first (configured `Proxy:KnownNetworks`/`KnownProxies` via `.NET 10` `KnownIPNetworks`, `ForwardLimit`, never clear trust lists), Security Headers + per-request CSP nonces, HTTPS redirection + HSTS outside Development, `AllowedHosts` from config, built-in Rate Limiter policies (Login, Register, Reset, Public, Authenticated), `/health/live` & `/health/ready` (DB check).
6. `TavoSoft.Tests`: Real PostgreSQL test fixture (`TEST_PG_CONNECTION` → unique `tavosoft_test_<guid>` DB → migrate → `DROP DATABASE ... WITH (FORCE)` on dispose; fallback to `Testcontainers.PostgreSql`) + `WebApplicationFactory<AppAssembly>`.

**Acceptance:** `0 warnings`, `/health/ready` green on real PostgreSQL, spoofed `X-Forwarded-For` ignored & trusted proxy honored, unhandled exception writes a sanitized row to `error_logs` and hides stack trace from client, `IAuditableEntity` & `ISoftDeletable` work cleanly, `DtoValidator` & pagination & rate limit tests pass, Independent Black-Box QA PASS.

---

### Phase 2 — Identity, User Onboarding, Visitor Registration, Dynamic Permission RBAC & Audit
**Scope:**
1. **Identity & Dual User Types:** ASP.NET Core Identity with `AppUser` (`Guid` v7) and `UserType { Staff, Customer }` in one table (`UserType` hardcoded per flow, never read from request DTO; Customers/Visitors never receive Staff roles).
2. **Auth Security:** Strong password policy (min length 10, common-password rejection), Lockout, `SecurityStampValidator` (short interval so disabled users or password changes revoke sessions immediately), `HttpOnly` + `Secure` + `SameSite` Cookie Auth, Antiforgery on every POST, generic auth error responses (zero account enumeration).
3. **User Onboarding & Account Flows:**
   - **Owner Bootstrap:** One-time setup flow when zero Owners exist (no hardcoded default credentials anywhere; disabled once an Owner exists).
   - **Visitor / Customer Self-Registration:** Public registration (email/phone configurable) with `IEmailSender`/`ISmsSender` abstraction (Development logs safely to console) + profile & password change/reset.
   - **Staff Onboarding:** Authorized admin creates/onboards a Staff member via one-time hashed short-lived onboarding/invite token (Staff sets their own password; Staff can NEVER self-register).
   - **User Lifecycle:** Disable and enable users (never hard-delete); password reset revokes active sessions and sends security notification.
4. **Dynamic Permission-Based RBAC (`feature.action`):**
   - Each feature declares permissions in `<Feature>Permissions.cs` via a marker interface; synced to `permissions` table at startup (code is source of truth).
   - Editable `roles` and `role_permissions` in PostgreSQL; custom policy provider + handler (`.RequirePermission(...)` / `[RequirePermission(...)]`); in-memory permission cache invalidated immediately on role/assignment change.
   - Protected `Owner` system role with all permissions (cannot be edited, deleted, demoted, or disabled when last Owner).
5. **Audit Logging (`audit_logs`):** Records security events (login success/fail, lockout, registration, staff onboarding, password change/reset, role/permission changes, user disable/enable) and sensitive entity changes with real client IP from `RequestContext`.
6. **Automated Gates:** Authorization Matrix test (proves zero unprotected Admin/Account routes) + Architecture boundary tests (Controllers have zero business logic and zero forbidden DB/Identity/Handler dependencies, zero Razor Pages `PageModel`, `Handler` never touches `HttpContext`, no raw SQL string interpolation, no direct `X-Forwarded-For` reads).

**Acceptance:** Every auth, visitor registration, staff onboarding, lockout, disable-revocation, dynamic RBAC, Owner-protection, audit, and boundary test passes on real PostgreSQL + fresh Independent Black-Box Security QA PASS.

---

### Phase 3 — Mobile-App-Feel UI Shell + Auth, Onboarding, Account, Staff, Roles & Audit UI
**Scope:**
1. **Frontend Foundation (Zero Node.js):** Tailwind CSS standalone CLI (`input.css` implementing the locked `"Graphite & Paper"` Design System in `docs/DESIGN_SYSTEM.md` with `--ts-*` neutral paper/graphite tokens + muted teal accent `#0F6B5F`, zero AI blue/purple utilities, explicit `.htmx-indicator` CSS, Bengali + English system font stack) + locally vendored `htmx` (`allowEval: false`, `selfRequestsOnly: true`, `includeIndicatorStyles: false`).
2. **Two-Tier Component UI Kit:**
   - `Common/Ui/`: Shared UI kit (`Button`, `FormField`, `Alert`, `Pagination`, `Modal` native `<dialog>`, `PageHeader`, `EmptyState`). All long Tailwind utility chains live strictly here.
   - `Views/Shared/`:
     - `_PublicLayout`: Mobile-app-feel public shell (fixed top app bar + bottom mobile nav bar + clean responsive container).
     - `_AdminLayout`: Mobile-app-feel admin shell (fixed top bar + slide-over app drawer + bottom quick nav on mobile; permission-filtered sidebar ViewComponent fed by Menu Registry on desktop).
3. **Complete Universal Auth, Onboarding & Admin Screens (Thin MVC Controllers + Pure Handlers + Dual-Side Validation):**
   - **Public / Visitor:** Home/Welcome shell, Visitor Registration, Login (`/login`), Forgot/Reset Password, Account Profile & Change Password, Logout.
   - **Staff / Admin:** Staff Login (`/admin/login`), Staff Onboarding Acceptance (set password via invite link), Access Denied (`403`), Change Password.
   - **Staff Administration:** Staff list (touch-friendly cards on mobile, table on desktop, search + pagination), Onboard/Invite Staff modal/page, Disable/Enable, Assign Roles.
   - **Roles & Dynamic Permission Matrix:** Role list, Create/Edit Role, feature-grouped permission checkboxes (read-only Owner role).
   - **Audit & Error Log Viewers:** Paginated audit timeline (`audit.view`) and unhandled 5xx Error Log viewer (`logs.view`, searchable by `RequestId`) with filters.

**Acceptance:** Full end-to-end flow works cleanly in browser on BOTH `375px` mobile (feels like a native mobile app — zero horizontal overflow, `>= 44px` tap targets, `>= 16px` inputs, bottom-sheet `<dialog>` modals) AND `1280px` desktop; Dual-Side Validation (UI + Handler) verified; Independent Black-Box QA PASS.

---

### Phase 4 — Golden Reference Feature (`Categories`) & Template v1.0 Sign-Off
**Scope:**
1. Generic CRUD Reference Slice (`src/App/Features/Categories/` + `src/Contracts/Features/Categories/`) showing the exact blueprint every future client business feature will copy:
   - `Category` entity + EF config (`xmin` concurrency token, filter/sort indexes, soft delete)
   - `CategoriesPermissions` (`categories.view`, `categories.create`, `categories.edit`, `categories.delete`)
   - Plain Handlers (`ListCategoriesHandler`, `GetCategoryHandler`, `CreateCategoryHandler`, `UpdateCategoryHandler`, `DeleteCategoryHandler`) with `DtoValidator` + uniqueness/concurrency checks
   - Thin MVC Controller + Standard MVC Views (`Controllers/CategoriesController.cs` + `Views/Categories/{Index, Edit, _Form, _Row, _Filters}` + `ViewModels/Categories/`) using the progressive `_Form` pattern (htmx bottom-sheet/modal with JS, full page without JS), permission-gated buttons & handlers
2. `docs/HOW-TO-ADD-A-FEATURE.md` documenting step-by-step how to add any new client business feature on top of `TavoSoft.Platform`.
3. Unit + Real PostgreSQL Integration + Concurrency + AuthZ Matrix tests.
4. **Final Template v1.0 Independent Black-Box QA Pass** (Full Security + Dual-Side Validation + Mobile-App-Feel Responsive UX + Architecture compliance audit).

**Acceptance:** `TavoSoft.Platform` v1.0 is 100% finished, clean, battle-tested, and ready to build ANY client application (E-commerce, Inventory, Clinic, Coaching, Distribution, etc.) on top of it!

---

## Explicitly Deferred Until Needed on Real Client Projects
- Client-specific business features (E-commerce Storefront, Products, Checkout, Orders, Inventory, POS, Clinic, etc. — added per client project on top of this finished core template).
- `/api/v1/*` JSON Endpoints + JWT Bearer + Refresh Token Rotation (plug cleanly onto existing Handlers when a client requests a `.NET MAUI` / Flutter mobile app).
- Optional TOTP MFA + Recovery Codes.
- Separate `migrator` vs `app` DB role split + `audit_logs` DB-level `REVOKE` + `tools/Migrator` CLI.
- Multi-client fleet automation (`clients.yaml`, `scripts/provision-client-db`, `new-feature` scaffolding script).
- Playwright full E2E suite & k6 load benchmarks.
