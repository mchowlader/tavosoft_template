# Architecture Decision Records (ADRs) — TavoSoft Platform

Locked engineering decisions for the domain-agnostic reusable core template `TavoSoft.Platform` (v2.1).

---

## ADR-001: Domain-Agnostic Reusable Core Template (Single Modular Monolith, MAUI-Ready)
- **Status:** Accepted
- **Decision:** Keep `TavoSoft.Platform` strictly domain-agnostic (universal core: Infrastructure, Identity, User Onboarding, Visitor Registration, Dynamic Permission RBAC, Security, Audit, Mobile-App-Feel UI Shell, and 1 generic CRUD reference feature). Deploy **one** `.NET 10` application (`TavoSoft.App`) plus **one** dedicated PostgreSQL database per client, referencing a pure DTO library (`TavoSoft.Contracts`).
- **Rationale:** Eliminates 2-process VPS RAM cost, BFF JWT-in-cookie complexity, refresh-rotation locks, and double HTTP/JSON hops for server-rendered HTML, while keeping all business logic in HTTP-free Handlers and shared DTOs in `TavoSoft.Contracts`.
- **Consequences:** Any client project starts cleanly from this template without stripping out unrelated business code. When a client later requests a `.NET MAUI` / Flutter mobile app, thin `/api/v1/*` JSON endpoints + JWT Bearer attach directly to the exact same Handlers with zero rewrite. Enforced by architecture tests preventing any `Controller` from referencing `AppDbContext`/`DbContext`, Identity managers, `TransactionRunner`, `IAuditWriter`, `IEmailSender`, `ISmsSender`, `IRequestContext`, or `DtoValidator`, and prohibiting Razor Pages (`PageModel`).

## ADR-002: Vertical Slice Handlers Without Repository / MediatR / AutoMapper Bloat
- **Status:** Accepted
- **Decision:** Organize features in `src/App/Features/<Feature>/`. Each use case is a plain C# Handler class using `AppDbContext` directly and returning `Result<T>`. Repository pattern, Unit-of-Work wrappers, MediatR, AutoMapper, generic base services, `TenantId` columns, and Dapper are forbidden.
- **Rationale:** Keeps code lean, fast, readable, and easy to maintain under client deadlines.
- **Consequences:** Interfaces exist strictly at external boundaries (clock, email, SMS, file storage).

## ADR-003: Single-Source-of-Truth Dual-Side Validation (UI + Service/Handler)
- **Status:** Accepted
- **Decision:** Define structural validation rules using `System.ComponentModel.DataAnnotations` directly on `TavoSoft.Contracts` DTOs.
  1. **UI / Client-Side:** Razor `asp-for` emits native HTML5 validation attributes (`required`, `maxlength`, `min`, `max`, `type`) + inline `asp-validation-for` messages with zero inline JS (strict CSP-safe).
  2. **Service / Handler-Side:** Every Handler explicitly runs `DtoValidator.Validate(request)` plus business/DB invariant checks before mutating state.
- **Rationale:** Zero extra NuGet dependencies in `Contracts`, native compatibility with MVC Views AND future `.NET MAUI` apps, instant client feedback, and un-bypassable server authority.

## ADR-004: Mobile-App-Feel Responsive UI (Classic MVC Controllers + Views + htmx + Tailwind Standalone CLI)
- **Status:** Accepted
- **Decision:** Use thin ASP.NET Core MVC Controllers (`src/App/Controllers/<Feature>Controller.cs`), UI ViewModels (`src/App/ViewModels/<Feature>/`), standard MVC Razor Views (`src/App/Views/<Controller>/*.cshtml`), and pure Single-Responsibility Handlers (`src/App/Features/<Feature>/`) with zero business logic in Controllers (strictly bind/check `ModelState` → delegate to `*Handler` via `[FromServices]` → return `View`/`PartialView`/`Redirect`/`NotFound`). Build mobile-first UI that feels like a native mobile app on `360px–430px` viewports (including Facebook/Messenger in-app browsers): fixed top app bar + bottom nav / slide-over app drawer, card-transformed lists on mobile, `>= 44x44px` touch targets, `>= 16px` inputs, native `<dialog>` bottom-sheets on mobile, sticky bottom primary CTA, zero horizontal overflow.
  - **Two-Tier Component Layout & Mandatory Reuse:** Shared UI kit in `Common/Ui/` (`_Button`, `_FormActions`, `_DateRangeFilter`, `_Icon`, `_PageHeader`, `_Pagination`, `_EmptyState`, `_Alert`, `_ValidationSummary`, `_ConfirmDialog`; all semantic theme CSS variables and utility classes stay in `Styles/input.css` + `Common/Ui/`). Feature views NEVER duplicate bespoke button styles, emojis, AI hero fluff, or custom date-range filter markup; layouts live in `Views/Shared/`.
  - **htmx + Strict CSP:** Vendored locally with `<meta name="htmx-config" content='{"allowEval":false,"selfRequestsOnly":true,"includeIndicatorStyles":false}'>`, `.htmx-indicator` in Tailwind CSS, zero inline JS, zero `hx-on:*` or `js:` prefixes.
