# 00 — Hand-off: radiology interoperability project

For a developer agent joining this work. It assumes you have read nothing else and have not seen the
conversation that produced the repository state. Everything below was verified against the checkout;
anything inferred is labelled as such.

**What you are inheriting:** a completed architecture assessment and implementation plan, two published
project skills, a knowledge pack, and a settled repository topology. **No application code has been
written yet.** Phase 0 (decisions and vendor prerequisites) is the active phase.

---

## 1. First 30 minutes

| Order | Read | Why |
|---|---|---|
| 1 | this file | orientation, state, rules |
| 2 | `03-repository-and-stack-context.md` | what the system actually is (verified, not assumed) |
| 3 | `04-development-conventions.md` | how to write code here without breaking the toolchain |
| 4 | `02-implementation-plan.md` §1–§5, §13, §16, §18 | the design, the compatibility rules, the phases, the scaffolding |
| 5 | `05-interoperability-guide.md` | the four rules that outrank everything, and the phase gates |
| 6 | `06`–`10` | reference, as needed while implementing |
| 7 | `12-decision-log.md` | what is settled and what is blocked |

### Do not re-investigate these — they are settled

- The stack (net461, C# 7.3, EF6, Angular 7.1, SQL Server) and its hard syntax limits.
- That the legacy ingest and viewer must survive permanently.
- That machine callers cannot use existing endpoints (session gate) and need a service identity.
- That no DICOM/HL7/DICOMweb library, connector, study index, hosted background worker, EF migration or
  live `[AuthorizationFilter]` usage exists in the codebase.
- That the repository is a fork with a single remote and no `upstream`.
- That the integration domain goes into a new SDK-style net461 project, and the gateway into a new .NET 8
  solution (reasons in plan §18.4).
- Which files are excluded from the knowledge pack, and why (`README.md` §"Deliberately excluded").

If your work contradicts one of these, stop and record it in `12-decision-log.md` rather than quietly
diverging.

---

## 2. State at hand-off

| Item | Value |
|---|---|
| Branch / HEAD | `master`; the baseline tag below is the reference point, and any commit on top of it only refreshes this pack |
| Baseline tag | `pre-radiology` → `dd18330e` — annotated tag on the cleaned tree, before any integration code |
| Tip | One documentation-only commit above the tag (this file). Use the tag, not a tip hash, when you need a stable reference — the tip hash changes every time this document is updated |
| Remote | single `origin` (a fork of the Danphe open-source EMR); no `upstream` configured |
| Working tree | **clean** — four content commits, plus a documentation commit above the tag; one tracked file is deliberately guarded (§5.1) |
| Application code written for this project | **none** |
| Plan | `Docs/Radiology-Integration-Implementation-Plan.md` — 18 sections + evidence appendix |
| Skills published | `danphe-emr-dotnet-stack`, `danphe-radiology-interop` — both enabled in the agent registry (11 entries total) |
| Knowledge pack | `Docs/knowledge-base/radiology-integration/` — this directory |
| Pack size | 16 markdown files, no binaries, no generated output |

---

## 3. Confirmed context

### 3.1 Stack, with the pins that constrain you

| Layer | Reality |
|---|---|
| Backend | ASP.NET Core MVC 2.x (`Microsoft.NET.Sdk.Web`) targeting **net461** |
| Language | **C# 7.3** — no records, file-scoped namespaces, nullable reference types, switch expressions, `using var` |
| Data | **EF 6.2.0** (`System.Data.Entity`), `packages.config` (not `PackageReference`), no migrations |
| Database | SQL Server, two databases (admin + EMR), FILESTREAM in use, schema shipped as scripts + a vendor `.bak` |
| Frontend | **Angular 7.1.0**, CLI 7.3.6, TypeScript 3.1.6, RxJS 6.4 — NgModule architecture |
| Imaging client | Cornerstone 2.2.8 + cornerstone-wado-image-loader 2.2.3 + dicom-parser 1.8.3 |
| Hosting | IIS via `web.config`; app pools recycle routinely |
| Scale | 1,493 `.cs` files; 3,058 `.ts` files under the SPA source |

Mixed project styles — this decides where new files may go:

| Project | Style | `<Compile Include>` entries |
|---|---|---|
| `Code/Websites/DanpheEMR/DanpheEMR.csproj` | SDK-style | **0** (globbed) |
| `Code/Components/DanpheEMR.DalLayer/DanpheEMR.DalLayer.csproj` | legacy | **50** |
| `Code/Components/DanpheEMR.ServerModel/DanpheEMR.ServerModel.csproj` | legacy | **670** |

`Code/Solutions/DanpheEMR.sln` declares 10 projects. `Code/Solutions/global.json` pins SDK 8.0.302 for
that subtree only.

### 3.2 Security model — the fact that shapes every interface

- Users: JWT (HS256, 1440-minute life) **plus** ASP.NET session (480-minute idle timeout).
- `ExceptionMiddleware` throws `SessionExpiredException` when `Session.Get<RbacUser>("currentuser")` is
  null. A PACS, RIS or gateway therefore **cannot** call an existing action.
- `Filters/AuthorizationFilter.cs` works but has no live usage in the codebase (its only occurrence is
  commented out).
- No CORS anywhere: browser callers must be same-origin.
- `services.AddRateLimit(Configuration)` is already registered and available.

### 3.3 Radiology as it exists today

- `RAD_*` tables via `RadiologyDbContext`, reports 1:1 with requisitions, logic inline in a ~3,900-line
  `RadiologyController`.
- Pixels in a **separate** `Danphe_PACS` database (`DCM_PatientStudy`, `DCM_Series`, `DCM_DicomFiles`)
  as `varbinary(max)` **and** a duplicate copy on disk.
- Ingest: `POST /api/Dicom` parses a JSON `DicomWrapperVM` envelope from an external listener that is not
  in this repository.
- Viewer: Cornerstone `wadouri` reading `/api/Dicom/byDicomFileId`.
- **Audit gap:** both radiology contexts derive from plain `DbContext`, not `AuditDbContext`, so nothing
  in radiology is audited even though `IsAuditEnable` is `true`.

### 3.4 Verified absences (checked, not assumed)

No DICOM library or DIMSE, no DICOMweb, no MWL, no HL7/MLLP, no external PACS/RIS connector, no study
index outside `DCM_*`, no hosted background worker (no Hangfire/Quartz/`IHostedService`), no EF
migrations and no DDL for `RAD_*`/`DCM_*` in the repository, no radiology service layer, no CORS.

### 3.5 Toolchain, verified on this machine

| Check | Result |
|---|---|
| `dotnet` on `PATH` | **absent**; present at `%USERPROFILE%\.dotnet\dotnet.exe` (SDK 8.0.302) |
| `msbuild` | **absent** |
| `docker` | **absent** |
| `sqlcmd` | **absent** |

Consequences: build the net461 solution with `dotnet build` plus `TargetFrameworkRootPath` pointing at
the net461 reference assemblies (see `11-configuration-guide.md` §6); run DDL through SSMS, not a CLI;
plan the test PACS as a native install (Orthanc/dcm4chee) unless Docker is added.

---

## 4. Decisions already taken

Full rationale in `12-decision-log.md`; this is the working summary.

| ID | Decision |
|---|---|
| DT-1 | Integration runs in a separate process — Radiology Integration Gateway (RIG), .NET 8 Windows Service — never inside IIS |
| DT-2 | EMR changes are additive only; every new path behind a flag defaulting to off; legacy ingest and viewer survive permanently |
| DT-3 | New studies store pixels in the PACS only; `DCM_DicomFiles` is frozen legacy, blobs retained as audit copy |
| DT-4 | Schema ships as idempotent incremental scripts under `Database/Incremental/`, with a version row; no EF migrations |
| DT-5 | Machine callers use a separate service identity (`IntegrationTokenConfig` + `ServiceIdentityAttribute`), never the user JWT or session |
| DT-6 | One repository: two solutions, three builds, two deployables |
| DT-7 | Integration entities, DbContext and services live in a new SDK-style net461 project, not in `ServerModel`/`DalLayer` |
| DT-8 | Shared DTOs live in a `netstandard2.0` contracts project consumed by net461 and net8 |
| DT-9 | `*.bak` ignored at the root; **no** bare `dist` rule |
| DT-10 | Two project skills, split by responsibility (stack vs interop), published from the repo |

Open and blocking: **D1–D8** (order ownership, PACS services, viewer, pixel storage, gateway runtime,
patient identity, de-identification, legacy hardening). Owners and consequences are in
`12-decision-log.md` §2. Do not silently answer one of these by implementing something.

---

## 5. Repository and scaffolding decisions

### 5.1 Commit state and hygiene

The cleanup pass committed everything appropriate in four scoped commits; the tree is clean and the
baseline is tagged. See §14 for what was reviewed and what was deliberately left out.

| Commit | Scope |
|---|---|
| `777e5425` | `chore(repo): untrack editor/OS noise and per-user build state` — `.gitignore`, plus `git rm --cached` of `.DS_Store`, `status` and seven `*.user` files |
| `cd8b5414` | `docs(agents): publish the radiology interoperability skill and an agent entry point` — `.agents/skills/danphe-radiology-interop/`, `AGENTS.md`, `tools/sync-agent-skill.ps1` |
| `692fc1be` | `docs(radiology): add the PACS/RIS interoperability implementation plan` |
| `dd18330e` | `docs(radiology): add the upload-ready knowledge pack and developer hand-off` — also tagged `pre-radiology` |

A further commit above the tag carries the pack refresh that records this cleanup (subject
`docs(radiology): record the cleanup pass and final repository state in the hand-off`). Its hash is not
quoted here on purpose: it changes whenever this document is edited.

Deliberately outside every commit:

| Entry | Why | Current state |
|---|---|---|
| `Code/Websites/DanpheEMR/appsettings.json` | Live connection strings, signing key, third-party keys, machine-specific paths | Local edits preserved; `git update-index --skip-worktree` set so the file cannot be staged by accident (`git ls-files -v` shows `S`) |
| `LOCAL_DEV_SETUP.md` | Hostnames, local account names, paths, and a software-licence procedure | Moved out of the repository to `C:\Users\dev\Desktop\LOCAL_DEV_SETUP.md`; the name is now ignored so it cannot be committed if copied back |
| `DanpheEmrAPI.xml`, `bin/`, `obj/`, `packages/`, `node_modules/`, `Logs/`, `*.bak` | Build output, restored packages, data | Ignored, not deleted; local builds keep working |
| `.DS_Store`, `status` | Junk, now untracked and ignored | Still on disk (this shell policy refuses file deletion); harmless because ignored |

`skip-worktree` caveat — it is a local index flag, not a committed setting:

```powershell
git update-index --no-skip-worktree -- Code/Websites/DanpheEMR/appsettings.json   # restore normal behaviour
git update-index --skip-worktree    -- Code/Websites/DanpheEMR/appsettings.json   # guard it again
```

A fresh clone gets the committed file, which still carries the upstream machine paths and a public
default JWT key — see §15.2. Never `git add -f` this file, and never resolve a pull conflict on it by
taking the upstream version, which would point the local build at another developer's SQL Server.

### 5.2 Target layout (nothing here exists yet except the marked items)

```
Code/
  Solutions/DanpheEMR.sln                  # EXISTS; +1 Project entry (append only)
  RadiologyGateway/                        # NEW .NET 8 solution, independent of DanpheEMR.sln
    DanpheRadiologyGateway.sln
    global.json                            # pin SDK 8 here; Code/Solutions/global.json does not reach it
    src/Danphe.RadiologyGateway/            # Windows Service host, /health, /metrics
    src/Danphe.Radiology.Dicom/             # C-STORE SCP/SCU, MWL C-FIND
    src/Danphe.Radiology.Hl7/               # MLLP + v2.5.1 parse/emit
    tests/                                  # xUnit
  Components/
    DanpheEMR.RadiologyIntegration/         # NEW net461 SDK-style class library: entities, DbContext, services
    DanpheEMR.Contracts/                    # NEW netstandard2.0: DTOs shared by EMR and RIG
  Websites/DanpheEMR/
    Controllers/RadiologyIntegration/       # NEW; auto-included, no csproj edit
    Services/RadiologyIntegration/          # NEW; auto-included
    wwwroot/DanpheApp/src/app/radiology/    # EXISTS; new routes/components only
Database/Incremental/RAD_INT_00*.sql        # NEW idempotent scripts
.agents/skills/                             # EXISTS: two published skills
Docs/knowledge-base/radiology-integration/  # EXISTS: this pack
```

Footprint on existing files, all append-only: one `Project(...)` line in `DanpheEMR.sln`, one
`<ProjectReference>` in `DanpheEMR.csproj`, one registration in `DependencyInjection/DanpheServicesExtensions.cs`,
one `IntegrationTokenConfig` property in `Utilities/MyConfiguration.cs`.

### 5.3 Branching

- Phase branches off `master`: `radiology/p1-foundations`, `radiology/p2-dicom`, … merged per phase,
  tagged `radiology-p1`…`p6`.
- No long-lived radiology branch. Six phases of divergence against a legacy controller and a shared
  `Startup.cs` is the real risk, not the file count.
- `master` stays deployable at every merge point; every new path is flag-gated so a merge is not a
  behaviour change.

### 5.4 Skill publishing

Canonical skill copies live in the repository under `.agents/skills/`. Accio does **not** scan a
repository for skills, so after editing either skill:

```powershell
pwsh -File tools\sync-agent-skill.ps1                                  # both skills
pwsh -File tools\sync-agent-skill.ps1 -SkillName danphe-radiology-interop
```

The script mirrors the whole directory (including `references/`), verifies every file by SHA-256, and
discovers the target agent from the registry. A junction/symlink inside the agent skills directory is
rejected by the loader — the copy must be physical.

---

## 6. Applied `.gitignore` rules

The committed root `.gitignore`: the eleven original rules (`node_modules/`, `*.lock`, `*.log`, `bin`,
`obj`, `v16`, `packages`, `.vs`, `package-lock.json`, `$tf/`, `.tfignore`) plus:

```
# Local database backups and dumps — never commit
*.bak

# OS and editor noise
.DS_Store
Thumbs.db
*.suo
*.user

# Stray command output: a `git branch -a` dump committed by accident upstream.
# Anchored to the repository root so a legitimate folder named "status" elsewhere
# is not ignored.
/status

# XML documentation emitted beside the web project by the build
Code/Websites/DanpheEMR/DanpheEmrAPI.xml

# Machine-specific setup notes (hostnames, local accounts, paths)
LOCAL_DEV_SETUP.md

# Local overrides for connection strings, keys and paths
appsettings.*.local.json

# Note: the Angular build output (wwwroot/DanpheApp/dist) is already ignored by the nested
# Code/Websites/DanpheEMR/wwwroot/DanpheApp/.gitignore ("/dist"). Do not add a bare "dist"
# here: vendored libraries under wwwroot/assets and wwwroot/themes ship their own tracked
# dist/ folders (23 tracked paths), and a broad rule would silently drop new files from them.
```

Rules of engagement:

- **Do not add a bare `dist`.** 23 tracked vendor paths live under `…/dist/` (jstree, bootstrap
  glyphicons, dropzone). A broad rule would silently stop new files in them from being committed.
- **`/status` is root-anchored on purpose.** An unanchored `status` would ignore any future file or
  directory of that name anywhere in the tree. Same reasoning for the single-path `DanpheEmrAPI.xml`
  and `LOCAL_DEV_SETUP.md` rules — they are narrower than `*` globs on purpose.
- `*.user` now means something: the seven tracked `*.csproj.user` / `*.pubxml.user` files were removed
  from the index, and the rule stops them coming back. Visual Studio regenerates them on open. If a
  build genuinely depends on one, that is a bug to fix, not a file to re-add.
- The 189.62 MB vendor backup (`Database/2. EMR-Db/DanpheInternationalDB/Dev_DanpheEMR_INT1.bak`) is
  ignored and absent from `git status`. Its `.zip` sibling (30.89 MB) **is tracked** — leave it; a
  `*.zip` rule would remove a file other clones expect.
- Verify with `git check-ignore -v <path>`; do not assume a pattern matched.
- If you add the RIG solution, `bin`/`obj` already cover it — no rule needed.

---

## 7. Documentation structure

### 7.1 Knowledge pack — `Docs/knowledge-base/radiology-integration/`

Flat directory, upload-ready as a whole. `README.md` holds the index, provenance rules and refresh
commands; `MANIFEST.md` holds sizes, SHA-256 of every snapshot and the exclusion list.

| File | Type | Purpose |
|---|---|---|
| `00-handoff.md` | authored | this document |
| `01-project-requirements.md` | authored | goals, hard constraint, scope, NFRs, acceptance |
| `02-implementation-plan.md` | snapshot | the 18-section plan (design source of truth) |
| `03-repository-and-stack-context.md` | authored | verified system facts, auth, audit gap, absences |
| `04-development-conventions.md` | snapshot | coding rules for this stack |
| `05-interoperability-guide.md` | snapshot | boundaries, phase gates, interface rules, anti-patterns |
| `06-dicom-gateway-rules.md` | snapshot | DIMSE/DICOMweb conformance detail |
| `07-hl7-v2-messages.md` | snapshot | MLLP, ADT/ORM/ORU/MDM recipes |
| `08-data-mappings-and-schema.md` | snapshot | field mappings, identity/accession rules, `RAD_INT_*` |
| `09-security-and-audit.md` | snapshot | service identity, viewer tokens, redaction, ATNA |
| `10-testing-and-operations.md` | snapshot | harness, reliability, observability, deployment |
| `11-configuration-guide.md` | authored | config surface, ports, certs, local bootstrap |
| `12-decision-log.md` | authored | taken and open decisions |
| `13-glossary.md` | authored | terms as used here |
| `README.md`, `MANIFEST.md` | authored | index; inventory, hashes, exclusions |

**Snapshot discipline:** files marked *snapshot* are byte-identical copies of repository files, and
`MANIFEST.md` records their hashes so drift is detectable. Refresh by re-copying (commands in
`README.md`), never by editing a copy. Canonical sources: the plan in `Docs/`, the skills in
`.agents/skills/`.

### 7.2 Repository documents outside the pack

| Path | Role |
|---|---|
| `AGENTS.md` | entry point for any coding agent in this repo; points at the skills and the hand-off |
| `.agents/skills/danphe-emr-dotnet-stack/SKILL.md` | stack conventions (published) |
| `.agents/skills/danphe-radiology-interop/` | interop skill + five `references/` (published) |
| `Docs/Radiology-Integration-Implementation-Plan.md` | canonical plan |
| `Docs/Radiology-Integration-Phase-0-Readiness.md` | decision brief for D1–D8 with prepared recommendations, the AE-title/IP matrix template and the Phase 0 exit checklist |
| `LOCAL_DEV_SETUP.md` | machine-specific setup report — **not** in the pack; contains hostnames and a licence procedure |
| `README.md`, `LOCAL_DEV_SETUP.md` | product overview; local setup |

---

## 8. Current implementation status

| Phase | Scope | Status |
|---|---|---|
| 0 | Decisions D1–D8, PACS/RIS conformance statements, AE-title/IP matrix, baseline legacy behaviour | **decisions closed, deployment facts open** — all eight signed 2026-12-20 (`12-decision-log.md` §1.1), engineering side closed (build gate, legacy contract test). Still open and not decisions: the `PatientCode` statement must be attached, the AE-title/IP matrix rows 1–4 and 6–8 are unfilled, and the installed dcm4chee's host/port/AE/TLS is unknown. See `Docs/Radiology-Integration-Phase-0-Readiness.md` |
| 1 | `RAD_INT_*` tables + incremental scripts, `IntegrationTokenConfig`, `ServiceIdentityAttribute`, `IRadiologyIntegrationService` skeleton, RIG service shell, audit + log redaction | **built and verified 2026-12-17** — see §8.1. Safe to ship with flags off; not a substitute for the Phase 0 decisions |
| 2 | C-STORE SCP, forward to PACS, STOW-RS inbound, study registration API, index, unmatched queue, outbox/retry, reconciliation | **built, proven against a third-party archive (2026-12-20)** — C-STORE SCP, registration, index, unmatched queue, outbox + C-STORE SCU forwarder, STOW-RS outbound client, report-only reconciliation, dead-letter replay. Evidence is no longer loopback-only: `--probe-pacs` exit 0 against `dcmqrscp`, a real `storescu` → RIG → `dcmqrscp` round trip, a real STOW to `stowrsd`, and outage/recovery without loss or duplicate (§8.4); plus **inbound STOW-RS**, the last scope item, proven with dcm4che's own `stowrs` client (§8.5). Suite 104/104. Remaining: the production dcm4chee endpoint is still unknown and no modality has sent a study on site — both external |
| 3 | QIDO/WADO through RIG, viewer tokens, SPA study list, legacy coexistence | **slice started** — viewer token codec + mint/consume are in (2026-12-20); D2 now signed as dcm4chee, so the QIDO/WADO route can proxy DICOMweb directly rather than shimming it. The SPA study list and the token hand-off endpoint wait on the Phase 3 viewer design |
| 4 | MLLP listener/sender, ADT^A08/A40, ORU^R01, message log, dead letter, operator screen | **in progress** — transport layer built and proven with a real sender: MLLP framing, HL7 v2 parser, ACK/NAK, durable staging, sender allowlist, `/health` counters (§8.6). Not started: mapping ADT/ORU to clinical state (the EMR has no ADT or report endpoint yet), the outbound sender, dead letter, operator screen |
| 5 | ORM^O01 both ways, accession correlation, MWL C-FIND SCP, legacy blob re-push | not started |
| 6 | State machine, SLA timers, worklists, critical-result notification, dashboards, optional FHIR read API | not started |

### 8.1 What Phase 1 actually contains

Additive only; no legacy file's behaviour changes while the flags are `'0'`.

| Area | Artefacts |
|---|---|
| Contracts (netstandard2.0) | `Code/Components/DanpheEMR.Contracts` — `RadiologyDtos`, `RadiologyConstants` (`RAD-{id:D8}` accession formatting, UID sanity check), `RadiologyScopes` + `ServiceIdentityClaims`, `RadiologyFlagKeys`, `Privacy/PhiRedactor` |
| Integration domain (net461) | `Code/Components/DanpheEMR.RadiologyIntegration` — 10 `RAD_INT_*` entities, `RadiologyIntegrationDbContext` (derives from `AuditDbContext`, `AuditOptionMode.OptIn`), `RadiologyIntegrationService` (registration upsert, unmatched queue, manual link, workflow events, health), `IRadiologyIntegrationService` |
| DDL | `Database/Incremental/RAD_INT_001_tables.sql`, `_002_indexes.sql`, `_003_seed_feature_flags.sql` — idempotent, version row, NO ACTION FKs |
| EMR surface | `Filters/ServiceIdentityAttribute.cs` (HS256 service token, scope check, optional IP allowlist, fail-closed 503), `Controllers/RadiologyIntegration/IntegrationRadiologyController.cs` (machine, `/api/Integration/Radiology`), `RadiologyIntegrationController.cs` (session/SPA), `Services/RadiologyIntegration/RadiologyPhiDestructuringPolicy.cs` |
| RIG (.NET 8) | `Code/RadiologyGateway` — host, options validation, `ServiceTokenProvider`, `EmrIntegrationClient`, `/health` + `/metrics`, `EmrHeartbeatService` |
| Tests | `Code/RadiologyGateway/tests/…` (39 xUnit), `Code/Utilities/RadiologyIntegrationSmokeTest` (24-check net461 harness), plus the 19-check HTTP harness run against the live app |

Four deviations from plan §18.5 were required and are recorded as DT-11, DT-12, DT-13. The most
important is DT-13: service tokens were rejected as anonymous because `System.IdentityModel.Tokens.Jwt`
5.1.4 remaps `sub`. It was caught only by driving the real HTTP surface — the direct-service smoke test
cannot see a filter bug.

### 8.2 Inbound DIMSE listener (2026-12-19)

The part of Phase 2 that no conformance statement can change — every PACS profile accepts C-STORE —
is built and verified. Off by default (`Gateway:Dicom:Enabled`), because opening a DICOM port is an
operational decision, not a code default.

| Piece | File | What it does |
|---|---|---|
| C-STORE SCP | `Dicom/CStoreScp.cs` | Accepts associations, answers C-ECHO, stores instances, rejects an unlisted calling AE with `CallingAENotRecognized` |
| Mapping | `Dicom/StudyDatasetMapper.cs` | Dataset → `StudyRegistrationDto`; no study UID ⇒ rejected, never invented; accession passed through verbatim |
| Inbox | `Dicom/DicomInbox.cs` | Writes `{study}/{series}/{sop}.dcm` plus a `.pending.json` sidecar, so a crash leaves a retryable marker, not an orphan |
| Listener lifetime | `Dicom/DicomScpHost.cs` | Binds on start, reports why it did not bind, disposes on shutdown |
| Registration retry | `Dicom/InboxRegistrationService.cs` | Registers pending sidecars; stops the pass on the first failure instead of hammering a dead EMR |
| Observability | `Program.cs` | `/health` `dicom` block and five `danphe_rig_dicom_*` gauges |

Verified: **48/48 xUnit tests** (39 before; +6 mapping, +3 loopback). The loopback test is a real TCP
association from a fo-dicom SCU into our own SCP — it asserts the file lands on disk, the sidecar
queues the registration, an unlisted AE is rejected, and C-ECHO stores nothing. It runs with no PACS,
which is why it did not wait for D2.

### 8.3 Conformance evidence now in the repository

Two knowledge bases landed at the repository root: `orthanc-dicom-conformance-kb/` (Orthanc 1.13.1)
and `dcm4chee-arc-kb/` (dcm4chee DICOM Archive 5, document version 5.36). Facts that change design:

| Product | Storage C-STORE | Q/R | MWL | DICOMweb | Note |
|---|---|---|---|---|---|
| Orthanc 1.13.1 | SCP **and** SCU | C-FIND/C-MOVE/C-GET both roles | SCP only | via plugin | Accepts implicit/explicit LE, deflated, big-endian, JPEG family, JPEG 2000, RLE |
| dcm4chee Arc 5 | Storage AE **SCP only** | Q/R AE **SCU only** | SCP | native QIDO/STOW/WADO | Storage Commitment SCP; MPPS both; UPS SCP |

Consequences: (a) our SCP accepting exactly the transfer syntaxes a modality proposes is correct for
both products; (b) pushing a study *to* either archive works with us as SCU, but any design that
expects the **archive** to act as a C-STORE SCU — a legacy re-push, or "PACS pulls from PACS" — cannot
assume dcm4chee will, whereas Orthanc can; (c) `dcm4chee-arc-kb` itself flags an internal conflict
between its overview and its Q/R tables, so its Q/R roles must be confirmed against the product
before Phase 3 depends on them.

These are **test-PACS** profiles. D2 is **signed** (dcm4chee Arc 5.29.2, DICOMweb and DIMSE,
on-premise), so the outbound design no longer waits on a decision — the outbound half of Phase 2 is
built and now proven against third-party software (§8.4). What remains is the installed endpoint:
`Docs/conformance/` describes the product generically, and the site's host, port, AE title, DICOMweb
base URL and TLS profile are deployment facts nobody has supplied yet.

Done and reviewable: the assessment, the plan, two published skills, the topology decision, the
`.gitignore` correction, this knowledge pack, Phase 1 as listed above, the inbound DIMSE path in
§8.2, and the outbound half of Phase 2 in §8.4. C-FIND/MWL and **STOW-RS inbound** remain
specification, not work completed.

### 8.4 Third-party archive evidence (2026-12-20)

The production dcm4chee does not exist yet, so the loopback doubles were replaced — for one sitting —
with real third-party DICOM software: the **`dcm4che` 5.35.2 toolkit**, the project dcm4chee Arc is
built on, running locally with a Java 21 runtime. Nothing here closes D2's deployment fact. It closes
the weaker claim that the gateway has only ever talked to itself.

| Check | What ran | Result |
|---|---|---|
| Capability sweep | `--probe-pacs` → `DCM4CHEE@127.0.0.1:11119` (`dcmqrscp`) | **exit 0**, all 42 negotiation checks on the floor accepted; JSON report under `Logs/pacs-probe/` |
| Inbound → archive | real `storescu` → RIG C-STORE SCP → outbox → `dcmqrscp` | SCP answered Success; `sent=1 failures=0 deadLettered=0`; object in the archive File-set with identical SOP/Study UIDs and accession `RAD-00000042` |
| Cleartext STOW refused | gateway `Transport=STOW-RS`, `StowRsBaseUrl=http://…` | forwarding **did not start** (`running=false`), item held as `pending=1`, receiver got nothing — `DicomForwardOptions.Validate` fails closed as designed |
| Real STOW-RS | `Code/Utilities/StowRsLiveCheck` (production `StowRsClient`) → dcm4che `stowrsd` | `HTTP 200`, no Failed SOP Sequence, object stored by the receiver at exact size |
| Negative control | same harness, port with no listener | `NOT DELIVERED`, exit 1 — the verdict is not optimistic |
| Outage and recovery | archive stopped mid-flow, instance sent, archive restarted | accepted locally, `failures=2 pending=1 deadLettered=0`; on recovery `sent=1 pending=0`; archive holds **2** objects, no duplicate |

Two limits stated plainly, so this is not read as a Phase 2 sign-off:

1. **`stowrsd` has no TLS listener** and the gateway refuses a cleartext DICOMweb base URL by design, so
   the STOW proof runs through the production `StowRsClient`, not through the forwarding service. The
   service path is proven by C-STORE, the HTTP path by the client; against dcm4chee over HTTPS the two
   collapse into one run.
2. **`dcmqrscp` is not dcm4chee Arc.** It is a C-STORE/C-FIND file-set archive: no QIDO/WADO, no AE
   provisioning, no HL7, no retention policy. It is a better peer than a loopback double, not the
   archive we deploy.

One operational finding worth keeping: a user-local .NET install needs `DOTNET_ROOT` for framework-
dependent apphosts. Without it `Danphe.RadiologyGateway.exe` starts and dies with "You must install
.NET to run this application" even though `dotnet --version` works — it looks like a missing runtime.

### 8.5 Inbound STOW-RS (2026-12-20)

Phase 2 listed "STOW-RS inbound" and it was the only scope item with no code. A DICOMweb-only sender
had no way in: the gateway accepted DIMSE and nothing else. It now accepts `multipart/related` stores at
`{Gateway:DicomWeb:Prefix}/studies` — default `/dicomweb/studies` — disabled until someone turns it on.

| Check | What ran | Result |
|---|---|---|
| Real store | dcm4che `stowrs` → `http://127.0.0.1:8081/dicomweb/studies` with a bearer token | `Sent 1 objects`; response `application/dicom+xml` carrying `ReferencedSOPSequence` with the correct SOP Instance UID; sender exit 0 |
| Staged, then forwarded | gateway → inbox → outbox → `dcmqrscp` | `/health`: `instancesAccepted=1`, `pacs.sent=1`, `pending=0`; the archive File-set gained the object with SOP UID `…9993.3.1.1` |
| Wrong token, then no token | same client, bad and absent bearer | refused, non-zero exit, nothing staged |
| Cleartext refused | `AllowCleartext=false` with an `http` URL | **403**, `instancesAccepted=0`, zero files staged |

Two design points that are not obvious from the code:

1. **It stages through the existing inbox and queue**, not a parallel path, so a study arriving by
   DICOMweb gets the same patient-identity rules, the same registration sidecar and the same retry
   behaviour as one arriving by DIMSE. Two transports writing to the archive by different routes is how
   they end up disagreeing about who a patient is.
2. **The status is derived, never passed in**: 200 when every instance was staged, 202 when some were,
   409 when none were. A sender that received 200 cannot have had every part dropped, and "partial
   success" cannot be claimed when nothing was written.

Limit, stated plainly: this is proven against dcm4che's client on loopback, not against a hospital
modality, and it does not close Phase 2 — the production dcm4chee endpoint and one real modality are
still the missing evidence.

### 8.6 HL7 v2 transport layer (2026-12-20)

Phase 4 begins with the transport, because everything clinical depends on a message arriving intact and
being acknowledged honestly. The listener is `Gateway:Hl7` on MLLP, disabled by default, loopback-only
until MLLP over TLS exists.

| Check | What ran | Result |
|---|---|---|
| Two messages, one connection | dcm4che `hl7snd -c 127.0.0.1:2575 adt1.hl7 adt2.hl7` | both acknowledged `MSA\|AA` on a single socket; `acksSent=2` |
| Unparseable message | same sender, a message with an empty MSH-10 | `MSA\|AR\|\| MSH-10 (message control id) is missing.` and **nothing staged** |
| Staging | inbox after the run | `MSG10001.hl7` + `.meta.json`, `MSG10002.hl7` + `.meta.json`; the rejected message left no file |
| `/health` | `hl7` block | `listening=true`, `messagesReceived=3`, `acksSent=2`, `naksSent=1`, last error recorded |

**A defect the tests caught, which the live run would not have.** The first framing implementation read
the socket in 8 KiB chunks and returned as soon as it saw a terminator — discarding whatever else that
chunk contained. `hl7snd` sends one message per connection by default, so the live proof passed while a
sender that pipelines two messages into one segment would silently lose the second. The reader is now
per-connection state (`MllpReader`) that retains over-read bytes, and the two-message case is a test.

Design points worth keeping:

- **Stage before acknowledging.** AA tells the sender it may forget the message, so a message that was
  not written is answered AE, not AA. A staging failure is retryable by the sender, which is the point.
- **Files are keyed by control id**, so a retransmission after a timeout overwrites rather than
  duplicating.
- **An MLLP error closes the connection.** After a lost frame boundary, every later byte on that socket
  is suspect; resynchronising would guess.
- **An unparseable message still gets an ACK** (AR with the reason), because a sender blocked waiting
  for MSA is worse than a sender told why it was refused.

That slice stopped at the transport: it did not map ADT or ORU to clinical state, because the EMR had no
`adt` or `reports` endpoint.

### 8.7 ADT recording, and a defect the harness found (2026-12-20)

`POST api/Integration/Radiology/adt` now exists, service identity gated, and records the message in
`RAD_INT_MessageLog` — direction `IN`, protocol `HL7v2`, message type `ADT^A08`, deduplicated on MSH-10,
with the staged payload path kept as the audit reference.

**It deliberately does not touch `PAT_Patient`.** Demographic authority (HIS or EMR) is not a signed
decision, and overwriting a patient's name from an interface is a clinical-record defect rather than an
integration one. The response says so in the caller's own payload, not only in a log:

```
Recorded ADT^A08 (control id SMOKE-ADT-0001). Patient demographics were not changed:
no decision on demographic authority is signed.
```

| Check | What ran | Result |
|---|---|---|
| Service against real SQL | `RadiologyIntegrationSmokeTest` → `DampheRadIntTest` with `RAD_INT_001..004` applied | **33/33 PASS**, exit 0 — 7 of them new ADT checks |
| Idempotency | same control id recorded twice | second call returns `Duplicate=true` and the **same** `MessageLogId`; one row in the table |
| Row shape | read back with `SqlClient` | `Protocol='HL7v2'`, `Status='RECEIVED'`, payload ref retained |
| Migration | `RAD_INT_004_seed_integration_flags.sql` | applied in 7 batches; version row written; flag present and `0` |

**Defect found and fixed: the viewer-token flag was never seeded.** `RadiologyIntegrationService` calls
`EnsureEnabled(..., RadiologyFlagKeys.ViewerToken)` before minting and before redeeming a token, but
`RAD_INT_003` never inserted a `CORE_CFG_Parameters` row for it. A missing row is read as off, so viewer
tokens were **permanently disabled and could not be switched on by configuration at all** — the Phase 1
token slice was unreachable in every environment. It surfaced only because `ViewerToken` was added to
`RadiologyFlagKeys.All` and the harness asserts every key in that list is on. `RAD_INT_004` now seeds
both `AdtUpdates` and `ViewerToken`; the harness reports 7 of 7 flags.

**Still open, and it is a decision rather than code:** which system owns patient demographics. Until
somebody signs that, ADT messages are recorded but not applied, and ORU has no report path either.

### 8.8 The gateway now propagates ADT to the EMR (2026-12-20)

The ADT half previously stopped at the gateway's inbox: the endpoint existed, nothing called it.
`Hl7AdtMapper` turns a parsed message into the contracts DTO, and `Hl7RegistrationService` sweeps the
staging area for messages with no `.registered` marker, posts them, and marks them.

The sweep is separate from the listener on purpose: the sender's ACK must not wait on the EMR, and an
EMR that is down must not become a NAK — the message is already durable, so the honest sequence is
"accept, then keep trying to deliver".

| Check | What ran | Result |
|---|---|---|
| Full chain | `hl7snd` → gateway → local EMR stand-in | `MSA\|AA\|MSG30001`; `messagesReceived=1`, `acksSent=1`, `adtRegistered=1`, `registrationFailures=0` |
| What the EMR received | stand-in log | `POST /api/Integration/Radiology/adt` with `Authorization: Bearer …` and the **contracts DTO** as JSON — raw HL7 never leaves the gateway |
| Marker | staged folder | `MSG30001.hl7.registered` containing `{"status":"RECEIVED","messageLogId":501,"duplicate":false}`; 3 files total (message, meta, marker) |
| Posted once | second sweep over the same folder | no second request — a marked message is never re-sent |
| Backlog drain | first run reused a dirty inbox | `adtRegistered=3` against `messagesReceived=1`: the sweep drained two messages left by the previous run, which is the retry behaviour working rather than a bug |

What is stubbed and what is not, stated plainly: the **seam** was exercised against a local stand-in that
only logs and echoes the envelope, because hosting the net461 EMR needs IIS. The **EMR side of that same
contract** is proven separately against real SQL (§8.7, 33/33). Each half has real evidence; the seam
between them is a stand-in until the EMR is hosted.

Unhandled types used to be staged, acknowledged `AA`, then marked `IGNORED` — which told a RIS that its
result had been accepted while no report row was ever created. Since 2026-12-21 the listener refuses any
type it has no handler for **before** staging, with `MSA|AE|<control id>|<reason>` naming the type, so the
sender keeps the message. `AE` rather than `AR` because the retry becomes meaningful once Phase 4b exists.
The `IGNORED` marker remains only as a backstop for a file placed in the staging directory by hand.

### 8.9 Outbound result delivery: ORU^R01 to the RIS (2026-12-20)

The sending half of Phase 4. The EMR queues a result in `RAD_INT_Outbox`, the gateway renders it as
`ORU^R01` and delivers it over MLLP, then reports to the EMR what the peer actually said.

The seam is the same shape as the ADT path, in the opposite direction: the EMR hands over a
`ResultDeliveryDto` — not HL7 — and the gateway is the only component that knows segments. A retry
therefore re-renders the same result into the same message, and the rendering is unit-testable without a
database.

| Piece | Where | Role |
|---|---|---|
| `ResultDeliveryDtos.cs` | contracts | The result, the outbox row, the outcome. Plain name components: escaping is the renderer's job |
| `Hl7Escape`, `Hl7SegmentBuilder` | gateway | One-pass escaping; fields set by number so `OBX-2`/`OBX-5` cannot drift |
| `Hl7OruBuilder` | gateway | MSH/PID/ORC/OBR/OBX*/NTE*; no invented `PV1`; refuses an unknown report status rather than defaulting to `F` |
| `MllpClient` | gateway | One connection per message, TLS-capable, `AA` for *this* control id is the only delivery |
| `ResultDeliveryService` | gateway | Polls the outbox, sends, reports `SENT`/`RETRY`/`DEAD_LETTER` |
| `EnqueueResult` + 4 endpoints | EMR | Queue, list due, record outcome, replay a dead letter. `RAD_INT_005` seeds the flag |

**Who owns what.** The EMR owns the delivery state of record — attempts, `NextAttemptOn`, the final
verdict — because an operator has to see the queue whether or not the gateway is running, and because a
restarted gateway must resume the attempt count rather than grant a fresh set of retries. The gateway
owns rendering and transport, and reports verdicts; it never writes clinical state.

**Report status is an input, not a decision.** The caller states `F`, `P` or `C`; nothing in this path
decides that a report is final. That is the still-unsigned question about report-status ownership, and
the sender deliberately cannot answer it.

| Check | What ran | Result |
|---|---|---|
| Full chain | stub EMR outbox → gateway → `hl7rcv` 5.35.2 | health `sent=1`, `failures=0`, `lastSuccessUtc` set, `lastError` null |
| What the peer received | `hl7rcv` store directory | `ORU^R01/ORU_R01-RAD-00000042-…-F-20261220214500`, 488 bytes |
| Message shape | stored message | `PID-3 P-1001^^^DANPHE^MR`, `OBR-25 F`, `OBX-11 F`, `OBX-14` timestamp, `NTE-3` note — every field at its numbered position |
| Escaping | report body containing `|` and `^` | arrived as `No acute abnormality. \F\ within \S\ limits.`, and the fields after it did not shift |
| Outcome reported | stub log | `POST /api/Integration/Radiology/outbox/42/outcome` with `{"OutboxId":42,"State":"SENT","AckCode":"AA","Error":null}` |

**Two defects the third-party peer found, both fixed in this commit:**

1. **A `:` in MSH-10 made the receiver reject a valid message.** `hl7rcv` stores each message in a file
   named after its control id; a colon is illegal in a Windows path, so it answered `AR`. Control ids are
   now sanitised for path characters as well as HL7 separators.
2. **The acknowledgement was disbelieved after sanitisation.** The peer echoes the id it received — the
   sanitised one — while the sender compared it against the raw key, so a delivered result was reported as
   *not* delivered and would have been retried. Sanitisation now happens once, and the same value is used
   for the header and the check. A regression test covers it.

Neither was reachable from the gateway's own tests: my fixtures used keys that needed no sanitisation, and
a symmetric test double cannot fail the way a real receiver does. This is the argument for the third-party
peer, not a footnote to it.

Suite 167/167 (39 new). EMR harness 50/50 against real SQL (17 new, up from 33).

Honest limits, unchanged in kind from §8.8: the seam used a stand-in for the EMR's HTTP endpoints, because
hosting the net461 application needs IIS; the EMR side of the same contract is proven separately against
real SQL. The MLLP half is genuine third-party evidence. TLS is implemented but was exercised only in
cleartext on loopback — no certificate path has been run against a peer yet.

---

### 8.10 Inbound external results: the storage half of Phase 4b (2026-12-21)

An external result can now be recorded against its order as a revision. What exists is the EMR half:
contract (ReportIntakeDto), table (RAD_INT_InboundReport), service (RecordReport) and endpoint
(POST api/Integration/Radiology/reports), gated by Radiology.Integration.ReportIntake.

**The finding that shaped it.** RAD_PatientImagingReport declares ImagingRequisitionId as both its
key and a foreign key to the requisition, so by construction there is one report per order. Versioned
corrections — the form the owner chose — cannot be represented there, and altering a legacy table is
outside the add-only scope. Revisions therefore live in their own table, and the legacy row remains the
current view.

**What this deliberately stops short of.** Nothing writes RAD_PatientImagingReport. Recording and
displaying are separate changes, and the projection needs the status vocabulary the legacy report screen
uses, which cannot be derived from the repository. So an external result is stored, deduplicated and
auditable, but it does not yet appear in the legacy report view — and it is not yet a "signed report
row" in the plan's sense.

**The listener half.** `Hl7OruParser` reads an ORU^R01 into the intake DTO: accession from OBR-3 then
OBR-2 then ORC-3 then ORC-2; body from narrative OBX-5 and NTE-3 in document order with escape sequences
undone; status from OBR-25 then OBX-11 and **`P` when the sender asserted none** — never `F`, because
recording a result as final is a claim nobody made. `Gateway:Hl7:IntakeOru` (default false) is the switch:
off, an ORU is answered `AE` and nothing is stored; on, it is posted before the `AA`, so persistence still
precedes the acknowledgement. Three outcomes stay distinct — unreadable → `AR`, content the EMR refuses →
`AR` with the reason in MSA-3, path failure → `AE`.

Verified 2026-12-21 with `hl7snd`: `MSA|AA|PROBE-ORU-1`, and the endpoint received the parsed DTO with
`ReportStatus "P"` and `ReportText "No acute abnormality"`. Gateway suite 173/173.

**Proven against real SQL**, not a stub: 6 new harness checks (56 total) — revision 1 recorded, a retried
control id is idempotent and writes nothing, a new control id becomes revision 2, an accession naming no
requisition is refused, and an empty body is refused.

---
### 8.11 Report projection: an external result now lands on the legacy report row (2026-12-21)

The step that turns a recorded result into a visible one. It writes `RAD_PatientImagingReport`, and it is
**not implemented** — deliberately, because it cannot be executed or tested here.

**What it must do**, derived from the legacy creation path (`RadiologyController`, the
`detail.ImagingReportId == 0` branch) and the report screen:

| Case | Action |
|---|---|
| No report row for the requisition | Insert one with the legacy fields the controller sets — `CreatedOn`, `CreatedBy`, `PatientId`, `ImagingItemId`/`Name`, `ImagingTypeId`/`Name`, `PrescriberId`/`Name`, `ImagingRequisitionId` — plus `ReportText` and `OrderStatus = "pending"` |
| Row exists, `OrderStatus != "final"` | Replace `ReportText`, set `ModifiedOn` and `ModifiedBy` |
| Row exists, `OrderStatus == "final"` | **Touch nothing.** The signed text stays; the received revision remains in `RAD_INT_InboundReport` for the amendment view |

**Status vocabulary, now known.** The legacy screens use exactly two values on this column: `pending` when
the report exists but is unsigned, and `final` once signed (`OrderStatus=='final'` in the doctor and
order views). This resolves the unknown that blocked the earlier design pass.

**Built, and proven against the real column contract (same day).** An earlier version of this section said
the table's DDL was unavailable. That was wrong in one respect worth recording: the machine carries a
`DanpheEMR_Opensource` database, and only the scratch database had been checked. The real definition was
read from it — 31 columns, `ImagingItemName` NOT NULL, `PrintCount` NOT NULL — and replicated into the
scratch database with `SELECT TOP 0 * INTO`, so the harness exercises the actual column contract rather
than a guess. The projection runs inside the revision's transaction, so a stored revision always has its
legacy row and vice versa.

Three harness checks cover it (59 total): the row is created `pending` with the first result; a correction
replaces the text of an unsigned row; and once the row is marked `final`, a further result leaves it
untouched and reports "left untouched" back to the gateway.

---
### 8.12 Parked refusals: the dead-letter table finally has a writer (2026-12-21)

Phase 4's third exit criterion said NAKs must be diagnosable **and replayable**. Diagnosable was already
true; replayable was true only outbound, because an inbound `AR` discarded the message.

Refused messages are now written to `<storage>\deadletter\<sha256>.hl7` and recorded in
`RAD_INT_DeadLetter`, with `GET /admin/hl7` and `POST /admin/hl7/replay` on the gateway's loopback admin
surface beside the DICOM queue. Content addressing keeps a retrying sender from filling the queue with
copies of the same refusal, and the operator's name is required on a replay because it is an audited act.

Transient `AE` failures are deliberately **not** parked: an unreachable EMR is a path problem, and parking
those would queue messages that will succeed on their own.

Two gateway tests cover parking directly — the file is byte-identical to the message, and two refusals of
the same message leave one file. Five harness checks cover the EMR side (65 total): park, idempotent park,
list, replay with a name, and a second replay that refuses to overwrite the first record.

**Proven over HTTP, against the real EMR (`DanpheEMR_Opensource`), 2026-12-21.** An `ORU^R01` was refused
`MSA|AE|LIVE-ORU-1` with intake off and parked as `deadletter/a540129a…hl7`; `GET /admin/hl7` returned
`parkedCount=1` with that reference; `POST /admin/hl7/replay {"deadLetterIds":[1],"replayedBy":"dawit-operator"}`
returned `replayed:true`; the queue then read `parkedCount=0`; and the database held revision 1 of
requisition 3 with the legacy report row at `pending`. Test rows, flags and the injected token were all
removed afterwards.

**One operational trap worth recording.** Every dead-letter call sits behind `EnsureEnabled`, which checks
the master flag as well as its own. With `Radiology.Integration.Enabled = 0` — the state the earlier cleanup
restored — parking silently failed: the file was written, the row was not, and because parking is best
effort the only trace was a warning. Anyone enabling only `DeadLetter` will see an empty queue that is not
empty. The master flag is not optional.

**Also found by this run:** the two endpoints had been appended *after* `await app.RunAsync();` in
`Program.cs`, so they compiled, read correctly, and were never mapped. A 404 was the only symptom.

---
## 9. Integration prerequisites

### 9.1 Blocking decisions (human authority)

D1 order ownership · D2 PACS services offered · D3 viewer choice · D4 pixel storage · D5 gateway runtime ·
D6 patient identity · D7 de-identification · D8 legacy hardening. Each changes the design materially;
`12-decision-log.md` §2 gives owner and consequence.

### 9.2 External inputs with multi-week lead time

1. PACS conformance statement + test AE titles from the PACS vendor.
2. RIS interface specification: message types, trigger events, v2.5.1 vs v2.3.1, Z-segments.
3. Firewall rules and VLAN assignment for the three listener ports; certificate issuance.
4. AE-title ↔ IP matrix per modality, from biomedical engineering.
5. Privacy/legal review of the audit and retention design.

### 9.3 Environment gaps to resolve or explicitly accept

- `Danphe_PACS` is **not** in the shipped database backup (recorded in the local setup report), so
  PACS-backed screens fail on a missing database. If legacy studies must be viewable during coexistence,
  that database must exist locally before Phase 3; otherwise accept and document the gap.
- The shipped backup may carry an expired `SoftwareLicense` row, so login can redirect to
  `/Account/LicenseExpired`. That is vendor data — resolve with the vendor, never with a workaround.
- CI builds Angular only and contains a non-terminating `ng build --watch`. A server build, a RIG
  `dotnet publish` and a test stage must land **before** Phase 1 can be called done.
- `dotnet` must be reachable from the build host (currently user-local, not on `PATH`); the RIG is net8.

### 9.4 Test harness to stand up in Phase 0

Orthanc (DIMSE + DICOMweb, one instance configured "STOW-RS capable", another "DIMSE only") or
dcm4chee-arc; dcm4che `storescu`/`findscu` as modality simulators; an MLLP simulator or Mirth channel;
k6 for HTTP load. No Docker on this machine — plan a native install or add Docker first.

---

## 10. Outstanding tasks, in order

| # | Task | Done when |
|---|---|---|
| 1 | ~~Commit the tree; tag `pre-radiology`~~ | **done** — four commits, clean tree, tag `pre-radiology` (§5.1, §14) |
| 2 | ~~Capture the legacy baseline: viewer screenshots + an automated replay of the `POST /api/Dicom` JSON contract~~ | **test done, screenshots open** — `Code/Utilities/LegacyDicomContractTest` freezes the payload, the four models and the controller contract (23 checks, fails on injected drift); the viewer/report screenshots still need a human sitting (`Docs/Radiology-Integration-Phase-0-Readiness.md` §6) |
| 3 | ~~Get D1–D5 signed; D6–D8 with target dates~~ | **all eight signed 2026-12-20** — D2 settled last as dcm4chee Arc 5.29.2 (DICOMweb + DIMSE, on-premise). Still outstanding, and not decisions: the `PatientCode` statement document must be attached, the D7/D8 dates (2026-12-30, 2026-12-21) look like typos, and the installed archive host/port/AE/TLS is a deployment fact nobody has supplied |
| 4 | Request vendor conformance statement, RIS spec, firewall/certificates | Requests raised and tracked |
| 5 | ~~Freeze `RAD_INT_*` DDL v1 and the 13 endpoint shapes as DTOs in `DanpheEMR.Contracts`~~ | **partly done** — DDL v1 and the Phase 1 DTOs are frozen and verified; the Phase 2–6 endpoint shapes are still illustrative |
| 6 | ~~Name and place the `CORE_CFG_Parameters` `Radiology` flags~~ | **done** — five flags seeded by `RAD_INT_003`, each defaulting to `'0'`, asserted by the smoke and HTTP harnesses |
| 7 | Stand up the test PACS and MLLP simulator | **archive half done** — the `dcm4che` 5.35.2 toolkit provides a real C-STORE/C-FIND archive (`dcmqrscp`), a real SCU (`storescu`/`findscu`) and a real STOW-RS peer (`stowrsd`); the first end-to-end and outage-recovery runs are in §8.4. The MLLP gap closed too — the same toolkit ships `hl7snd` (sender) and `hl7rcv` (receiver), used for the Phase 4 proof in §8.6. Still missing: the production dcm4chee endpoint |
| 8 | ~~Add the server build + RIG publish + test stage to CI~~ | **gateway stage is live-capable**: `.github/workflows/radiology-gateway.yml` runs restore → Release build → Release tests on `ubuntu-latest`, triggered on changes to the gateway or contracts. The stale `radiology-gateway` pipeline was removed from `bitbucket-pipelines.yml` (this repository is on GitHub, so it never ran; two definitions drift). Still open: the net461 build and both harnesses need a self-hosted Windows runner with the 4.6.1 targeting pack — documented as a disabled job, not invented. **Executed on GitHub, twice, both `success`** — run 1 (`5e5792f7`, 38 s) and run 2 (`b80bc5a6`, 40 s, which also compiled the live STOW-RS check). The path filter now includes `Code/Utilities/StowRsLiveCheck/**`, so a change to that project alone can no longer slip past the gate |
| 9 | ~~Configure the audit sink for `RadiologyIntegrationDbContext`~~ | **location done** — explicit application-owned folder, verified; **retention still open** (one file per event, no rotation) (§15.10) |

Then Phase 1, exactly as scoped in plan §16.

---

## 11. Risks that are still open

| Risk | Status | Mitigation |
|---|---|---|
| PACS conformance gaps (no STOW-RS, no C-FIND, proprietary compression) | open, unmeasured | conformance statement in Phase 0; DIMSE path primary, DICOMweb secondary |
| Patient identity mismatch (`PatientId` is a free string, no MPI) | open | accession + issuer matching, unmatched queue, mandatory reconciliation report — never fuzzy matching |
| No versioned schema mechanism | mitigated by DT-4, unproven until first script runs | idempotent scripts + version row; run twice against a dev database |
| PHI leakage via logs or the message log | design only | redaction policy, encrypted/ACL payloads, access review, log-grep assertions in tests |
| Legacy code is untested and 3,900 lines | accepted | additive endpoints only; no refactor until Phase 6 has coverage |
| Single-server deployment | accepted | service recovery actions, durable queues, documented single point of failure |
| Viewer licensing (Cornerstone 2.x vs cornerstone3D vs OHIF) | **blocking D3** | decide in Phase 0; existing Cornerstone stays as fallback |
| CI cannot gate anything today | open | fix the pipeline before Phase 1 exit |
| Vendor HL7 variance (v2.3.1, Z-segments) | expected | version-specific parsers, golden fixtures per vendor, Z-segment passthrough |

---

## 12. Recommended next steps

1. ~~Land the baseline commit and tag~~ — **done**: four commits, clean tree, tag `pre-radiology`
   (§5.1, §14).
2. **Write the legacy-contract replay test first.** It is the only artefact that can prove "no behaviour
   change" later, and it must exist before the first new file.
3. **Draft `RAD_INT_001_tables.sql`** — design-only, no execution — so D1/D4/D6 can be discussed against
   real DDL rather than prose.
4. **Draft the contracts project DTOs** for the six RIG→EMR and seven SPA endpoints, matching
   `DanpheHTTPResponse<T>`.
5. **Chase the five external inputs in §9.2 in parallel.** They are the calendar risk, not the code.

### Definition of ready for Phase 1

- [x] tree committed and tagged; `appsettings.json` not committed
- [ ] D1–D5 signed; D6–D8 dated
- [ ] PACS and RIS conformance documents in hand
- [ ] firewall/certificate requests raised
- [x] `dotnet` usable from the build host (test-PACS approach still open — see §10 item 7)
- [x] legacy ingest baseline frozen by `Code/Utilities/LegacyDicomContractTest` (23 checks, drift-proof);
      viewer/report screenshots still to capture

---

## 13. Working rules for the agent

- Read the two skills before writing code: `danphe-emr-dotnet-stack` (how) and
  `danphe-radiology-interop` (what, and what must not change).
- Never claim a build, lint, test or DDL apply passed without command output. `msbuild` and `sqlcmd`
  are absent here, but the build gate runs through `%USERPROFILE%\.dotnet\dotnet.exe` with
  `TargetFrameworkRootPath` (see §3.5) and DDL applies through `System.Data.SqlClient` from PowerShell —
  so "the gate could not run" is no longer an acceptable excuse for the server build. Only the Angular
  build and anything needing a real PACS/Docker remain unrunnable.
- Never edit `bin/`, `obj/`, `packages/`, `node_modules/`, `dist/`, `Logs/`. Never recursively scan them.
- Do not touch `RadiologyController`, `DicomController`, `Startup.cs`'s existing middleware order, or any
  `RAD_*`/`DCM_*` shape. New routes, new tables, new files.
- Record decisions in `12-decision-log.md`; record interface detail in the relevant `06`–`10` document;
  re-copy snapshots rather than editing them.
- When a gate cannot run, write down which gate and why, in the phase-exit note.
- If a human decision is missing, pause that thread and continue on an unblocked one — do not implement a
  guess and present it as a decision.

---

## 14. Cleanup and sanitization record

Performed on the tree inherited from the discovery phase, before any integration code. The rule applied
throughout: **keep working copies usable, keep sensitive and generated material out of history.**

### 14.1 What was reviewed

| Check | Method |
|---|---|
| Working tree | `git status --porcelain` — nine entries at the start |
| Ignore coverage | `git check-ignore -v` on `.DS_Store`, `status`, `DanpheEmrAPI.xml`, a `*.user` file, `LOCAL_DEV_SETUP.md` — all five reported **not** ignored |
| Tracked junk | `git ls-files` filtered for `*.user`, `*.suo`, `.vscode`, `.idea`, `appsettings`, `LOCAL_DEV_SETUP` |
| Secrets in tracked config | Pattern scan over 52 tracked `*.json`/`*.config`/`*.yml`/`*.yaml`/`*.pubxml`/`*.ps1`/`*.sh`/`*.env`/`*.xml` files (vendored assets excluded) for `Password=`, `AccountKey=`, `SharedAccessKey=`, private-key headers, `AKIA…`, `ghp_…` — **no hits** |
| Secrets repo-wide | Same pattern set across the whole tree: two benign hits only — a `-----BEGIN PRIVATE KEY-----` header string constant in code, and commented-out Azure sample connection strings containing literal `<password>` placeholders |
| Machine-specific paths in new documentation | `rg` for hostnames, `C:\Users`, internal project paths, and the default JWT key across `.agents/`, the plan and the pack — only the database *name* `Danphe_PACS` appears, which is schema vocabulary, not a credential |

### 14.2 Findings and actions

| Finding | Action | Commit |
|---|---|---|
| `.DS_Store` was **tracked** — macOS metadata in a Windows repository | `git rm --cached`, ignored | `777e5425` |
| `status` was **tracked** — a stray `git branch -a` dump with ANSI escapes | `git rm --cached`, ignored with a root-anchored `/status` | `777e5425` |
| Seven `*.csproj.user` / `*.pubxml.user` were **tracked**; they hold per-developer IDE state and internal publish targets (`D:\Charak-Pokhara\Publish`, `D:\LPH-Lumbini Provincial Hospital\…`) | `git rm --cached` only, so existing working trees keep them; `*.user` ignored | `777e5425` |
| `DanpheEmrAPI.xml` untracked build by-product beside the web project | Ignored by exact path | `777e5425` |
| `LOCAL_DEV_SETUP.md` untracked, containing hostnames, local account names, paths and a software-licence procedure | Moved out of the repository to `C:\Users\dev\Desktop\LOCAL_DEV_SETUP.md`; name ignored so a copy cannot be committed | `777e5425` |
| `appsettings.json` modified with this machine's connection strings, build path and Google Drive paths | **Not committed.** Local edits kept; `skip-worktree` set to block accidental staging | — |
| 189.62 MB vendor `.bak` untracked and unignored | Covered by the earlier `*.bak` rule; no longer in `git status` | `777e5425` |

### 14.3 Deliberately not done

| Not done | Reason |
|---|---|
| Rewriting history to purge the untracked-then-restored material | `.DS_Store`, `status`, the publish targets and the upstream paths in `appsettings.json` remain in earlier commits. A rewrite means a force-push and coordination with every clone; it is a decision for the owner, not a side effect of cleanup. See §15.1 |
| Changing `JwtTokenConfig.JwtKey` in the committed file | It is the upstream default and already public in history, so editing it here buys nothing; rotation belongs to deployment (secret store or environment override) and invalidates live tokens. See §15.2 |
| Adding a bare `dist` rule | Would silently drop new files from 23 tracked vendored `dist/` paths |
| Adding a `*.zip` rule | The 30.89 MB vendor backup zip is tracked and other clones rely on it |
| Deleting `bin/`, `obj/`, `packages/`, `node_modules/`, `Logs/` | Expensive to rebuild, already ignored; cleanup is about the index, not disk |
| Deleting `.DS_Store` and `status` outright | The shell policy refuses file deletion, so both were moved out of the tree to `%TEMP%\danphe-cleanup-2026-12-16\` instead. Nothing was destroyed and the repository root is clean |
| `git remote prune origin`, branch pruning | Touches shared remote state; the repository has many stale `origin/*` refs. See §15.7 |
| `git push`, including the tag | Not requested, and pushing publishes the documentation set to the fork |

### 14.4 Verification performed

```powershell
git status --porcelain            # (empty)
git ls-files -v -- Code/Websites/DanpheEMR/appsettings.json   # S …  (skip-worktree set)
git check-ignore -v status .DS_Store Code/Websites/DanpheEMR/DanpheEmrAPI.xml LOCAL_DEV_SETUP.md
git log --oneline -6              # four content commits, then pack-refresh commits, then 35195140
git tag -l                        # pre-radiology
git describe --tags               # pre-radiology-1-g…  (one documentation commit above the tag)
```

All five entries in the `check-ignore` line now report a matching rule, and the tree is clean with the
guarded file excluded. Nothing has been pushed.

---

## 15. Remaining considerations

**15.1 Sensitive material is still in history.** Untracking is not erasure. `.DS_Store`, `status`, the
internal publish targets and the upstream machine paths in `appsettings.json` are all reachable in
earlier commits, and the repository is a public fork. If that matters, plan a history rewrite
(`git filter-repo`), coordinate a force-push, and rotate anything that was ever real. Decide before the
first push of the radiology branches, because rewriting afterwards invalidates every clone.

**15.2 The committed `appsettings.json` is not a template.** It carries another developer's SQL Server
instance, build path and Google Drive paths, plus a public default `JwtKey`. Two clean options, both
outside this cleanup: rotate the key and move secrets to a secret store or environment override at
deploy time; or commit a placeholder template and keep the real file untracked. Until one is chosen, a
fresh clone will point at another developer's SQL Server instance and fail at the first database
call — that is
expected, not a defect, and `11-configuration-guide.md` documents the three values to change.

**15.3 `skip-worktree` does not travel.** It is a local index flag: a fresh clone gets the committed
file with no guard. Anyone working on the machine-specific file should set the flag themselves (command
in §5.1) or keep their values in a local override.

**15.4 Nothing is pushed.** The four commits and the `pre-radiology` tag exist only in this clone. The
fork's default branch is still at `35195140` until someone pushes.

**15.5 Gates have now run, with the numbers below.** Superseded on 2026-12-17: this section
previously said no gate had run because `msbuild`/`sqlcmd` are absent and `dotnet` is off `PATH`. The
build gate *is* runnable here through the SDK at `%USERPROFILE%\.dotnet\dotnet.exe`, and it was used.

| Gate | Command | Result |
|---|---|---|
| net461 build | `dotnet build Code\Solutions\DanpheEMR.sln -v m "/p:TargetFrameworkRootPath=…\microsoft.netframework.referenceassemblies.net461\1.0.3\build\"` | **Build succeeded**, `12184 Warning(s) 0 Error(s)`, 25:01 (full solution, includes the two new projects) |
| EMR rebuild after the token fix | same command, `Code\Websites\DanpheEMR\DanpheEMR.csproj` only | **Build succeeded**, `12183 Warning(s) 0 Error(s)`, 08:17 |
| RIG build + unit tests | `dotnet build` / `dotnet test Code\RadiologyGateway\DanpheRadiologyGateway.sln` | build succeeded; **39/39 tests passed** |
| DDL idempotency | `RAD_INT_001..003` applied twice to a scratch DB, then to `DanpheEMR_Opensource` | 10 tables, 19 indexes, 3 FKs, 5 flags all `'0'`, 3 version rows — second run no error |
| Service behaviour (net461) | `RadiologyIntegrationSmokeTest` console harness against a scratch DB | **24/24 checks pass**, exit 0 |
| HTTP surface (end to end) | live EMR + HS256 service token, 19 checks | **19/19 pass**, exit 0 — 401 without token / wrong key / wrong issuer, 403 without scope, 200 health, 503 while the flag is off, 200 registration + idempotent replay + read-back, 400 invalid UID |

Still **not** run: the Angular build (no `node_modules` install performed here), a real test PACS
(`dotnet`/Orthanc absent), and the legacy `POST /api/Dicom` contract replay (backlog item 2).

**15.6 Local database gaps persist.** `Danphe_PACS` is still absent (PACS-backed screens fail on a
missing catalog), and the shipped backup's `SoftwareLicense` row may still be expired. Neither is a
repository problem; both are environment problems, tracked in §9.3.

**15.7 Branch hygiene.** The clone carries a large number of stale `origin/*` refs from the upstream
fork. `git remote prune origin` would tidy the remote-tracking list; it was not run because it mutates
shared state based on a network fetch.

**15.8 Three artefacts now live outside the repository by design.** `LOCAL_DEV_SETUP.md` sits at
`C:\Users\dev\Desktop\LOCAL_DEV_SETUP.md` and needs a home decision: keep it as a machine-local note,
move it to an internal runbook, or delete it once its reusable content is fully absorbed into
`11-configuration-guide.md`. Its licence procedure in particular should not be circulated. The two
removed junk files are preserved at `%TEMP%\danphe-cleanup-2026-12-16\` and can be discarded at leisure —
their content is still in history.

**15.9 The pack and the skills are duplicated on purpose.** `02` and `04`–`10` are snapshots. If the plan
or either skill changes, re-copy them and regenerate the hashes (`README.md` has the commands,
`MANIFEST.md` the expected values), otherwise a reader of the pack sees a stale design.

**15.10 The audit sink is unconfigured — a real Phase 2 blocker, not cosmetic.**
`RadiologyIntegrationDbContext` carries `[AuditDbContext(Mode = AuditOptionMode.OptIn)]` and no data
provider, so Audit.NET falls back to `FileDataProvider`, which writes
`{yyyyMMddHHmmss}_{ticks}.json` into the **process working directory**. Running the smoke harness put six
such files in the repository root; under IIS the same default drops them next to `web.config`, where they
accumulate without rotation and with no retention limit. The payload is study metadata (accession, study
UID, patient link), not pixels, but it is still clinical metadata in a web-served directory.
**Resolved 2026-12-19.** The sink is now explicit: `RadiologyIntegrationDbContext` sets
`AuditDataProvider` to `FileAuditDataProvider`, which writes one JSON file per event into
`{application base}/Logs/radiology-audit` — anchored to `AppDomain.CurrentDomain.BaseDirectory`, never
the working directory. It is a local provider rather than `Audit.Core.FileDataProvider` because that
type is not in the Audit.NET assembly this project references, and `.gitignore` already blocks the old
`{timestamp}_{ticks}.json` pattern for anyone running pre-fix binaries.

Verified by running the smoke harness from an unrelated temporary directory: **24/24 checks pass, zero
JSON files in the working directory, six audit files in the application folder.** The provider is
write-only (Audit.NET's `GetEvent` is not virtual in 14.0.2), which is fine because nothing reads the
trail back through Audit.NET.

Still open, and deliberately so: **retention**. One file per event with no rotation is adequate for
Phase 1 volumes and unacceptable for a live department. Choose the long-term sink (a SQL table, or file
with a retention job) before the flags are switched on in a hospital. Do not "fix" it by changing the
shared legacy `AuditDbContext`.

The same trap existed in the gateway: a relative `Gateway:Dicom:StorageDirectory` resolved against the
working directory, so a Windows Service and a console launch would stage patient imaging data in
different places. `DicomInbox` now anchors relative paths to `AppContext.BaseDirectory`.

---

### 8.13 Modality worklist: the technologist sees the schedule (2026-12-21)

Phase 5 starts with the worklist rather than with ORM^O01, because it is the only clause of the phase
that has clinical value with no RIS in the building. The signed order-ownership decision leaves order
creation in the EMR until a RIS is procured, so an inbound ORM has no sender and an outbound one has no
receiver; a worklist has a consumer today, which is the scanner in the room.

| Piece | Where | Role |
|---|---|---|
| `WorklistDtos.cs` | contracts | Query, item and result; dates are hospital-local calendar dates, not UTC |
| `RadiologyModalityMap` | contracts | The one rule that turns `X-ray`, `USG`, `CT-Sacan` into `CR`, `US`, `CT` |
| `ListWorklist` + `GET .../worklist` | EMR | Requisitions joined to `PAT_Patient`, bounded window and row cap, flag-gated |
| `MwlWorklistService`, `MwlScp`, `MwlHost` | gateway | C-FIND and C-ECHO on their own port, query keys to EMR query, item to dataset |
| `Gateway:Mwl` | configuration | Disabled by default; separate AE title and port from C-STORE |

**Why the mapping is a shared rule.** `RAD_MST_ImagingType.ProcedureCoding` is empty in the shipped
database and the requisition stores the type as free text written by whoever created the order — this
database holds `X-ray`, `USG` and `CT-Sacan` (sic) against master rows named `X-RAY`, `USG` and `MRI`.
A worklist cannot be built from that without a rule, and a rule copied into three call sites is how two
components disagree about what a CT is. It is generous on reading and strict on failing: an order whose
type and procedure code both map to nothing is **excluded and counted**, never sent without (0008,0060),
because a modality that cannot match it would silently drop it anyway.

**The rule that matters in the SCP.** A failure is never answered as an empty list. An empty C-FIND
success tells a technologist they have no patients, and they believe it, so the three outcomes are kept
apart: matching items, no items, and a query that could not be answered (`ProcessingFailure`, which a
modality displays as an error). `/health` separates them too — `queries` with `itemsReturned` at zero is
"nothing booked", rising `failures` is "could not ask".

**Proven live, third-party client end to end.** A hosted `DanpheEMR.exe` on `http://127.0.0.1:5099` with
`Radiology.Integration.Enabled` and `Radiology.Integration.Worklist` on, and the gateway started with
`Gateway:Mwl:Enabled=true`, `Gateway:Mwl:Port=4242`:

```
findscu -c DANPHE_MWL@127.0.0.1:4242 -b CT_ROOM1 -M MWL findscu-mwl-query.xml
  >> A-ASSOCIATE-AC  (calledAET DANPHE_MWL, callingAET CT_ROOM1, implicit VR LE accepted)
  >> C-FIND-RSP status=ff00H  (0008,0050) RAD-00000003
                              (0008,0060) CT
                              (0010,0010) ^Test
                              (0010,0020) 2505000001
                              (0032,1060) CT SCAN
                             >(0040,0002) 20250507  >(0040,0003) 120140
  >> C-FIND-RSP status=0H     (final success)
```

`/health` after the run: `queries=2`, `itemsReturned=1`, `failures=0`, `unmappedSkipped=0`,
`status=Healthy`. The patient name `^Test` is the designed output for this data: the row's stored last
name is a literal `.`, which is treated as "not recorded" rather than printed as a family name.

The first query in that session used the toolkit's own `mwl.xml`, which carries no date keys; it fell
back to the configured window (today .. +7 days) and correctly returned zero items. Only the dated
query matches, because the single unscanned order in this database is scheduled in May 2025.

**Suite and harness.** Gateway 189/189 (11 new: tag mapping, absent-field omission, VR clipping,
priority clamping, query-key reading, live C-FIND for matches, failure-not-empty, station filter, query
window, C-ECHO). EMR harness 78/78 against real SQL (13 new).

**Honest limits.**

- TLS on the worklist port does not exist yet; the listener is loopback-or-lab like the others, and its
  access control is the caller allowlist plus the network rule.
- The EMR reads up to 2,000 rows for the window and filters modality in memory, because modality is a
  rule over free text rather than a column. The correct fix is a modality column on the imaging-type
  master; until then a very large schedule reports `Truncated` rather than pretending to be complete.
- C-CANCEL is not handled explicitly: fo-dicom 5.1's C-FIND provider interface takes no cancellation
  token, so a scanner that cancels ends the association and the enumeration stops with it.
- `Gateway:Mwl:ModalityOverrides` is implemented and validated but no site has needed it yet.

**Still open in Phase 5:** ORM^O01 in either direction, the order/report ownership switch, and the
optional re-push of legacy `DCM_DicomFiles` blobs into the PACS with the `StorageBackend` flip.

---

### 8.14 The CI gate: what it actually runs (2026-12-21)

The gate is `.github/workflows/radiology-gateway.yml`, on GitHub Actions, `ubuntu-latest`, triggered on
`push` to `master` and on `pull_request` for the gateway, contracts, integration, `Database/Incremental`
and the live STOW-RS check. It restores, builds Release and tests Release, then uploads the TRX.

**One correction to the record.** While reviewing this I reported that CI had not run since 2026-12-20
because a run listing came back with `total_count: 2`. That was wrong — the same endpoint returns 16
runs, one per filtered-path commit, and every one of `88a290b9`, `56a39e62`, `ddd64321` and `aafe6697`
**passed**. The lesson is about the tool, not the pipeline: a truncated response body looked like a
complete one, and I built a conclusion on it instead of re-reading with a second call.

**A failure I caused, and what it taught.** `a88ff223` failed with `total_count: 0` jobs — a workflow
rejected before any job was created. The cause was my own edit: a blind `string.Replace` turned

```yaml
- 'Code/RadiologyGateway/**'
```
into
```yaml
- ''Code/RadiologyGateway/**''
```

which YAML reads as a literal whose value contains quote characters. GitHub rejected the workflow, so the
run exists but nothing ran — the failure is visible as a *run* with no *jobs*, which reads like an
infrastructure problem rather than a typo. `6ec9ab40` restored the quoting and the gate went green:

| Run | Commit | Result |
|---|---|---|
| 50726266133 | `6ec9ab40` | success — Set up job, Checkout, .NET 8, Restore, Build (Release), Test (Release), Publish test results, all 7 steps |
| 50725865690 | `a88ff223` | failure, **0 jobs** — workflow rejected by the quoting damage above |
| 50722542501 | `aafe6697` | success — the worklist slice |
| 50714541344 | `ddd64321` | success — MLLP over TLS and the admin routes |

The workflow's own header comment now states the verified count (189 in Release, replayed locally with
the same commands before pushing), because a comment that understates the suite is a small lie that
survives for months.

**What the gate still does not cover**, unchanged and deliberate: the net461 EMR solution, the smoke and
legacy-contract harnesses, and anything needing a real archive or database. A Windows self-hosted runner
with the 4.6.1 targeting pack is the dependency, and it stays a comment in the workflow until that
runner exists — an unreachable job is worse than an honest comment.

### 8.15 The study list: a viewer nobody can reach is not a viewer (2026-12-22)

Phase 3 shipped a page that opens one study and nothing that finds one. A deep link is not a workflow: in
practice the only way into the new viewer was for someone to paste a DICOM UID, which means nobody would
ever get there. This slice adds the missing half.

**What is new.**

| Layer | What |
|---|---|
| Contracts | `StudySearchQueryDto`, `StudySearchResultDto`, `StudySearchLimits` (`DefaultTake` 50, `MaxTake` 200) |
| Service | `SearchStudies(query)` — gated by `Radiology.Integration.StudyIndexRead`, exact filters, half-open date window, newest first, `Take + 1` read to answer "was there more?" without a second `COUNT` |
| Endpoint | nothing new: the machine surface already had the cursor (`GET api/Integration/Radiology/studies?afterId=`) and needed no second query shape |
| Screen | `GET /radiology/studies` — `RadiologyStudyListController` + `Views/RadiologyStudyList/Index.cshtml` |

**Decisions worth keeping.**

- **A second query, deliberately.** `ListStudies` is the reconciliation cursor: whole index, key order,
  must not miss a row appended while it pages. A radiologist asks a different question, in clinical time,
  with a page that has to be bounded and has to admit when it was bounded. One method doing both would
  pick one of those properties and be wrong for the other caller.
- **The window is half-open.** `StudyDate >= from && StudyDate < to.AddDays(1)`. A study stamped
  `23:59:59` on the last day is in; one stamped `00:00:00` the next day is out. Comparing against
  `StudyDate` and not `StudyDateUtc` is the complementary choice: the column that was sent is the column
  the screen shows, so a study cannot be filtered into a day it is not displayed in.
- **Truncation is visible.** `Truncated` is computed from the extra row and rendered as a banner. A
  silent cap on a clinical list is how a study is never found and then reported as missing.
- **Unmatched studies are listed, and labelled.** They are real images. Hiding them until somebody links
  them would guarantee nobody ever does.
- **Coexistence is decided per row.** Only `StorageBackend = PACS` **and** `IsAvailable` gets an *Open*
  link. `LEGACY_DB` says *legacy — opens in the old viewer*; a received-but-not-archived row says
  *waiting for the archive*. A link that lands on the gateway's `502` would be a worse answer than a
  label.

**A deployment defect fixed on the way.** This app sets `MvcRazorCompileOnPublish=false`, so views are
compiled at run time, and the `Views\**\*` item carried only `CopyToPublishDirectory`. A Debug build
therefore had no `Views` directory and `/` and `/Account/Login` answered `500 — The view 'Login' was not
found`; the earlier workaround was to copy the folder by hand into `bin\Debug\net461`. `CopyToOutputDirectory`
is now set too, so a local run behaves like a publish.

**Evidence.**

- `dotnet build` of the harness chain: **succeeded, 0 warnings, 0 errors**.
- Smoke harness against real SQL (`DampheRadIntTest`): **RESULT: PASS (87 checks)**, of which 9 are new —
  a search by patient returns that patient's studies; the list is ordered newest first; a modality filter
  narrows it and matches without case; filters are exact, not a prefix or `LIKE`; an unmatched study is
  listed with no patient; a one-day window returns that day and nothing either side; a capped page says
  it was capped; a page that holds every match is not reported as capped; the list is refused when the
  index-read flag is off.
- EMR web application build: **0 errors**, 12,183 warnings in 10m29s — every warning is the pre-existing
  `CS1587` "XML comment is not placed on a valid language element" in legacy controllers, none of them in
  the new file. `bin\Debug\net461\Views` then held **11 of 11** source views, `Account\Login.cshtml`
  among them, which is the csproj fix above doing its job.
- The CI gate ran on the push that carried this slice: workflow run `51122733248`, head
  `55b67d97`, **success**. It covers the gateway, contracts and integration projects only, and the
  emr-web-app build above is why that matters: the gate is green on code it does not compile either.

**Not proven at the time of this slice.** The study list had not rendered for a signed-in user: the lab
admin credential was unknown, so every request reached the pipeline, which threw `SessionExpiredException`
and redirected to login before the action ran, and Razor views here are compiled at run time, so a
successful build said nothing about `Index.cshtml`. **Both pages have since been rendered in a real
browser — see §8.16, which also records the defect that first render exposed.**

**Next in Phase 3**, unchanged: the SPA study list and tabs stay deferred while `wwwroot/DanpheApp` has
no `index.html`, no bundles and an empty `dist/`; a working `ng build --prod` on Node 22 with Angular 7 is
unproven and is the gate on that route. The remaining gap in the plan's exit criteria — *legacy studies
still open in the old one* — is now at least visible in one place, because the study list labels those
rows instead of pretending they do not exist.

### 8.16 The first browser read, and the defect it found (2026-12-22)

A working lab credential was supplied, so the two Phase 3 pages were finally opened in a browser. One
worked; the other exposed a defect that no amount of terminal testing could have found.

**What rendered.** Login `admin` was accepted (`302` → `/Home/Index`). `GET /Account/Login` answered
**`200` with 12,779 bytes** — the login page itself, which had been `500 — The view 'Login' was not found`
before the `Views` copy fix in §8.15. `/radiology/studies` rendered three rows with the coexistence rule
visible per row: `PACS` + available → **Open**, `LEGACY_DB` → *legacy — opens in the old viewer*,
unmatched + `LOCAL` → *unmatched* / *waiting for the archive*. Gateway `/health`: `Healthy`, no config
problems, `viewer.enabled = true`, `emr.integrationEnabled = true`.

**What failed.** `/radiology/viewer` minted its credential (*study-scoped, expires …*, a fresh token per
load) and then showed **`Failed to fetch`** where the metadata should be. The same URL returned `200` and
DICOM JSON from a terminal, the token was clearly being issued, and the gateway was healthy — so the fault
was not in the proxy, the token or the archive. It was the browser's contract: a cross-origin `fetch` from
`:5099` to `:8081` carrying `Authorization` triggers a preflight, and the gateway sent no CORS headers.
Every prior proof of this route had been an HTTP client, and an HTTP client does not enforce CORS.

**The fix.** `Gateway:Viewer:AllowedOrigins` — an origin allowlist, **empty means same-origin only**,
`scheme://host[:port]` with no path or query, at most 10, validated at startup. The policy is applied with
`UseWhen(Path.StartsWithSegments("/viewer"))` so the outbound-queue admin routes keep their no-CORS
posture. Five tests cover the empty list, an origin with a port, a trailing slash, four malformed entries
and the cap. Gateway suite: **228 passed, 0 failed**.

**Evidence after the fix**, from the shell and then the browser:

| Check | Result |
|---|---|
| `OPTIONS /viewer/studies/{uid}` with `Origin: http://127.0.0.1:5099` | `204`, `Access-Control-Allow-Origin: http://127.0.0.1:5099`, `Allow-Methods: GET`, `Allow-Headers: Authorization,Accept` |
| `GET` same URL with that origin and a bearer token | `200`, `Access-Control-Allow-Origin` present |
| `GET` with `Origin: http://evil.example` | `200` but **no** `Access-Control-Allow-Origin` — the server answers, the browser refuses, which is the correct division of labour |
| `GET /admin/outbox` with an origin | no `Access-Control-Allow-Origin` — the scoping holds |
| Browser re-read of the viewer page | metadata table rendered: `^Test`, `2505000001`, `CT`, `RAD-00000003`; fetch `200` in ~800 ms; no error banner |

**Honest notes on the second capture.** It did not re-enter the login form: the session cookie from the
first run persisted and `/Account/Login` redirected to `/Home/Index`, so the credential submission is
proven by the first run rather than the second. The shell at `/` still shows only *CONNECTING TO
DANPHEHEALTH…* and 404s on `runtime.js`, `polyfills.js`, `styles.js`, `vendor.js`, `main.js` — the missing
Angular build, unchanged and expected.

**What this changes about the record.** §8.15's claim that the pages had never rendered is now superseded,
and the Phase 3 exit criterion moves from "unverified" to "verified for the metadata read". It is still
*not* "a radiologist reads a study": the page displays the study's metadata and links nothing to pixels,
which remains the largest open item in the phase.

### 8.17 "Both links do not open": the session gate swallowed the destination (2026-12-22)

Reported after §8.16: opening `/radiology/studies` or `/radiology/viewer` in a browser did nothing. The
application log said what happened, with no ambiguity:

| Time | Request | Result |
|---|---|---|
| 22:06:32 | `GET /radiology/studies` | `SessionExpiredException` (`EmployeeId: 0`) → redirect to login |
| 22:06:38 | `GET /radiology/viewer` | same, then `GET /Account/Login` |
| 22:10:51 | `GET /radiology/studies` | same again |

The routes are session-protected by design and that part is right — an anonymous request must not read
clinical records. The defect was in the round trip, and it took three gaps in series to produce "the link
does not open":

1. **The gate discarded the destination.** `ExceptionMiddleware` redirected to a bare `/Account/Login`.
2. **The login form had no field to carry one.** `Views/Account/Login.cshtml` posted only credentials, so
   even a hand-written `?returnUrl=` died at the POST.
3. **Success always went home.** `AccountController` ended on `RedirectToAction("Index","Home")`, and
   `/Home/Index` is the SPA shell, whose bundles 404 in this checkout: a blank *"CONNECTING TO
   DANPHEHEALTH…"*. That screen is what a user reads as a broken link.

Worth recording: `Login(string returnUrl = null)` **already accepted** the parameter, and the GET already
stored it in `ViewData["ReturnUrl"]`. Nothing ever read it. A parameter that exists and is ignored is
worse than one that is missing, because it makes the flow look implemented.

**The fix.** The destination survives a login, and only a safe destination is honoured.

| File | Change |
|---|---|
| `Middlewares/ExceptionMiddleware.cs` | Redirect to `/Account/Login?returnUrl=<encoded path+query>` for **GET page** requests; `POST` and `/api/` keep the bare redirect, because a POST body cannot be replayed and an API call has nowhere to resume |
| `Views/Account/Login.cshtml` | Hidden `returnUrl` field inside the existing form |
| `Controllers/AccountController.cs` | `RedirectToLocal(returnUrl)` using `Url.IsLocalUrl`, called on successful sign-in and on the GET when a session already exists — an unchecked query-string redirect target is an open redirect |

**A launcher, so this is repeatable.** `Code/Utilities/RigLab/Start-RigLab.ps1` starts the stand-in
archive, the gateway and the EMR, is idempotent (leaves a listening port alone unless `-Force`), reads the
signing key, issuer, audience and gateway URL from the EMR's own `appsettings.Development.json` so the two
sides cannot disagree, and waits for `/health` and `/Account/Login` before declaring `READY`. The reason is
not convenience: the previous launch was a dozen environment variables typed into a shell, and the failure
mode of getting one of them wrong is a signing mismatch that looks exactly like a code defect.

**Verification — scripted, then in a browser.**

| Check | Result |
|---|---|
| Anonymous `GET /radiology/studies` | lands on `http://127.0.0.1:5099/Account/Login?returnUrl=%2Fradiology%2Fstudies` |
| Login form content | antiforgery token 155 chars, hidden `returnUrl` = `/radiology/studies` |
| `POST /Account/Login` with real credentials | `302`, `Location: /radiology/studies` (raw header, curl) |
| Redirect chain end | `http://127.0.0.1:5099/radiology/studies` — **not** `/Home/Index` |
| Signed-in `/radiology/studies` | `200`, 6,547 bytes, contains `Radiology studies` and `RAD-00000003` |
| Signed-in `/radiology/viewer?study=…` | `200`, 5,785 bytes, contains `Radiology viewer` and `Study metadata` |
| Fresh browser: anonymous link → login → submit | landed on `/radiology/studies` with the table; no banner |
| Fresh browser: click **Open** on the CT row | `/radiology/viewer?study=1.2.826.0.1.3680043.10.5432.1`, metadata table `^Test` / `2505000001` / `CT` / `RAD-00000003`, no error |
| Fresh browser: viewer URL while signed in | unchanged URL, renders, credential expiry refreshed |

**Honest notes.** The launcher's own console output was not captured — it was handed to the background and
its log came back empty — so `READY` is not quoted from the script; readiness was confirmed by direct
probes of the three ports and by the verification above. The browser run also reported one unexplained tab
transition between the landing screenshot and the click, and re-performed the click as a real action, so the
click receipt stands but the transition is unexplained. And the login POST was exercised several times in a
row; the controller's `LoginRateLimit` (5 per window) did not trigger, which is worth knowing but is not a
load test.

### 8.18 Phase 3 finished: pixels, priors, and the legacy link (2026-12-22)

The three items left on the Phase 3 list are built and proven. A radiologist can now find a study, open it,
see an image, and jump to that patient's earlier work — with the legacy viewer reachable for studies the new
route cannot read.

**1. Image display.** Nothing had ever fetched a pixel through the proxy. The new route is
`…/instances/{instance}/rendered` on the gateway: one `image/png` (or `image/jpeg`) instead of the multipart
DICOM that `frames` returns and a browser cannot decode without a JS decoder. `rendered` is a **dcm4chee
extension, not WADO-RS proper** — that is why it is a separate route, and why the plan's D2 choice of
dcm4chee Arc matters here. The page walks study → series → instances → image and keeps the token in an
`Authorization` header, turning the response into a blob URL: a credential in an `<img src>` query string
would be written into history, proxy logs and referrers.

**2. Priors.** `ListPriors(studyInstanceUid, take)`: same patient by exact `PatientId`, the study on screen
excluded, newest first, 1..20 with 10 by default. Empty — never "everything" — for a study with no patient on
record, because an empty id matching the whole index is the worst answer available. Rendered beside the study
with a *Compare here* link for indexed PACS priors.

**3. Legacy coexistence, the link half.** `LegacyViewerLink.Build(template, uid, accession)` against
`RadiologyViewer:LegacyViewerUrlTemplate`. The legacy viewer's URL shape belongs to the hospital — this
repository builds its query strings in the browser, so there is no server-side contract to copy and inventing
one would open the wrong study plausibly. The template is configuration; both pages use it; four bad shapes
are refused rather than guessed (blank, no placeholder, non-http(s) scheme, placeholder left unfilled).

**Evidence.**

| Gate | Result |
|---|---|
| Smoke harness | **`RESULT: PASS (100 checks)`** — 13 new: priors exclude the current study, order newest first, honour the limit, never cross patients, empty for unlinked and unknown; legacy link substitutes, escapes, and refuses four bad shapes |
| Gateway suite | **229 passed, 0 failed** — one new case pinning the `rendered` URL composition |
| EMR build | **0 Errors** (243 pre-existing warnings) |
| Stub archive | serves series, instances and an 11,844-byte PNG; a pixel now exists to fetch |
| Browser, study list | legend row RAD-00008877 renders `Open in legacy viewer` → `http://127.0.0.1:5098/DanpheApp/index.html#/radiology/viewer?study=9.9.9.77.2` |
| Browser, viewer | Series `CT · AXIAL 5MM (3)` and `CT · SCOUT (1)`; Images `Instance 1..3`; `#imageHolder img` present with `naturalWidth 240`, `naturalHeight 240`, `complete: true`, `src` a `blob:` URL; note `Rendered 240 x 240 from the archive, series …, instance …1.1.1` |
| Browser, instance switch | clicking *Instance 3* reloads the image and the note names instance `…1.1.3`; no error text in any panel |
| Browser, priors | one row `RAD-00008877 · MR · MR BRAIN · LEGACY_DB · Open in legacy viewer` with the same legacy href |

**Two defects found by building it, not by reading it.**

- The launcher left `Gateway:Viewer:ApiToken` unset, so every start reported `Unhealthy` with *"an
  unauthenticated proxy to patient images is not acceptable"*. That validation is right and stays; the
  launcher was wrong, and now sets a lab operator token.
- The launcher's 120-second readiness window expired before this net461 application answered
  `/Account/Login`, printing `NOT READY … emr=False` for a stack that was fine. Raised to 300 seconds, with
  the reason recorded in the script.

**What is still not done in this phase.** The study list and tabs inside the SPA remain blocked on a working
Angular 7 build (`wwwroot/DanpheApp` has no `index.html`, no bundles, an empty `dist/`). The image stage is a
single rendered frame per instance — scrolling, windowing, measurement and a cine stack are a viewer
component (Cornerstone), not this page; the plan's D3 keeps Cornerstone for legacy studies and does not ask
this page to replace it. `<img>` also cannot send an `Authorization` header, which is why the fetch is
`fetch`-to-blob rather than a plain `src`.

### 8.19 A security claim the system did not have, and a secret kept out by luck (2026-12-23)

Two debts were closed. Neither adds a feature; both remove a way for this work to be wrong without anyone
noticing.

**1. The signing key was ignored by luck, not by rule.** `Code/Websites/DanpheEMR/appsettings.Development.json`
carries `IntegrationTokenConfig:SigningKey` — the key the EMR signs viewer tokens with and the gateway verifies
them against — plus the gateway address and the legacy viewer template. Nothing prevented it from being
committed; it was simply untracked because no one had run `git add -A`. `.gitignore` now names that file and
`outputs/` (lab captures: evidence, not source), with the reason written beside each rule. Checked before
writing the rule: `git log --all` finds no commit on any ref touching that path, the key string appears at none of
the four ref tips, and a full-history pickaxe (`git log --all -S"RIG-LAB-VIEWER-SIGNING-KEY-0123456789"`, 709
seconds over every commit on every ref) returned **no commits**. So the string never entered a blob that a commit
added, which covers the deleted-blob case a tip-level check cannot see. The pickaxe's only output was stderr noise
from the repository's binary `.docx` fixtures and a "exhaustive rename detection was skipped" warning — that
warning affects diff display, not whether a string's occurrence count changed, so it does not weaken the result.

Had it found one, the answer would have been a history rewrite and key rotation, not a `.gitignore` rule: ignoring
a file forward does nothing about a blob already in the object database.

**2. Viewer tokens claimed single use and had none.** `RedeemViewerToken` implemented single use correctly — a
conditional `UPDATE RAD_INT_ViewerToken SET ConsumedOn = @p0 WHERE Jti = @p1 AND ConsumedOn IS NULL AND
ExpiresOn >= @p0`, so two concurrent requests could not both win — and **nothing called it**. The only two
references were the interface declaration and the implementation. The gateway verified signature, expiry and
study scope, then accepted the same token as often as it was presented, while four documents described the
credential as single-use.

The gap was closed by deleting the claim and the path, not by wiring the call, because wiring it would have
broken the page it exists to protect. One viewer page load makes **four** reads with the same token — study
metadata, series, instances, and one rendered frame — plus one more per image clicked. A token consumed on
first presentation refuses the second read and leaves the page half-drawn. Caching "already redeemed" state in
the gateway would be a second database that two gateway instances would disagree about, and the EMR call would
add a failure mode (viewer dies when the EMR is down) for no security gain over a five-minute window. Single
use is not a property this credential model can carry; it needs one read per token, or a server-side exchange
that mints a page session. That is a design change, not a caller.

What changed:

- `RedeemViewerToken` deleted from the interface and the service; `ViewerTokenRedemptionDto` deleted; the
  `Rejected` helper went with them.
- `RAD_INT_ViewerToken.ConsumedOn` kept and documented as reserved and always null — dropping a nullable column
  needs a migration that buys nothing, and the DDL comment now says so where a reader will meet it.
- Every claim corrected rather than left standing: the `InterfaceEntities` remarks, `ViewerAccessTokenCodec`,
  `RAD_INT_001_tables.sql`, `09-security-and-audit.md` (prose and the threat table), `11-configuration-guide.md`
  §3.5, both copies of the implementation plan (annotated as a correction, not silently rewritten), and the
  skill reference under `.agents/`.
- A new test, `ViewerToken_IsReusableWithinItsLifetime`, pins the real behaviour and carries the reason, so a
  future attempt to make the token single-use fails a test that explains why that cannot work.

The property, stated honestly: a viewer token is a bearer credential for exactly one study — every other study
and every search refused — valid until it expires, 5 minutes by default and 60 at most. Anyone who obtains a
live token can read that study until then. That is the residual risk; the documents now say it instead of
implying it away. Revocation is also not implemented, and `09-security-and-audit.md` now says that too: the
table is an attribution record, not a denylist.

**Evidence.**

| Gate | Result |
|---|---|
| Gateway suite | **230 passed, 0 failed** — 229 before, plus `ViewerToken_IsReusableWithinItsLifetime` |
| Deletion | 56 lines removed from `RadiologyIntegrationService.cs`, no remaining reference to `RedeemViewerToken`, `ViewerTokenRedemptionDto` or `ConsumedOn` outside the reserved-column documentation |
| Key exposure | `git log --all` finds **no commit on any ref** touching that path (also checked as `*appsettings.Development.json` under any directory); `git grep -I` for the key string is clean at all four ref tips (`master`, `origin/HEAD`, `origin/master`, `pre-radiology`); full-history pickaxe `git log --all -S"RIG-LAB-VIEWER-SIGNING-KEY-0123456789"` returned **no commits** in 709 s — the deleted-blob case is covered, not assumed |
| Ignore rule | `git check-ignore -v` matches both paths (`.gitignore:66`, `.gitignore:70`) |
| EMR build | **0 Errors**, 12,183 warnings (all pre-existing `CS1587`), 9m44s |
| Live, after the deletion | signed in as `admin` → landed on `/radiology/studies` → viewer page `200`, 14,039 bytes, issued a 163-character token; **two identical reads with that token both `200`** (378 bytes each); a different study `401`; a search `401`; gateway `Healthy`, `viewer.failures=0` |
| Ignore commit | `36064cab` on `origin/master`, `git rev-list --count origin/master..HEAD` = 0 |

**What this does not fix.** The token still travels in the page's HTML, so it is exposed to anything that can
read that page — XSS, a shared browser profile, or a proxy that logs response bodies. A five-minute window
bounds the damage but does not prevent it. The real control for that is the authenticated page that mints the
token, and the honest next step there is a per-page exchange rather than a longer-lived credential. CI still
compiles only the gateway, contracts and integration projects, which is why a change like this one is proven
here by hand and nowhere else — see §8.14.

### 8.20 The EMR half of the gate: one script CI can call (2026-12-23)

Every slice built since Phase 1 has been verified by hand, and the GitHub gate compiles only three projects:
`Danphe.RadiologyGateway`, `DanpheEMR.Contracts` and `DanpheEMR.RadiologyIntegration`. The web project, the
legacy-contract harness and the SQL-backed smoke harness are outside it, because a hosted runner has no .NET
Framework 4.6.1 reference assemblies. This session alone, a missing `using` and a locked DLL each cost a full
rebuild, and a regression in the web project would have stayed invisible until someone happened to run it.

**What was added.**

- `Code/Utilities/RigLab/Invoke-RigCiGate.ps1` — the EMR-side gate as one script: assert the 4.6.1 targeting pack
  (naming the missing path, because that failure looks like a code error and is not), build the web project and
  fail on any error line rather than only on the exit code, build and run the legacy-contract harness, build and
  run the smoke harness when a connection string is available, then print a summary table and exit non-zero on
  failure. It is one script rather than a list of workflow steps so that CI, a developer and an incident
  responder run the same commands — "it passed locally" and "it passed in CI" cannot drift apart.
- `.github/workflows/radiology-emr.yml` — a separate workflow with its own path filter, `runs-on: [self-hosted,
  windows, net461]`, and a job-level `if: vars.RIG_SELF_HOSTED_READY == 'true'`. The gate matters: a job asking
  for a runner that was never registered does not fail, it waits for hours and looks like a hung build. Until
  the runner exists the job is **skipped, visibly**. The smoke connection string comes from a repository secret;
  when the secret is absent the harness is skipped with that reason in the summary instead of passing silently.

**Prerequisites checked, not assumed.** This machine carries the targeting pack at
`C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.6.1\`, so the
`TargetFrameworkRootPath` workaround contemplated in the gateway workflow (§8.14) is unnecessary, and the script
tests that exact directory before trying to build. `MSSQL$SQLEXPRESS` is running, which is what the smoke
harness needs; the workflow requires its own scratch database, because the harness switches the Radiology flags
in `CORE_CFG_Parameters` and deletes rows whose study UIDs start `9.9.9`.

**The first run failed, and the failure was the script's.** With the web application running, the build could not
replace `bin\Debug\net461\*.dll`: eight `MSB3021`/`MSB3027` lines naming the assemblies and the holding process.
Every other step passed — contract harness `RESULT: PASS (23 checks)`, smoke harness `RESULT: PASS (100 checks)`
— so the harnesses were fine and only the compile step was blocked. The script now checks for a running
`DanpheEMR` **before** spending ten minutes and says so by name, and if a lock appears mid-build it reports
"file locks, not compile errors" instead of eight copy errors. This is the same class of defect this whole
section exists to catch: the gate was right, its explanation was wrong.

**Evidence.** Run with the application stopped:

| Step | Outcome | Detail |
|---|---|---|
| 4.6.1 targeting pack | PASS | `…\.NETFramework\v4.6.1` |
| EMR build | PASS | 0 errors, 4 warnings (incremental: the full build earlier in the session reported 12,183 pre-existing warnings) |
| legacy contract: build | PASS | executable present |
| legacy contract: run | PASS | `RESULT: PASS (23 checks)` — the `POST /api/Dicom` contract is unchanged |
| smoke harness: build | PASS | executable present |
| smoke harness: run | PASS | `RESULT: PASS (100 checks)` against SQL Express |
| Process exit code | **0** | `GATE PASSED - every step ran` |

**What this does not prove.** The workflow has never run on GitHub. No runner with the `net461` label is
registered, so the honest description today is: a script that runs green here, plus a job deliberately disabled
until such a runner exists. Setting `RIG_SELF_HOSTED_READY=true` before the runner is registered would turn a
skip into a queue that never drains — the one state this design exists to avoid. Also unchanged: the gate
builds and runs harnesses, but nothing in it starts the web application, so a view that parses only at runtime
still depends on a human opening the page (§8.16 is that lesson, learned the hard way).

### 8.21 Phase 2 discovery made runnable: a real peer, and a probe that explains itself (2026-12-23)

Phase 2 has been built and unsigned for weeks. Five facts block the signature and every one of them belongs to
the hospital: archive host and port, the two AE titles, the TLS profile, the firewall rule, and one real modality
study. `--probe-pacs` was written to retire most of that list, but nobody had run it against a peer, and there was
no document telling an operator what to type or how to read the answer. Both gaps are closed.

**A real peer, not a mock.** `dcm4che` 5.35.2 `storescp` was started on `STORESCP:11112` and the probe was run
against it through the same environment-variable configuration the run sheet tells an operator to use:

```
SOP class                          ImplLE   ExpLE   ExpBE    JPEG     JLS     J2K
Verification (C-ECHO)                yes     yes     yes     yes     yes     yes
CT Image Storage                     yes     yes     yes     yes     yes     yes
… (7 classes)                        yes     yes     yes     yes     yes     yes
0 failed check(s). Report: …\Logs\pacs-probe\pacs-probe-20261222T233656Z.json
```

**Two defects, both in the explanation rather than the detection.**

- A refused association printed `No presentation contexts were negotiated.` and nothing else, while the actual
  reason — `Connection failed: No connection could be made because the target machine actively refused it.` — sat
  in the JSON unprinted. That is precisely the line an operator needs on a change window, and it was the one line
  withheld. The console now prints the association failure followed by the three things it implies: called AE
  title, plain DICOM versus TLS, and the port.
- The report was announced as "written under `Logs/pacs-probe`", but `WriteReport` resolves that relative to
  `AppContext.BaseDirectory`, not the working directory. The first reader of that message — me — went looking in
  the wrong place. The command now prints the absolute path, `WriteReport` returns `null` when it cannot write
  (so the caller cannot announce a file that was never filed), and it catches `UnauthorizedAccessException` as
  well as `IOException`, because a read-only install directory fails with the first.

**The run sheet** (`12-pacs-probe-run-sheet.md`) states the five facts, who supplies each, the exact command with
environment variables so no file is edited and nothing secret is committed, and the three outcomes with real
output: association refused, association accepted with contexts refused, and everything accepted. It also says
plainly what the probe cannot do — it will not retire fact 5, and the DICOMweb base URL the viewer needs is a
sixth fact on the same sheet.

**Evidence.**

| Gate | Result |
|---|---|
| Accepted peer (dcm4che storescp) | 7 SOP classes × 6 transfer syntaxes all `yes`; **exit 0**; JSON report written beside the binary |
| Refused peer (closed port) | `Association refused: … actively refused it.` plus the three checks; **exit 1**; failure recorded in JSON |
| Gateway suite | **230 passed, 0 failed** after the change |
| Configuration path | `Gateway__Pacs__*` environment variables, exactly as the run sheet documents — no tracked file edited |

**What this does not do.** It cannot retire the signature. Facts 1–4 can be settled in one command the hospital
runs, or that I run the moment they supply the values; fact 5 needs a real modality and a radiologist to confirm
the study arrived and reads correctly. Until both happen Phase 2 stays built, tested and undeployable.
