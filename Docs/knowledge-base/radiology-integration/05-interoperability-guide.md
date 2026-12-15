---
name: danphe-radiology-interop
description: >-
  Implementation guide for adding PACS/RIS interoperability to the Danphe EMR radiology
  module: DICOM (C-STORE, C-FIND, MWL), DICOMweb (QIDO-RS, WADO-RS, STOW-RS), HL7 v2.5.1
  over MLLP (ADT^A08/A40, ORM^O01, ORU^R01, MDM^T02), FHIR R4 read API, the out-of-process
  Radiology Integration Gateway (RIG), the RAD_INT_* index and messaging tables,
  service-identity authentication, study-scoped viewer tokens and ATNA-style audit. Use when
  implementing, reviewing or extending anything in Docs/Radiology-Integration-Implementation-Plan.md,
  when writing new controllers under /api/Integration/Radiology or /api/RadiologyStudies, when
  building the RIG Windows service, or when testing against a test PACS/RIS. Additive and
  backward-compatible by construction: it never edits legacy radiology routes, tables or screens.
metadata:
  short-description: Danphe EMR radiology / PACS / HL7 interop implementation
  provenance: repo-authored; no third-party skill text copied
  seed-reference: anthropics/healthcare@fhir-developer — REST/error-semantics framing only
  evidence: Docs/Radiology-Integration-Implementation-Plan.md + DICOM PS3.x / HL7 v2.5.1 / IHE Radiology
  stack-verified: net461 EMR + .NET 8 RIG, EF6, SQL Server, Angular 7
---

# Danphe EMR — Radiology Interoperability Implementation

Read this together with `danphe-emr-dotnet-stack`. That skill owns *how to write code in this
repository*; this one owns *what to build, where the boundary sits, and what must not change*.

| Question | Skill |
|---|---|
| C# 7.3 / EF6 / Angular 7 syntax, controller conventions, build gates | `danphe-emr-dotnet-stack` |
| DICOM, DICOMweb, HL7, FHIR, gateway boundaries, interop data model, audit | this skill |

The design being implemented is `Docs/Radiology-Integration-Implementation-Plan.md`. If the plan
and this skill disagree, the plan wins for architecture and this skill wins for interface detail;
record the conflict rather than silently choosing.

## The four rules that outrank everything

1. **Additive only.** New tables, new routes, new files. No `ALTER`/`DROP` on existing tables or
   columns, no change to `api/Radiology*`, `api/Dicom*`, `RAD_*` or `DCM_*` contracts.
2. **Flags default off.** Every new path is gated by a `CORE_CFG_Parameters` value in the
   `Radiology` group (read via `AdminParametersModel.CfgParameters`), so a release can be rolled
   back by flipping config, not by reverting code.
3. **The legacy path survives permanently.** `POST /api/Dicom` (JSON `DicomWrapperVM` ingest) and
   the Cornerstone 2.2.8 `wadouri` viewer keep working. Modalities that cannot speak DICOM will
   keep using them for years.
4. **Machine callers never depend on the session.** `ExceptionMiddleware` throws
   `SessionExpiredException` when `Session.Get<RbacUser>("currentuser")` is null, so a PACS, RIS or
   the RIG cannot call an existing action. New integration endpoints use service identity, not
   session — see `references/security-audit.md`.

If a task appears to require breaking one of these, stop and raise it. Do not "temporarily" relax
one to make a phase compile.

## System boundaries

| Component | Owns | Never does |
|---|---|---|
| **EMR (IIS, net461)** | Orders/requisitions, reports, billing, patients, RBAC, the study *index* | Touch pixel data for new studies; hold DICOM or MLLP sockets |
| **RIG (Windows Service, .NET 8)** | DICOM SCP/SCU, DICOMweb proxy, MLLP listener/sender, retries, outbox, reconciliation | Author reports; own clinical or billing state |
| **PACS** | Pixel archive, retention, storage commitment | Order or report management |
| **RIS** (when present) | Order authoring and/or report authoring, per decision D1 | Patient demographics master |
| **Viewer (browser)** | Rendering, hangs off DICOMweb through the RIG | Hold PACS credentials or raw PACS URLs |

The RIG is a separate process because IIS recycles app pools (no long-lived DIMSE/MLLP sessions),
because DICOM/HL7 libraries need modern targets, and because modality/RIS traffic must not be
exposed through the web tier. This mirrors the existing LIS pattern, where the EMR is a pure HTTP
client of an out-of-process device listener.

