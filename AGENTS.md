# AGENTS.md — TavoSoft Platform (LOCKED CONSTITUTION)

## Mission
Build a clean, fast, security-hardened, mobile-app-grade, **domain-agnostic** `.NET 10` reusable core platform template (`TavoSoft.Platform`) providing universal foundations every client project starts from (User Onboarding, Visitor/Customer Registration, Account Management, Dynamic Permission-Based RBAC, Security & Audit Baseline, Mobile-App-Feel Responsive UI Shell, and 1 Golden Reference CRUD feature) — while keeping client hosting costs low and staying 100% ready for future `.NET MAUI` / mobile `/api/v1/*` APIs without rewrites.

## Locked 3-Project Architecture
1. **Solution:** `TavoSoft.slnx` containing strictly 3 projects:
   - `src/Contracts` (`TavoSoft.Contracts`): Pure Request/Response DTOs + `DataAnnotations` validation rules ONLY. Zero EF Core, Npgsql, or ASP.NET Core dependencies. Shared across Web UI, Handlers, and future `.NET MAUI` apps.
   - `src/App` (`TavoSoft.App`): Single `.NET 10` deployable using classic ASP.NET Core MVC layout (`Controllers/`, `ViewModels/`, `Views/`, `Views/Shared/`) + htmx + Tailwind CSS (standalone CLI) + ASP.NET Core Identity Cookie Auth + Dynamic Permission RBAC + EF Core/PostgreSQL + Pure Single-Responsibility Feature Handlers in `Features/`. (Future mobile API endpoints `/api/v1/*` + JWT Bearer plug directly into this same app calling the exact same Handlers.)
   - `tests/Tests` (`TavoSoft.Tests`): xUnit Unit Tests + Real PostgreSQL Integration Tests + Authorization Matrix + Architecture Boundary Tests.
2. **Strictly Domain-Agnostic Core:** Do NOT bake client-specific business modules (E-commerce, Inventory, Clinic, Coaching, etc.) into `TavoSoft.Platform`. Each client project starts from this template and adds only its own business features.
3. **Per-Client Isolation:** 1 deployable `TavoSoft.App` + 1 dedicated PostgreSQL database per client. Zero `TenantId` columns or shared databases across clients.
4. **Classic MVC + Pure Feature Handlers Layout:**
   - `src/App/Controllers/` — Thin MVC Controllers (`<Feature>Controller.cs`, ZERO business logic).
   - `src/App/ViewModels/<Feature>/` — UI ViewModels & Form Inputs.
   - `src/App/Views/<Controller>/` & `src/App/Views/Shared/` — Standard ASP.NET Core MVC Razor Views & Layouts.
   - `src/App/Features/<Feature>/` — Pure Single-Responsibility Handlers (`1 Handler = 1 Responsibility`, zero HTTP/HTML) + `<Feature>Permissions.cs`.
   - `src/App/Common/Ui/` — Tier-1 shared UI partials (`_Alert`, `_ValidationSummary`, `_Button`, `_FormActions`, `_DateRangeFilter`, `_Icon`, `_PageHeader`, `_Pagination`, `_EmptyState`, `_ConfirmDialog`). Zero Razor Pages (`PageModel`).
   - **Mandatory UI Reuse & Neutral Corporate Theme:** Keep semantic color tokens (`--ts-primary`, `--ts-surface`, `--ts-sidebar-bg`) in `src/App/Styles/input.css`, keep copy concise (zero AI fluff, zero emojis — use `_Icon`), render all buttons via `_Button` (`ButtonModel`), form footers via `_FormActions`, and report/log date filters via `_DateRangeFilter`.
   - Shared plumbing lives in `Common/`, `Data/`, `Security/`, which NEVER reference `Features/` or `Controllers/`.
