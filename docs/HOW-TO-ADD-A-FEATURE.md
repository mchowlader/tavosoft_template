# How to Add a New Business Feature (`TavoSoft.Platform` Blueprint)

Use the `Categories` golden reference feature as the exact copy-ready template for adding any client-specific module (for example: `Products`, `Invoices`, `Appointments`, `Suppliers`) on top of `TavoSoft.Platform`.

---

## Architecture Overview (Strict Boundaries)

```text
src/Contracts/Features/<Feature>/   # Pure DTOs + DataAnnotations ONLY (0 DB/HTTP deps)
src/App/Data/Entities/              # Entity (IAuditableEntity + ISoftDeletable + uint RowVersion)
src/App/Data/Configurations/        # snake_case mapping, xmin concurrency, partial unique & filter indexes
src/App/Features/<Feature>/         # Pure Single-Responsibility Handlers (0 HttpContext) + Permissions
src/App/ViewModels/<Feature>/       # UI Page/Form ViewModels
src/App/Controllers/                # Thin MVC Controller ONLY (0 business logic, 0 DbContext)
src/App/Views/<Feature>/            # Mobile-first Razor Views + progressive htmx _Form partial
```

---

## Step 1 — Contracts First (`src/Contracts/Features/<Feature>/`)

Create `<Feature>Contracts.cs` containing only plain DTOs and `System.ComponentModel.DataAnnotations` rules:

1. Query DTO (`<Entity>QueryRequest`): `Page`, `PageSize`, `Search`, filter/sort fields, and `ToPagedRequest()`.
2. Projection DTOs (`<Entity>ListItemDto`, `<Entity>DetailDto`): include `uint RowVersion` for optimistic concurrency.
3. Mutation DTOs (`Create<Entity>Request`, `Update<Entity>Request`, `Delete<Entity>Request`): attach `[Required]`, `[TrimmedStringLength]`, `[StringLength]`, `[Range]`, `[NonEmptyGuid]`, `[RegularExpression]`.

> Never add Entity Framework, Npgsql, or ASP.NET Core packages to `TavoSoft.Contracts`. This library stays 100% portable for future `.NET MAUI` / mobile clients.

---

## Step 2 — Entity, EF Configuration & Migration (`src/App/Data/`)

1. **Entity (`Data/Entities/<Entity>.cs`):**
   - Implement `IAuditableEntity` (`created_by`, `created_at_utc`, `updated_by`, `updated_at_utc` — stamped automatically by `AuditableEntitySaveChangesInterceptor`).
   - Implement `ISoftDeletable` (`is_deleted`, `deleted_at_utc`, `deleted_by` — global query filter and soft-delete conversion handled automatically).
   - Add `public uint RowVersion { get; set; }` for PostgreSQL `xmin` optimistic concurrency.
2. **Configuration (`Data/Configurations/<Entity>Config.cs`):**
   - Explicitly bind `xmin`:
     ```csharp
     builder.Property(x => x.RowVersion)
         .HasColumnName("xmin")
         .HasColumnType("xid")
         .IsRowVersion();
     ```
   - Make uniqueness indexes soft-delete aware using PostgreSQL partial unique indexes:
     ```csharp
     builder.HasIndex(x => x.NormalizedName)
         .IsUnique()
         .HasDatabaseName("ux_<table_name>_normalized_name_active")
         .HasFilter("is_deleted = false");
     ```
   - Add indexes on every filter/sort column and non-negative `CHECK` constraints where applicable.
3. **Register & Migrate:**
   - Add `DbSet<<Entity>>` to `AppDbContext.cs`.
   - Build and run:
     ```powershell
     dotnet ef migrations add <MigrationName> --project src\App\App.csproj --output-dir Data\Migrations
     ```
   - Convert the generated `<MigrationName>.cs` namespace to a file-scoped namespace (`namespace TavoSoft.App.Data.Migrations;`) to keep zero compiler/analyzer warnings (`IDE0161`).

---

## Step 3 — Permissions & Pure Single-Responsibility Handlers (`src/App/Features/<Feature>/`)

Never place `HttpContext`, `Controller`, or `.cshtml` files inside `src/App/Features/`.

1. **`<Feature>Permissions.cs`:** Implement `IPermissionDefinition` with lowercase `feature.action` codes (`<feature>.view`, `<feature>.create`, `<feature>.edit`, `<feature>.delete`). `PermissionRegistry` and `PermissionSyncService` auto-discover and sync them into PostgreSQL at startup.
2. **Handlers (`1 Handler = 1 Responsibility`):**
   - **List/Get Handlers:**
     - Run `DtoValidator.Validate(request)`.
     - Always use `.AsNoTracking()` + explicit `.Select(x => new <Dto>(...))` column projection (never `SELECT *`).
     - Escape wildcard characters in `ILike` filters via `SqlLikeHelper.EscapeLikePattern`.
     - Return `.ToPagedResultAsync(request.ToPagedRequest(), cancellationToken)` (max page size 100).
   - **Create/Update/Delete Handlers:**
     - Run `DtoValidator.Validate(request)` first.
     - Enforce duplicate/ownership/business invariants inside DB queries and handle unique constraint races (`catch (DbUpdateException ex) when (PostgresExceptionHelper.IsUniqueViolation(ex))`).
     - Enforce `entity.RowVersion != request.RowVersion` (rejecting missing/`0` `RowVersion` as `ErrorKind.Conflict` on both updates AND deletes), set `dbContext.Entry(entity).Property(e => e.RowVersion).OriginalValue = request.RowVersion;`, and map `DbUpdateConcurrencyException` to `AppError.Conflict(...)`.
     - Call `IAuditWriter.WriteAsync(...)` on creates/updates/deletes.

