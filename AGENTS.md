# AGENTS.md — TavoSoft Platform (Repository Constitution)

## Mission
Build a clean, fast, security-hardened, mobile-app-grade, **domain-agnostic** `.NET 10` reusable core platform template (`TavoSoft.Platform`) providing universal foundations every client project starts from — while keeping client hosting costs low and staying 100% ready for future `.NET MAUI` / mobile `/api/v1/*` APIs without rewrites.

## Locked 3-Project Layout (`TavoSoft.slnx`)
- `src/Contracts` (`TavoSoft.Contracts`): Pure Request/Response DTOs + `DataAnnotations` validation rules ONLY (zero DB/HTTP/EF/ASP.NET Core deps).
- `src/App` (`TavoSoft.App`): Single `.NET 10` deployable — classic ASP.NET Core MVC (`Controllers/`, `ViewModels/`, `Views/`, `Views/Shared/`) + htmx + Tailwind standalone CLI + Identity Cookie Auth + Dynamic RBAC + EF Core/PostgreSQL + Pure Single-Responsibility Handlers (`Features/`).
- `tests/Tests` (`TavoSoft.Tests`): xUnit Unit Tests + Real PostgreSQL Integration Tests + Authorization Matrix + Architecture Boundary Tests.

## Single Source of Truth (Do Not Duplicate)
- **All locked engineering, security, dual-side validation, UI reuse, Mobile-App-Feel UX, testing, and anti-hang rules** live in the path-scoped rule files under [../.agents/rules/](../.agents/rules/) (`platform-core.md`, `platform-backend.md`, `platform-ui.md`, `platform-tests.md`), plus the [tavosoft-dev skill](../.agents/skills/tavosoft-dev/SKILL.md) for the execution workflow & verification gates.
- **Roadmap & Phase Status:** [FINAL_PLAN.md](./docs/FINAL_PLAN.md)
- **Visual Design Standard ("Graphite & Paper"):** [DESIGN_SYSTEM.md](./docs/DESIGN_SYSTEM.md)
- **Architecture Decisions:** [DECISIONS.md](./docs/DECISIONS.md)