5. **Thin Controllers, Zero Business Logic, Single-Responsibility Handlers:**
   - Every `Controller` / `ControllerBase` is strictly a thin HTTP transport adapter: receive request → check `ModelState.IsValid` → delegate to Feature `*Handler` via `[FromServices]` → map `Result<T>` to `View`/`PartialView`/`Redirect`/`NotFound`.
   - **NEVER write a single line of business logic inside a Controller.**
   - **FORBIDDEN inside any Controller (constructor, fields, properties, OR `[FromServices]` parameters):** `AppDbContext`/`DbContext`, `UserManager<>`, `RoleManager<>`, `SignInManager<>`, `TransactionRunner`, `IAuditWriter`, `IEmailSender`, `ISmsSender`, `IRequestContext`, `DtoValidator`.
   - Allowed non-Handler HTTP/UI helpers in Controllers ONLY: `IWebSignInService` (HTTP auth cookie transport) and `IPermissionService` (UI button visibility booleans only — never a substitute for `[RequirePermission]` attribute enforcement).
   - `Handler` = plain C# class, one use case (`1 Handler = 1 Responsibility`), uses `AppDbContext` directly, validates its input DTO + business invariants, returns `Result<T>`, **zero `HttpContext` dependency**.
6. **FORBIDDEN:** Separate Web BFF server process, Razor Pages (`PageModel`), Repository pattern, Unit-of-Work wrappers, MediatR, AutoMapper, generic base services, `TenantId` columns, Dapper, microservices, SQLite/InMemory DB test fakes.
7. **Interfaces:** ONLY at external boundaries (clock, email, SMS, file storage).
8. **Data Conventions:** `Guid` v7 IDs, `decimal` for money, UTC in PostgreSQL (`snake_case` naming), `Asia/Dhaka` display timezone, Bengali + English UI.

## Dual-Side Validation (Mandatory)
- Every user input MUST be validated on **both sides** using `TavoSoft.Contracts` DTO `DataAnnotations` as the Single Source of Truth:
  1. **UI / Client-Side:** Razor `asp-for` renders native HTML5 validation attributes + inline `asp-validation-for` messages (zero inline JS, strict CSP compliant).
  2. **Service / Handler-Side (Authoritative):** Every Handler explicitly runs `DtoValidator.Validate(request)` AND domain/DB invariant checks before writing to the database.

## Mobile-App-Feel Responsive UX (Mandatory — Verified in Black-Box QA)
- Mobile viewports (`360px–430px`, including Facebook/Messenger/WhatsApp in-app browsers) MUST feel like a **native mobile app**, never a shrunken desktop webpage:
  - Zero horizontal overflow at all breakpoints (`360px`, `375px`, `390px`, `430px`, `768px`, `1280px`).
  - App-like mobile navigation (fixed top app bar + bottom nav bar / slide-over app drawer) and desktop sidebar.
  - Responsive card lists on mobile (tables become touch-friendly cards on small screens).
  - Minimum `44x44px` touch targets, `>= 16px` input font size (prevents iOS Safari auto-zoom), `viewport-fit=cover` + safe-area padding, sticky mobile primary action CTA where appropriate.
  - Native `<dialog>` styled as a mobile bottom-sheet on small screens and centered modal on desktop.
  - Two-tier UI kit: Tier 1 shared components in `src/App/Common/Ui/` (all long Tailwind utility chains stay here); Tier 2 feature views/partials (`Index`, `Edit`, `_Form`, `_Row`, `_Filters`) in `src/App/Views/<Controller>/`; layouts in `src/App/Views/Shared/`.
  - htmx configured strictly via `<meta name="htmx-config" content='{"allowEval":false,"selfRequestsOnly":true,"includeIndicatorStyles":false}'>` with `.htmx-indicator` defined in Tailwind CSS; zero `hx-on:*` or `js:` prefixes.