---

## Step 4 — Thin MVC Controller, ViewModels & Progressive Views

1. **ViewModels (`src/App/ViewModels/<Feature>/`):**
   - Create Index, Row, and Form ViewModels + Input class mirroring `Contracts` `DataAnnotations`. Never expose EF entities directly in Views or bind parameters directly onto EF entities.
2. **Thin Controller (`src/App/Controllers/<Feature>Controller.cs`):**
   - Keep **ZERO business logic** in the Controller.
   - Inject Handlers per action using `[FromServices]` (forbidden in Controllers: `AppDbContext`, Identity managers, `TransactionRunner`, `IAuditWriter`, `IEmailSender`, `ISmsSender`, `IRequestContext`, `DtoValidator`).
   - Protect every action with `[RequirePermission(...)]` (split POST mutations onto dedicated action methods such as `Create`, `Edit`, `Delete`).
   - Support progressive enhancement cleanly:
     - `HX-Request` -> return `PartialView("_List", vm)` or `PartialView("_Form", vm)`, and on mutation success call `Response.TriggerModalCloseAndRedirect("/admin/<feature>")`.
     - Full browser request (no JS) -> return `View(vm)` and `Redirect("/admin/<feature>")`.
3. **Views (`src/App/Views/<Feature>/`):**
   - `Index.cshtml`: `_PageHeader` + `_Filters.cshtml` (use `_DateRangeFilter` whenever date-range filtering or reporting is needed) + `<div id="<feature>-list-region"><partial name="_List" /></div>`.
   - `_List.cshtml`: `<partial name="_ValidationSummary" />`, `_EmptyState` on zero items, **mobile card stack (`md:hidden`)** + **desktop table (`hidden md:block`)** via `_Row.cshtml` (using `_Button` + `_Icon` for consistent action sizing), and `_Pagination` placed **outside** the empty branch.
   - `Create.cshtml` & `Edit.cshtml`: full `_AdminLayout` wrappers around `_Form.cshtml`.
   - `_Form.cshtml`: conditionally emit `hx-post`/`hx-target="#app-modal-body"`/`hx-swap="innerHTML"` **only** when `Context.Request.IsHtmxRequest()`, include `action="..."`, **`@Html.AntiForgeryToken()`**, hidden `Input.RowVersion` on Edit, HTML5 validation attrs + `<span asp-validation-for="...">`, `ts-input` (`>= 16px`), and `<partial name="_FormActions" />` (never custom button styles or emojis).

---

## Step 5 — Wire DI & Navigation Menu (`Program.cs`)

1. Add a `<Feature>FeatureExtensions` registration class under `src/App/Features/` (`services.AddScoped<...>()` + `menu.Register(new AdminNavItem(...))`). Keep `ShowInMobileBottomNav: true` strictly limited to at most 4 top-priority items so `AdminSidebarViewComponent` (`.Take(4)`) never silently evicts core mobile navigation tabs.
2. Call `builder.Services.Add<Feature>Features();` and `app.Use<Feature>MenuRegistry();` in `src/App/Program.cs`.

---

## Step 6 — Automated Tests & Quality Gate Checklist

Before signing off any new feature:
1. Update [PermissionRegistryTests.cs](../tests/Tests/Unit/PermissionRegistryTests.cs), [ArchitectureBoundaryTests.cs](../tests/Tests/Architecture/ArchitectureBoundaryTests.cs), and [AuthorizationMatrixTests.cs](../tests/Tests/Architecture/AuthorizationMatrixTests.cs).
2. Add Real PostgreSQL 18 integration tests covering:
   - Full CRUD, search, filter, sort, `?Page=2` & `?Page=999` pagination
   - Soft-delete hiding + unique constraint reuse after soft delete
   - `xmin` optimistic concurrency conflict rejection (on updates AND deletes, including missing/`0` `RowVersion`)
   - Dual-Side Validation (HTML5 constraints + bypassed invalid POST rejection)
   - Permission matrix (GET & POST `403`/redirect without permission)
   - Global CSRF rejection (`400 Bad Request` on missing/forged `__RequestVerificationToken`)
   - Progressive htmx vs non-JS forms and AuditLog entries
3. Run:
   - `.\scripts\build-css.ps1` (after checking `src/App/Styles/input.css`)
   - `dotnet build TavoSoft.slnx -c Release` (`0 Warning(s), 0 Error(s)`)
   - `dotnet test TavoSoft.slnx -c Release` (`100% PASS` on real PostgreSQL 18)
   - `dotnet list TavoSoft.slnx package --vulnerable --include-transitive` (`0` vulnerabilities)
   - Mobile (`375px`) & Desktop (`1280px`) responsive verification (cards, bottom-sheets, zero horizontal overflow, strict CSP).
