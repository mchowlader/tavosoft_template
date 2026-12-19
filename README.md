# TavoSoft Platform

Lean, fast, security-hardened, mobile-app-grade, **domain-agnostic** `.NET 10` reusable core platform template — providing the universal foundations every client project starts from (User Onboarding, Visitor Registration, Account Management, Dynamic Permission-Based RBAC, Security & Audit Baseline, Mobile-App-Feel Responsive UI Shell, and 1 Golden Reference CRUD feature).

Read [AGENTS.md](./AGENTS.md), [docs/FINAL_PLAN.md](./docs/FINAL_PLAN.md), [docs/DECISIONS.md](./docs/DECISIONS.md), [docs/DESIGN_SYSTEM.md](./docs/DESIGN_SYSTEM.md), and [docs/HOW-TO-ADD-A-FEATURE.md](./docs/HOW-TO-ADD-A-FEATURE.md) before making any changes.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (pinned in `global.json`)
- PostgreSQL 18+ (local installation or `docker-compose.dev.yml`)
- Local HTTPS dev certificate (`dotnet dev-certs https --trust`)

## Solution Structure (3 Projects — Zero Bloat, MAUI-Ready)

```text
TavoSoft.Platform/
  TavoSoft.slnx
  AGENTS.md                  # Engineering, security & UX constitution
  docs/
    FINAL_PLAN.md            # Locked 4-Phase Core Template roadmap & live tracker
    DECISIONS.md             # Concise Architecture Decision Records (ADRs)
    DESIGN_SYSTEM.md         # Locked "Graphite & Paper" Anti-AI-Slop Design System
    HOW-TO-ADD-A-FEATURE.md  # Step-by-step blueprint for new client business features
  src/
    Contracts/               # TavoSoft.Contracts — Pure DTOs + DataAnnotations validation (shared with UI, Handlers & future MAUI)
    App/                     # TavoSoft.App — Single .NET 10 deployable (MVC Controllers & Views + htmx + Pure Handlers + EF Core/Postgres)
  tests/
    Tests/                   # TavoSoft.Tests — Unit, Real PostgreSQL Integration, AuthZ Matrix & Architecture tests
```

## Local PostgreSQL Test Setup (No Docker Required)

Integration tests always run against **real PostgreSQL**:

1. Create a non-superuser test role with `CREATEDB`:
   ```sql
   CREATE ROLE tavosoft_test WITH LOGIN PASSWORD 'YOUR_LOCAL_TEST_PASSWORD' CREATEDB;
   ```
2. Set the `TEST_PG_CONNECTION` environment variable (never commit it):
   ```powershell
   [Environment]::SetEnvironmentVariable("TEST_PG_CONNECTION", "Host=127.0.0.1;Port=5432;Database=postgres;Username=tavosoft_test;Password=YOUR_LOCAL_TEST_PASSWORD", "User")
   ```
3. Each test run creates an isolated `tavosoft_test_<guid>` database, applies migrations, runs tests, and drops it with `DROP DATABASE ... WITH (FORCE)` on dispose.

## Build & Test

`src/App/wwwroot/css/app.css` is pre-compiled for immediate runs and CI. If you edit `src/App/Styles/input.css`, rebuild it using the standalone Tailwind v4 CLI (`tools/tailwindcss.exe`):

```powershell
.\scripts\build-css.ps1
```

```powershell
dotnet restore TavoSoft.slnx
dotnet build TavoSoft.slnx --no-restore -c Release
dotnet test TavoSoft.slnx --no-build -c Release
dotnet list TavoSoft.slnx package --vulnerable --include-transitive
```

## Visual Studio / Local Run

1. Store your local PostgreSQL connection string in `.NET User Secrets` (never commit secrets; `appsettings.Development.json` already enables `Database:AutoMigrate` for Development only):
   ```powershell
   dotnet user-secrets set "Database:ConnectionString" "Host=127.0.0.1;Port=5432;Database=tavosoft_dev;Username=tavosoft_test;Password=YOUR_LOCAL_PASSWORD" --project src/App/App.csproj
   ```
2. Press **F5** in Visual Studio (`https` profile) or run from CLI:
   ```powershell
   dotnet run --project src/App/App.csproj
   ```

## Email & Staff Invitation Delivery

- **Development (default):** When `Email:Host` is empty, `ConsoleEmailSender` prints the full email—including the 24-hour staff invite link (`/staff/accept-invite?token=...`) and 30-minute password reset link (`/reset-password?token=...`)—directly to the application console/logs.
- **Production / Staging:** Configure `Email:Host`, `Email:Port`, `Email:UseSsl`, `Email:UserName`, `Email:Password`, `Email:FromAddress`, and `Email:PublicBaseUrl` via environment variables or user-secrets (see `.env.example`) to send via `SmtpEmailSender`.

## Starting a New Client Project from This Template

Option A — PowerShell bootstrap script (zero extra setup):
```powershell
.\scripts\new-client.ps1 -ProjectName AcmeErp -DestinationPath D:\Projects\AcmeErp
```

Option B — `.NET` template engine (`.template.config/template.json`):
```powershell
dotnet new install .
dotnet new tavosoft-platform -n AcmeErp -o D:\Projects\AcmeErp
```

## Production Deployment & Database Migrations

1. Build a standalone EF Core migration bundle (since `Database__AutoMigrate` is locked to `false` in Production):
   ```powershell
   .\scripts\build-migration-bundle.ps1 -TargetRuntime linux-x64 -SelfContained
   ```
2. Apply migrations against your PostgreSQL database, then start the production container stack behind Nginx/Caddy:
   ```powershell
   docker compose -f docker-compose.prod.yml up -d --build
   ```

## Day-1 Reusable Business Primitives

- **CSV Export (`TavoSoft.App.Common.Export.CsvExportWriter`):** Streaming RFC 4180 writer with UTF-8 BOM (Bengali Excel-safe) and automatic CSV formula-injection neutralization.
- **Bangladesh Formatters (`TavoSoft.Contracts.Common.Formatting`):** `BangladeshPhone.TryNormalize(...)` (supports `01X`, `+880`, and Bengali digits) and deterministic Lakh/Crore `BangladeshMoney.FormatBdt(...)` shared across web and future `.NET MAUI` clients.
- **Print-Ready Layouts (`src/App/Styles/input.css`):** Built-in `@media print` utilities (`.ts-print-hide`, `.ts-print-only`, `.ts-print-sheet`, `.ts-print-break-avoid`) for clean invoices and reports.
- **Application-Scoped File Storage (`IFileStorage`):** Automatically creates `<Storage:RootPath>/<ApplicationName>/{public,private}` outside the publish directory on startup (safe if already present) for public assets (`/uploads/*`) and permission-gated private files.
- **Customer Admin & Signup Toggle:** `/admin/customers` directory (`customers.view`, `customers.disable`) with last-login tracking, plus a live database-backed **Allow Public Customer Registration** toggle in `/admin/settings` (`Auth:AllowPublicRegistration` provides the initial default before first save).
- **Encrypted Email Outbox & Maintenance Worker:** DataProtection-encrypted `email_outbox` with `PlatformMaintenanceWorker` (`BackgroundService`) exponential backoff retry, dead-letter handling, and automated expired-token/log cleanup (designed for single-instance VPS deployments with in-memory RBAC cache and rate limiter).