## Where the code goes

| Artifact | Path |
|---|---|
| New EMR controllers | `Code/Websites/DanpheEMR/Controllers/RadiologyIntegration/` |
| New services, DTOs, validators | `Code/Websites/DanpheEMR/Services/RadiologyIntegration/` |
| New entities + `RadiologyIntegrationDbContext` | `Code/Components/DanpheEMR.RadiologyIntegration/` — new net461 SDK-style project (plan §18.4; do **not** add them to the legacy `ServerModel`/`DalLayer` projects, which list 670 and 50 files by hand) |
| DTOs shared with the RIG | `Code/Components/DanpheEMR.Contracts/` — new `netstandard2.0`, consumed by net461 and net8 |
| DI registration | `Code/Websites/DanpheEMR/DependencyInjection/DanpheServicesExtensions.cs` |
| DDL | `Database/Incremental/RAD_INT_001_tables.sql`, `_002_indexes.sql`, … |
| RIG solution | `Code/RadiologyGateway/` (new solution; do not add to `DanpheEMR.sln`) |
| SPA routes/components | `wwwroot/DanpheApp/src/app/radiology/` (new routes only) |

`CommonController` (`Code/Websites/DanpheEMR/Utilities/CommonController.cs`) already exposes
`connString`, `connStringAdmin`, `connStringPACSServer`, `IsAuditEnabled` and the
`InvokeHttpGet/Put/PostFunction*` helpers. Use them; do not hand-roll response envelopes.

## Audit finding to respect

`RadiologyDbContext` and `DicomDbContext` derive from plain `DbContext`, **not** `AuditDbContext`,
so nothing in the radiology module is audited today even when `IsAuditEnable` is true. The new
`RadiologyIntegrationDbContext` must derive from `AuditDbContext` so `AddAuditCustomField` and
Audit.NET work for order/report-affecting changes. Do not "fix" the two legacy contexts — that
would change existing behaviour.

## Phase gates

Build strictly in this order. Each phase is independently shippable and reversible; do not start
the next while the previous exit criteria are unproven.

| Phase | Build | Exit criteria |
|---|---|---|
| 0 | Nothing. Decisions D1–D8 in plan §17, PACS/RIS conformance statements, AE-title and IP matrix, baseline legacy-viewer smoke test | Decisions signed; firewall and certificate requests raised |
| 1 | `RAD_INT_*` tables + incremental scripts; `IntegrationTokenConfig`; `ServiceIdentityAttribute`; `IRadiologyIntegrationService` skeleton; RIG service shell with `/health`; log redaction | RIG runs as a service, authenticates, reads/writes the index; flags off ⇒ zero behaviour change |
| 2 | C-STORE SCP, forward to PACS (C-STORE or STOW-RS), STOW-RS inbound, study registration API, index, unmatched queue, outbox/retry, reconciliation | A modality pushes a study end-to-end into PACS and the index; failure injection recovers without loss |
| 3 | QIDO/WADO through RIG, viewer tokens, new study list/tabs in SPA, legacy coexistence | A radiologist reads a new study in the modern viewer; legacy studies still open in the old one |
| 4 | MLLP listener/sender, ADT^A08/A40, ORU^R01 text + encapsulated PDF, message log, dead letter, operator screen | ADT updates propagate; an external report lands as a signed report row; NAKs are diagnosable and replayable |
| 5 | ORM^O01 both directions, accession correlation, MWL C-FIND SCP, order/report ownership switch, legacy blob re-push | Orders flow per D1; technologist sees the worklist on the modality; legacy studies archived to PACS |
| 6 | State machine + SLA timers + worklists + critical-result notification + turnaround dashboards + optional FHIR read API | Turnaround measured; critical results acknowledged; FHIR serves ImagingStudy/DiagnosticReport |

Deriving a new `RAD_INT_*` table, endpoint or message type is normal. Changing an existing
`RAD_*`/`DCM_*` shape, or adding a column to one, is not — raise it as a separate change.

## Interface quick rules

**DICOM.** `accession = RAD-{ImagingRequisitionId:D8}`. `PatientID` is `PAT_Patient.PatientCode`
plus an explicit issuer; a study whose identity does not resolve goes to `RAD_INT_UnmatchedStudy`,
never into an orphan row. Query-before-store on `StudyInstanceUID`; C-STORE success means the
object is committed to the inbox table, not merely received on the wire. Full detail:
`references/dicom-gateway.md`.

