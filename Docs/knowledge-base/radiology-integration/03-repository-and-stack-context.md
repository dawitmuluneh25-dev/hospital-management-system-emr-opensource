# Repository and technology-stack context

What exists today, verified from the checkout rather than assumed. Everything here is a constraint on
the design in `02-implementation-plan.md`; where the plan and this file overlap, the plan carries the
architecture and this file carries the file-level facts.

## 1. Repository

| Item | State |
|---|---|
| Project | Danphe EMR / HIMS (open-source hospital management system, 20+ clinical and administrative modules) |
| Working copy | fork of `hospital-management-system-emr/hospital-management-system-emr-opensource`; single remote `origin`, branch `master` |
| Top-level | `Code/` (solutions, components, web app), `Database/` (SQL scripts and a vendor backup), `Docs/`, `Flow_diagrams/`, `Print/` |
| Size profile | 1,493 `.cs` files, 3,058 `.ts` files under the SPA source |
| Solutions | `Code/Solutions/DanpheEMR.sln` — 10 project entries (8 component projects, the web app, a console playground) |
| SDK pin | `Code/Solutions/global.json` → SDK `8.0.302` (applies to that subtree only) |

## 2. Stack, with the pins that matter

| Layer | Reality |
|---|---|
| Backend | ASP.NET Core MVC 2.x (`Microsoft.NET.Sdk.Web`) on **net461** — `DanpheEMR.csproj`: `<TargetFramework>net461</TargetFramework>` |
| Language | **C# 7.3** — no records, file-scoped namespaces, nullable reference types, switch expressions, `using var` |
| Data access | **EF 6.2.0** (`System.Data.Entity`), code-first `DbContext`s, `packages.config` (not `PackageReference`), no EF migrations |
| Database | SQL Server; two databases (admin + EMR), schema delivered as SQL scripts and a `.bak`, FILESTREAM in use |
| Frontend | **Angular 7.1.0**, CLI 7.3.6, TypeScript 3.1.6, RxJS 6.4 — NgModule-era, not standalone components |
| Imaging (client) | Cornerstone **2.2.8**, cornerstone-tools 2.4.0, cornerstone-wado-image-loader 2.2.3, dicom-parser 1.8.3 |
| Cross-cutting | Serilog, Newtonsoft.Json, FluentValidation, Swashbuckle, SignalR, EPPlus/OpenXml, Audit.NET |
| Hosting | IIS via `web.config` (`AspNetCoreModule`, `startupTimeLimit="3600"`) |
| Version string | `ApplicationVersionNum` = `CMH_V3.11.11` in `appsettings.json` |

Mixed project styles — this decides where new code can go (plan §18.4):

| Project | Style | Hand-listed `<Compile Include>` entries |
|---|---|---|
| `DanpheEMR.csproj` | SDK-style | **0** — files are globbed |
| `DanpheEMR.DalLayer.csproj` | legacy | **50** |
| `DanpheEMR.ServerModel.csproj` | legacy | **670** |

Consequence: new controllers and services need no project edit; new entities and a DbContext do, which
is why the plan puts the integration domain in its own SDK-style project rather than in the two legacy
projects.

## 3. Layer placement

| Concern | Location |
|---|---|
| Controllers / Razor views | `Code/Websites/DanpheEMR/Controllers/<Module>`, `Views/<Module>` |
| Services, DTOs, mappers, validators | `Code/Websites/DanpheEMR/Services/<Module>` |
| Entities | `Code/Components/DanpheEMR.ServerModel` |
| DbContexts, DAL | `Code/Components/DanpheEMR.DalLayer` (one context per module domain) |
| Security, RBAC | `Code/Components/DanpheEMR.Security` |
| Core config, cache, enums | `Code/Components/DanpheEMR.Core` |
| DI registration | `Code/Websites/DanpheEMR/DependencyInjection/DanpheServicesExtensions.cs` |
| Base controller | `Code/Websites/DanpheEMR/Utilities/CommonController.cs` |
| SPA feature modules | `Code/Websites/DanpheEMR/wwwroot/DanpheApp/src/app/<module>` |
| SQL scripts | `Database/` (Admin-Db, EMR-Db, cleanup) |

## 4. Authentication and authorisation — the integration-critical part

| Mechanism | Detail |
|---|---|
| User session | JWT (HS256, `JwtValidMinutes` 1440) **plus** ASP.NET session (`IdleTimeout` 480 minutes) |
| Session gate | `ExceptionMiddleware` throws `SessionExpiredException` when `Session.Get<RbacUser>("currentuser")` is null |
| Consequence | A PACS, RIS or gateway process **cannot** call an existing action. Integration needs its own service identity |
| Policy filter | `Filters/AuthorizationFilter.cs` exists and works (JWT → roles → `RolePolicyService` → `ForbiddenException`, sysadmin bypass), but its only occurrence in the codebase is commented out — it has no live usage |
| RBAC data | `RBAC_Policies`, `RBAC_Roles`, mappings; resolved through `RBAC` singleton + `RolePolicyService` |
| CORS | **None** — no `AddCors`/`UseCors` in the web app. Browser callers must be same-origin |
| Rate limiting | `services.AddRateLimit(Configuration)` is registered and available |