- **Consequences:** Every UI phase is verified on both `375px` mobile and `1280px` desktop during Independent Black-Box QA.

## ADR-005: ASP.NET Core Identity Cookie Auth, Onboarding & Dynamic Permission RBAC
- **Status:** Accepted
- **Decision:** Use ASP.NET Core Identity with `AppUser` (`Guid` v7) + `UserType { Staff, Customer }` in one table (`UserType` hardcoded per flow, never bound from requests; Visitors/Customers never hold Staff roles). Support Owner one-time bootstrap, Visitor self-registration, Staff token-based onboarding (Staff never self-register), **one unified `/login` / password reset flow** (zero public `"Staff Portal"` links or separate `/admin/login`; login automatically routes `Staff` -> `/admin` and `Customer` -> `/account`), Lockout, `SecurityStampValidator` instant revocation, `HttpOnly`/`Secure`/`SameSite` cookies, and local HTTPS (`dotnet dev-certs https`).
  - Permissions (`feature.action`) are declared per feature in code and synced at startup; roles and role-permissions are editable in PostgreSQL with immediate cache invalidation; code never checks role names; protected `Owner` role cannot be edited, deleted, demoted, or disabled when last Owner.
- **Consequences:** Verified automatically by an Authorization Matrix test proving zero unprotected Admin/Account routes.

## ADR-006: Defense-in-Depth Baseline (ForwardedHeaders, CSP, Rate Limiting, Concurrency, Audit & DB Error Logging)
- **Status:** Accepted
- **Decision:** `UseForwardedHeaders` first in pipeline (configured `Proxy:KnownNetworks`/`KnownProxies`, never clear trust lists, never read `X-Forwarded-For` directly); strict CSP nonces & security headers; **Standard Global CSRF Protection** via `AutoValidateAntiforgeryTokenAttribute` registered globally in `AddControllersWithViews(...)`, explicit `@Html.AntiForgeryToken()` in every `<form method="post">`, and `X-CSRF-TOKEN` header injection in `wwwroot/js/app.js` for htmx; rate limiting on Login, Register, Password Reset (generous on public pages for shared mobile IPs); `xmin` concurrency tokens on mutable entities; `audit_logs` table recording security & sensitive actions with real client IP; mandatory `created_by`, `created_at_utc`, `updated_by`, `updated_at_utc` columns on every domain table via `IAuditableEntity` + EF `SaveChangesInterceptor`; standard Serilog (Console + Rolling File + redaction) + Global `IExceptionHandler` persisting unhandled 5xx exceptions to PostgreSQL `error_logs` via an isolated DI scope (with Serilog fallback if DB is down, returning only `RequestId` to clients).
- **Consequences:** All read queries enforce `.AsNoTracking()` + explicit `.Select(...)` column projections (zero `SELECT *`), and all Index/List pages enforce both DB-level pagination (max 100) and UI pagination controls.

## ADR-007: Real PostgreSQL Integration Testing (Zero Fake DBs)
- **Status:** Accepted
- **Decision:** All integration tests run against real PostgreSQL (never SQLite or EF Core InMemory). When `TEST_PG_CONNECTION` is configured (non-superuser `CREATEDB` role on local PostgreSQL 18 or GitHub Actions `postgres:18-alpine` service), each test run creates a unique `tavosoft_test_<guid>` database, applies migrations, runs tests, and drops it with `DROP DATABASE ... WITH (FORCE)`. When unset, falls back to `Testcontainers.PostgreSql`.

## ADR-008: Strict Compiler, Analyzer, Package & Black-Box QA Gates
- **Status:** Accepted
- **Decision:** Enforce `Nullable=enable`, `TreatWarningsAsErrors=true`, `EnforceCodeStyleInBuild=true`, `AnalysisLevel=latest`, central exact package pinning (`Directory.Packages.props`, prefer versions > 14 days old), vulnerability scanning in CI, and an independent fresh Black-Box QA subagent audit before marking any Phase complete.

## ADR-009: Explicit Deferrals Until Needed on Real Client Projects
- **Status:** Accepted
- **Decision:** Defer client-specific business domains (E-commerce, Inventory, etc.), `/api/v1/*` JWT + refresh token rotation (until a client requests a mobile app), optional TOTP MFA, separate `migrator`/`app` DB role split + `tools/Migrator`, and multi-client fleet scripts until after Core Template v1.0 is completed.
