---
name: danphe-emr-dotnet-stack
description: >-
  Development conventions for the Danphe EMR / HIMS repository (ASP.NET Core 2.x MVC on
  .NET Framework 4.6.1, C# 7.3, EF6 code-first DbContexts, SQL Server, Angular 7 SPA in
  wwwroot/DanpheApp). Use when reading, writing, refactoring or reviewing C# controllers,
  services, EF6/DAL code, Razor views, SQL scripts or Angular 7 components in this codebase,
  and when adding hospital modules (billing, ADT, pharmacy, lab, inventory, accounting).
  Derived from github/awesome-copilot "dotnet-best-practices", retargeted to this legacy stack.
metadata:
  short-description: Danphe EMR .NET Framework + Angular 7 conventions
  upstream: github/awesome-copilot/skills/dotnet-best-practices
  stack-verified: net461, ASP.NET Core 2.0, EF 6.2.0, Angular 7.1, TypeScript 3.1.6
---

# Danphe EMR — .NET + Angular Stack Conventions

Apply these rules to any code change in this repository. They replace generic modern-.NET
advice: this solution is a **legacy hybrid** and modern-language suggestions will not compile
or will diverge from house style.

## Verified stack facts

| Layer | Reality in this repo |
|---|---|
| Backend | ASP.NET Core MVC 2.x (`Microsoft.AspNetCore.*` 2.0.0) hosted on **net461** (`DanpheEMR.csproj`, `<TargetFramework>net461</TargetFramework>`) |
| Language | **C# 7.3** (no `LangVersion` override on net461 default) — no C# 8+ syntax |
| Data | **EF 6.2.0** (`System.Data.Entity`) code-first DbContexts in `Code/Components/DanpheEMR.DalLayer`, each inheriting `AuditDbContext` |
| Database | **SQL Server**, databases `Database/EMR-Db`, `Database/Admin-Db`, scripts + cleanup scripts (no EF migrations) |
| Frontend | **Angular 7.1** NgModule app in `Code/Websites/DanpheEMR/wwwroot/DanpheApp` (TypeScript 3.1.6, RxJS 6.4) |
| Cross-cutting | Serilog, Newtonsoft.Json, FluentValidation, Swashbuckle, SignalR, EPPlus/OpenXml, Audit.NET |
| Solution entry | `Code/Solutions/DanpheEMR.sln` (VS2019+, projects under `Code/Websites` + `Code/Components`) |

## Hard version constraints (C# 7.3 / net461)

- ❌ No primary constructors, records, `init`, file-scoped namespaces, global usings, nullable
  reference types, switch expressions, `using var`, `await using`, or C# 9+ pattern syntax.
- ❌ No EF Core APIs (`Microsoft.EntityFrameworkCore` names are only aliased where mixed; use
  `System.Data.Entity` for data access). `AsNoTracking`, `Include`, `Find` come from EF6.
- ❌ No .NET Standard-only or .NET 6+ packages. New dependencies must ship a `net45`/`net461` target.
- ✅ Use `Task`/`async`/`await`, `ConfigureAwait(false)` in library/DAL code, `nameof`, string
  interpolation, expression-bodied members, `var` where the type is obvious.

## Layer placement

| Concern | Location |
|---|---|
| Controllers / Razor views | `Code/Websites/DanpheEMR/Controllers/<Module>`, `Views/<Module>` |
| Business services, DTOs, mappers | `Code/Websites/DanpheEMR/Services/<Module>` |
| Entities | `Code/Components/DanpheEMR.ServerModel` |
| DbContexts, DAL helpers | `Code/Components/DanpheEMR.DalLayer` |
| Security/authorization | `Code/Components/DanpheEMR.Security` |
| Core config, caching, enums | `Code/Components/DanpheEMR.Core` |
| Angular feature module | `wwwroot/DanpheApp/src/app/<module>` |

Do not put LINQ-to-EF queries in controllers: add a method to the module's `*DbContext`
or a service in `Services/<Module>` and keep controllers thin.

## EF6 / SQL Server rules

- One DbContext per module domain (`BillingDbContext`, `AdmissionDbContext`, …); never add a
  cross-module DbContext — reuse the owning module's context.
- Lazy loading is **enabled** by these DbContexts (`Configuration.LazyLoadingEnabled = true`), so
  every navigation access can fire a query. Use explicit `Include(...)` for data you need, and do
  not rely on lazy-loaded graphs crossing a disposed context (the usual "collection is empty" bug).