## 5. Radiology domain as implemented

| Element | Fact |
|---|---|
| Orders/reports | `RAD_*` tables through `RadiologyDbContext` (plain `DbContext`, **not** `AuditDbContext`) |
| Imaging data | Separate `Danphe_PACS` database, `DicomDbContext` (also plain `DbContext`): `DCM_PatientStudy`, `DCM_Series`, `DCM_DicomFiles` |
| Pixel storage | `DCM_DicomFiles.FileBinaryData` (`varbinary(max)`) **and** a duplicate copy on disk, written by the ingest path |
| Ingest | `POST /api/Dicom` parses a JSON `DicomWrapperVM` envelope posted by an external listener that is not in this repository |
| Viewer | Cornerstone 2.2.8 with the `wadouri` loader, fetching `/api/Dicom/byDicomFileId` |
| Report↔requisition | 1:1 |
| Radiology controller | `Controllers/Radiology/RadiologyController.cs`, ~3,900 lines, with a large commented-out block and an orphan `PostReport` action |

**Audit gap (verified):** because both radiology contexts derive from `DbContext` rather than
`AuditDbContext`, nothing in the radiology module is audited even when `IsAuditEnable` is `true`. New
integration tables get their own context deriving `AuditDbContext`; the legacy contexts are left alone.

## 6. Integration patterns that already exist and should be reused

| Pattern | Where | What it teaches |
|---|---|---|
| Out-of-process companion service | LIS analyser integration (`LISDataBaseUrl` → `http://localhost:51422/`, `api/MachineData/`) | The EMR is a pure HTTP client of a device-facing service — exactly the shape the RIG needs |
| Credentials as configuration rows | `CORE_CFG_Parameters` (mapped per DbContext as `AdminParametersModel` / `CfgParameterModel` / `ParameterModel`), incl. a `TenantMgnt` licence row | Where endpoint credentials and feature flags belong |
| Feature flags from the database | `IsAuditEnable`, `EnableDirectFonePay`, `EnableFewaPay`, `DemoEnvironment.IsDemoEnvironment` | The mechanism for "new path, default off" |
| Response envelope | `DanpheHTTPResponse<T>` (`Results`/`Status`/`ErrorMessage`) + `InvokeHttp*Function` helpers on `CommonController` | New endpoints must look identical to old ones |
| Fire-and-forget work | `Task.Run` in existing services | A footgun, not a precedent: no durability, no retry |
| Realtime push | SignalR `FonePayHub` at `/FonePayTransactionStatus` | Available if a UI needs live status |
| Audit enrichment | `AuditDbContext` + `AddAuditCustomField("ChangedByUserId", currentUser.EmployeeId)` | How to attribute a change to a user |

## 7. Deployment model

- Single Windows host: IIS (web app) + SQL Server, with the PACS database on the same instance in the
  current environment.
- Publish is IIS xcopy/publish; app-pool recycling is routine, which is why no long-lived DICOM or MLLP
  session may live inside IIS.
- `bitbucket-pipelines.yml` builds **Angular only**, on a `node:10.15.3` image, and contains a
  non-terminating `ng build --watch` step. There is no server build, no test stage and no deploy step.

## 8. Verified absences

Each of these was checked, not assumed:

| Absent | Implication |
|---|---|
| Any DICOM library, DIMSE client/server, MWL, DICOMweb | The gateway is new code, not a wrapper |
| Any HL7 or MLLP code | Same |
| Any external PACS or RIS connector | Same |
| A study index outside `DCM_*` | Needed for fast lists and for studies that live in the PACS |
| Hosted background work (no Hangfire/Quartz/`IHostedService`) | Retries and reconciliation need a process that outlives a request — another reason for the RIG |
| EF migrations, and DDL for `RAD_*`/`DCM_*` in the repo | Schema exists only inside a 189.62 MB vendor `.bak`; new schema needs a new, additive convention |
| A radiology service layer | Logic is inline in the controller |
| CORS | Browser clients must be same-origin |
| Live use of `[AuthorizationFilter]` | Adding it to new controllers is safe and additive; adding it to legacy ones is a behaviour change |

## 9. Build and verification gates on this machine

| Gate | Command | Status |
|---|---|---|
| Server build | `msbuild Code\Solutions\DanpheEMR.sln` — or `dotnet build` with `TargetFrameworkRootPath` pointing at the net461 reference assemblies | Needs a toolchain not on `PATH` in this environment; the `.bak`-era report records a successful build with 0 errors and ~12k warnings |
| SPA build | `npm run build` in `wwwroot/DanpheApp` | Requires `--legacy-peer-deps` on install and `NODE_OPTIONS=--openssl-legacy-provider` on modern Node |
| SPA lint | `npx tslint -c tslint.json <file>` | Repo-wide lint does not finish (>12 min measured); lint only changed files |
| SPA tests | `ng test` | Karma 4.4.1 cannot capture modern Chrome in this environment |
| DDL | Run the idempotent script twice against a local dev database | No `sqlcmd` present; use SSMS |

Rule that applies to every phase: **state plainly when a gate cannot run**. A green Angular build
proves nothing about the backend or about interface behaviour.