**HL7.** One MLLP frame = one message; ACK only after the inbox commit, and a NAK must name the
failing segment and field. Use `MSH-10` for idempotency, `MSH-9` for dispatch, and pass `Z*`
segments through untouched. Full segment-level detail: `references/hl7v2-messages.md`.

**Mappings.** Patient, visit, order, procedure, study, report text, status and performer map across
`PAT_*`/`RAD_*` → DICOM → HL7 → FHIR. Use the tables in `references/data-mappings.md`; do not
improvise a mapping in code.

**Reliability.** Persist before acknowledging; at-least-once outbound with a unique
`IdempotencyKey`; exponential backoff 1 min → 1 h capped at 24 h; never retry a protocol-level
rejection; dead-letter with operator replay. Full contract: `references/testing-and-ops.md`.

**API shape.** New endpoints keep the house shape — `[Route("api/[controller]")]`,
`DanpheHTTPResponse<T>` (`Results`/`Status`/`ErrorMessage`), `InvokeHttp*Function`, FluentValidation
next to the DTO. There is **no CORS** in `Startup.cs`, so a browser on another origin cannot call
the EMR directly; the SPA is same-origin and the RIG is server-to-server.

## Verification gates

Cheapest gate that proves the change. Run only what the change needs.

```powershell
# Backend compile — needs MSBuild/VS; NOT available on this machine (no msbuild, no dotnet)
msbuild "Code\Solutions\DanpheEMR.sln" /t:Build /p:Configuration=Debug /v:m

# RIG build (when the .NET 8 SDK exists)
dotnet build "Code\RadiologyGateway\DanpheRadiologyGateway.sln"
dotnet test  "Code\RadiologyGateway\DanpheRadiologyGateway.sln"

# Angular — per-file lint only; repo-wide tslint over src/ does not finish (>12 min measured)
cd "Code\Websites\DanpheEMR\wwwroot\DanpheApp"; npx tslint -c tslint.json "<changed>.ts"

# DDL — idempotent by construction: run twice against a local dev database, expect no error
#   (no sqlcmd on this machine; use SSMS/Azure Data Studio)
```

State plainly when a gate cannot run. Never report an unverified build, lint or DDL apply as
passing. Treat `bin/`, `obj/`, `packages/`, `node_modules/`, `dist/`, `Logs/` as generated: never
read, edit or recursively scan them.

## Anti-patterns this plan exists to prevent

- Storing new pixel data in `varbinary(max)` — the reason scans are slow and the backup is 190 MB.
  New studies are PACS-only (`StorageBackend='PACS'`).
- Making the RIG write `RAD_PatientImagingReport` directly. It calls the EMR API so validation,
  audit and billing stay in one place.
- Speaking to the PACS from the browser. PHI-bearing URLs and PACS credentials never leave the
  server; the browser gets a 5-minute study-scoped token.
- Adding `[AuthorizationFilter]` to `RadiologyController`/`DicomController` inside this work. It is
  a behaviour change and belongs to a separately approved hardening task.
- Reusing the user JWT key for machine tokens. Separate issuer, audience and key.
- Swallowing interface errors the way the LIS integration does. Every failure lands in
  `RAD_INT_MessageLog` with a correlation id.
- Refactoring the 3,900-line `RadiologyController` or deleting its commented-out block while
  "passing through". It is untested; leave it alone until Phase 6 has coverage.
- Renumbering or re-deriving accession numbers after go-live. `RAD-{id:D8}` is the join key for
  every interface.

## Reference files

| File | Contents |
|---|---|
| `references/dicom-gateway.md` | DIMSE and DICOMweb conformance, AE titles, transfer syntaxes, C-STORE SCP, MWL, STOW/WADO/QIDO, forwarding, failure modes |
| `references/hl7v2-messages.md` | MLLP framing, MSH/ACK/NAK rules, ADT^A08/A40, ORM^O01, ORU^R01, MDM^T02, encoding and escaping, Z-segments |
| `references/data-mappings.md` | EMR ↔ DICOM ↔ HL7 ↔ FHIR field mapping, identity and accession rules, storage policy |
| `references/security-audit.md` | Service identity, viewer tokens, TLS, PHI redaction, RBAC policies, ATNA mapping, retention |
| `references/testing-and-ops.md` | Test PACS/RIS harness, golden fixtures, performance targets, health/metrics/alerts, rollout and rollback |