- Read-only queries: `.AsNoTracking()`; avoid loading whole tables then filtering in memory.
- Raw SQL: always parameterized via `SqlParameter`/`DbContext.Database.SqlQuery<T>(...)`.
  Never string-concatenate values (patient IDs, invoice numbers) into SQL.
- Multi-table writes: wrap in `Database.BeginTransaction()` with `try/catch`, `Commit()`,
  `Rollback()`, then rethrow; set `AuditDbContext` audit fields rather than writing audit rows manually.
- `SaveChanges()` inside loops is a performance defect — batch and save once per unit of work.
- Schema changes ship as idempotent SQL scripts under `Database/`, matching existing naming;
  they must be re-runnable and must not drop patient/billing data.
- Never execute scripts against a live hospital database; limit to local dev instances and
  always state the target database before running anything.

## ASP.NET Core 2.x MVC rules

- Keep the existing response envelope `DanpheHTTPResponse<T>` / `ServerResponse`
  (defined in `Code/Websites/DanpheEMR/Utilities/CommonTypes.cs`); never invent a new JSON
  contract for an existing endpoint.
- Controller authorization is policy-based: `[AuthorizationFilter("module-policy-name")]`
  (`Filters/AuthorizationFilter.cs`, JWT + role policy). A new action without a policy attribute
  is a security regression — copy the policy name used by sibling actions in the same controller.
- Register services in `ConfigureServices.cs` / `DependencyInjection` with the correct lifetime:
  scoped for per-request DbContext-based services, singleton only for stateless caches.
- Constructor injection with `ArgumentNullException` guards and `IOptions<T>` for settings —
  no `ConfigurationManager`/static service locators in new code.
- Validate input with FluentValidation validators next to the DTO; do not rely on model binding alone.
- Log with Serilog structured properties (`Log.Information("{InvoiceNo} ...", no)`), never
  string concatenation; do not log patient identifiers beyond what the module already logs.
- Add XML documentation comments to new public types and methods (the project ships
  `DanpheEmrAPI.xml`).

## Angular 7 rules (do not modernize)

- NgModule architecture: declare components in the feature module, import
  `CommonModule`/`FormsModule`/`HttpClientModule` as the sibling modules do; no standalone
  components, no signals, no `provideHttpClient`, no `@if`/`@for` control flow.
- RxJS 6.4: pipeable operators (`map`, `switchMap`, `catchError`); import from `rxjs/operators`.
  No `firstValueFrom`/`lastValueFrom` (RxJS 7) — use `.subscribe()` or `.toPromise()`.
- HTTP via the module's service returning `Observable<T>`; keep `environment.apiUrl`-relative
  URLs, never hard-coded hosts.
- Unsubscribe with `takeUntil(destroy$)`/`OnDestroy` in components that hold subscriptions.
- Server calls go through existing `DanpheHTTPResponse`-typed handlers so error toasts behave
  consistently. Copy an existing sibling component as the template instead of writing new idioms.
- Build is `ng build` with a raised heap (`npm run build`), Angular CLI 7 / TS 3.1 — syntax that
  needs TS 4+ (satisfies, template literal types) breaks the build.

## Build & verify (pick the cheapest gate that proves the change)

```powershell
# Backend compile (net461 needs MSBuild, not `dotnet build`)
msbuild "Code\Solutions\DanpheEMR.sln" /t:Build /p:Configuration=Debug /v:m

# Frontend typecheck/build
cd "Code\Websites\DanpheEMR\wwwroot\DanpheApp"; npm run build

# Lint (Angular app) — per-file: repo-wide tslint over src/ did not finish in 12 min
npx tslint -c "Code\Websites\DanpheEMR\wwwroot\DanpheApp\tslint.json" "<path\to\changed>.ts"
```

Measured facts for this machine: no `msbuild` or `dotnet` on PATH (backend compile not
runnable here), and `tslint -p src/tsconfig.app.json` is impractically slow (killed after
12 min), so lint only the files you touched. If a build gate cannot run, say so and fall back
to static review; never claim a build or lint passed without command output.

## Working rules inside Accio

- Stay inside the workspace; use relative paths from the workspace root.
- Never read or modify `bin/`, `obj/`, `packages/`, `node_modules/`, `dist/`, `Logs/` — they are
  build output and dwarf the real sources. Grep/read sources under `Code/` only.
- Prefer targeted `grep` over recursive file scans: a full recursive walk of this repo takes
  minutes because of `node_modules` and `packages`.
- Preserve existing formatting (4-space C# blocks, CRLF files) and do not reformat untouched code.
- Verify with a compile/lint gate when feasible, then report: files changed, gate run, result.
