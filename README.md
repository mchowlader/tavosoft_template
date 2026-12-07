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