## Security Rules (Never Weaken a Rule to Make a Test Pass)
1. **Deny by default:** Authenticated fallback policy on all Admin/Account routes; public routes explicitly marked `[AllowAnonymous]`.
2. **Two User Types (`Staff`, `Customer`/`Visitor`) + Unified Login (`/login`):** Both user types share one Identity table; `UserType` is hardcoded per creation flow (`Register` = `Customer`, `AcceptInvite` = `Staff`) and never bound from request input; Visitors/Customers never receive Staff roles. Public navigation and login screens MUST NEVER expose a `"Staff Portal"` link or separate `/admin/login` page — all users authenticate via `/login` and route automatically by `UserType` + permissions (`Staff` -> `/admin`, `Customer` -> `/account`).
3. **Permission-Based RBAC (`feature.action`):** Declared per feature in code, synced at startup; roles editable in DB with immediate cache invalidation; code never checks role names; protected Owner role cannot be edited, deleted, demoted, or locked out; ownership checked inside DB queries.
4. **Identity & Cookies:** ASP.NET Core Identity PBKDF2 hashing (zero custom crypto), Lockout, `SecurityStampValidator` instant session invalidation, `HttpOnly`, `Secure`, `SameSite` cookies, **Standard Global CSRF Protection** (`AutoValidateAntiforgeryTokenAttribute` registered globally in `AddControllersWithViews(...)`, explicit `@Html.AntiForgeryToken()` inside every `<form method="post">`, and `X-CSRF-TOKEN` header injection in `wwwroot/js/app.js` for htmx), local Web dev over HTTPS (`dotnet dev-certs https`). No tokens in `localStorage`/`sessionStorage`.
5. **Real Client IP:** `UseForwardedHeaders` FIRST in pipeline using configured `Proxy:KnownNetworks`/`KnownProxies` (never clear trust lists, never read `X-Forwarded-For` directly).
6. **Input, SQL & Concurrency:** DTOs only (no mass assignment), parameterized queries only (string-built SQL forbidden), `xmin` concurrency tokens on mutable entities.
7. **CSP, Headers & Rate Limiting:** Strict CSP with per-request nonces (no `unsafe-inline` scripts, no `unsafe-eval`), security headers (`X-Content-Type-Options`, `Referrer-Policy`, `Permissions-Policy`, `frame-ancestors 'none'`, no `Server` header), rate limiting on Login, Register, Password Reset (generous on public pages for shared mobile IPs).
8. **Audit & Generic Errors:** Record security & sensitive actions in `audit_logs` with real client IP. Generic auth error messages (zero user enumeration). Never log secrets or PII. Never commit secrets.

## Code Quality, Data Access, Logging & Testing
- `Nullable=enable`, `TreatWarningsAsErrors=true`, `EnforceCodeStyleInBuild=true`, `AnalysisLevel=latest`, file-scoped namespaces, `async` all the way with `CancellationToken`, zero `.Result`/`.Wait()`.
- One use case per file (~under 150 lines), indexes on filter/sort columns.
- **Strict Column Projection (No `SELECT *`):** Every read query MUST use `.AsNoTracking()` + explicit `.Select(...)` loading ONLY the expected columns needed for that DTO/view.
- **Both-Side Pagination:** Every List/Index screen MUST implement DB-level pagination (max page size 100, 64-bit offset safety) AND UI pagination controls (`_Pagination`).
- **Standard Audit Columns:** Every domain/business/config table MUST include `created_by`, `created_at_utc`, `updated_by`, `updated_at_utc` populated automatically via `IAuditableEntity` + EF `SaveChangesInterceptor`.
- **Standard Serilog + Global DB Error Logging:** Standard Serilog (`Console` + Rolling `File`, secret/PII redaction) + Global `IExceptionHandler` persisting unhandled 5xx exceptions from anywhere in the app into PostgreSQL `error_logs` (isolated DI scope + Serilog fallback if DB is down; clients see only a clean `RequestId`, never stack traces).
- Integration tests run against **real PostgreSQL** (`TEST_PG_CONNECTION` using a non-superuser `CREATEDB` role with unique per-run `tavosoft_test_<guid>` DBs dropped via `DROP DATABASE ... WITH (FORCE)`, or fallback to Testcontainers PostgreSQL).
- Every NuGet package must be verified on official `api.nuget.org`, exact-version pinned in `Directory.Packages.props`, prefer versions older than 14 days, and justified in the phase report.
- **Mandatory Black-Box QA Gate:** Every Phase must pass build (`0 warnings`), all tests, `0 vulnerable packages`, AND an independent fresh Black-Box QA subagent audit (including mobile-app-feel responsiveness + dual-side validation + security) before being marked complete.
