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
| Branch / HEAD | `master` @ `35195140` (*Add repository-level .NET/Angular stack skill for coding agents*) |
| Remote | single `origin` (a fork of the Danphe open-source EMR); no `upstream` configured |
| Working tree | **dirty** — the commit list is in §5.1, and one entry must not be committed |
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

Uncommitted at hand-off:

| Entry | Action |
|---|---|
| `M .gitignore` | commit |
| `M AGENTS.md` | commit |
| `M tools/sync-agent-skill.ps1` | commit |
| `?? .agents/skills/danphe-radiology-interop/` | commit |
| `?? Docs/Radiology-Integration-Implementation-Plan.md` | commit |
| `?? Docs/knowledge-base/` | commit |
| `M Code/Websites/DanpheEMR/appsettings.json` | **do not commit** — machine-specific connection strings and paths; consider `git update-index --skip-worktree` |
| `?? LOCAL_DEV_SETUP.md` | human decision — contains hostnames and a licence procedure; sanitise or leave out |
| `?? Code/Websites/DanpheEMR/DanpheEmrAPI.xml` | build by-product; ignore or delete |

Commit message scopes used so far: `Add repository-level .NET/Angular stack skill for coding agents`.
After the commit, tag the baseline (`pre-radiology`) so Phase 1 diffs are measurable.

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

Root `.gitignore` now contains, in addition to the original entries (`node_modules/`, `*.lock`, `*.log`,
`bin`, `obj`, `v16`, `packages`, `.vs`, `package-lock.json`, `$tf/`, `.tfignore`):

```
# Local database backups and dumps — never commit
*.bak

# Note: the Angular build output (wwwroot/DanpheApp/dist) is already ignored by the nested
# Code/Websites/DanpheEMR/wwwroot/DanpheApp/.gitignore ("/dist"). Do not add a bare "dist"
# here: vendored libraries under wwwroot/assets and wwwroot/themes ship their own tracked
# dist/ folders (23 tracked paths), and a broad rule would silently drop new files from them.
```

Rules of engagement:

- **Do not add a bare `dist`.** 23 tracked vendor paths live under `…/dist/` (jstree, bootstrap
  glyphicons, dropzone). A broad rule would silently stop new files in them from being committed.
- The 189.62 MB vendor backup (`Database/2. EMR-Db/DanpheInternationalDB/Dev_DanpheEMR_INT1.bak`) is now
  ignored and no longer appears in `git status`. Its `.zip` sibling (30.89 MB) **is tracked** — leave it.
- Verify with `git check-ignore -v <path>`; do not assume a pattern matched.
- If you add a RIG solution, `bin`/`obj` are already covered by the bare patterns.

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
| `LOCAL_DEV_SETUP.md` | machine-specific setup report — **not** in the pack; contains hostnames and a licence procedure |
| `README.md`, `LOCAL_DEV_SETUP.md` | product overview; local setup |

---

## 8. Current implementation status

| Phase | Scope | Status |
|---|---|---|
| 0 | Decisions D1–D8, PACS/RIS conformance statements, AE-title/IP matrix, baseline legacy behaviour | **in progress** — nothing signed yet |
| 1 | `RAD_INT_*` tables + incremental scripts, `IntegrationTokenConfig`, `ServiceIdentityAttribute`, `IRadiologyIntegrationService` skeleton, RIG service shell, audit + log redaction | not started — blocked on §9.1 |
| 2 | C-STORE SCP, forward to PACS, STOW-RS inbound, study registration API, index, unmatched queue, outbox/retry, reconciliation | not started |
| 3 | QIDO/WADO through RIG, viewer tokens, SPA study list, legacy coexistence | not started |
| 4 | MLLP listener/sender, ADT^A08/A40, ORU^R01, message log, dead letter, operator screen | not started |
| 5 | ORM^O01 both ways, accession correlation, MWL C-FIND SCP, legacy blob re-push | not started |
| 6 | State machine, SLA timers, worklists, critical-result notification, dashboards, optional FHIR read API | not started |

Done and reviewable: the assessment, the plan, two published skills, the topology decision, the
`.gitignore` correction, this knowledge pack. That is the entire deliverable so far — treat the plan as
the specification, not as a record of work completed.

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
| 1 | Commit the tree per §5.1, excluding `appsettings.json`; tag `pre-radiology` | `git status` clean apart from the excluded entries; tag exists |
| 2 | Capture the legacy baseline: viewer screenshots + an automated replay of the `POST /api/Dicom` JSON contract | A test exists that fails if the legacy ingest contract changes |
| 3 | Get D1–D5 signed; D6–D8 with target dates | `12-decision-log.md` updated with approver and date |
| 4 | Request vendor conformance statement, RIS spec, firewall/certificates | Requests raised and tracked |
| 5 | Freeze `RAD_INT_*` DDL v1 and the 13 endpoint shapes as DTOs in `DanpheEMR.Contracts` | Scripts and DTOs reviewed; no code depends on guesses |
| 6 | Name and place the `CORE_CFG_Parameters` `Radiology` flags | Every Phase 1 path has a flag that defaults off |
| 7 | Stand up the test PACS and MLLP simulator | A synthetic study moves modality → RIG placeholder → PACS in a spike |
| 8 | Add the server build + RIG publish + test stage to CI | Pipeline fails when the server build fails |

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

1. **Land the baseline commit and tag** (§5.1). Everything else is easier from a clean tree.
2. **Write the legacy-contract replay test first.** It is the only artefact that can prove "no behaviour
   change" later, and it must exist before the first new file.
3. **Draft `RAD_INT_001_tables.sql`** — design-only, no execution — so D1/D4/D6 can be discussed against
   real DDL rather than prose.
4. **Draft the contracts project DTOs** for the six RIG→EMR and seven SPA endpoints, matching
   `DanpheHTTPResponse<T>`.
5. **Chase the five external inputs in §9.2 in parallel.** They are the calendar risk, not the code.

### Definition of ready for Phase 1

- [ ] tree committed and tagged; `appsettings.json` not committed
- [ ] D1–D5 signed; D6–D8 dated
- [ ] PACS and RIS conformance documents in hand
- [ ] firewall/certificate requests raised
- [ ] `dotnet` usable from the build host; test-PACS approach chosen
- [ ] legacy baseline captured (screenshots + contract replay test)

---

## 13. Working rules for the agent

- Read the two skills before writing code: `danphe-emr-dotnet-stack` (how) and
  `danphe-radiology-interop` (what, and what must not change).
- Never claim a build, lint, test or DDL apply passed without command output. `msbuild`, `sqlcmd` and
  `dotnet` are not on `PATH` here; say so instead of implying a green gate.
- Never edit `bin/`, `obj/`, `packages/`, `node_modules/`, `dist/`, `Logs/`. Never recursively scan them.
- Do not touch `RadiologyController`, `DicomController`, `Startup.cs`'s existing middleware order, or any
  `RAD_*`/`DCM_*` shape. New routes, new tables, new files.
- Record decisions in `12-decision-log.md`; record interface detail in the relevant `06`–`10` document;
  re-copy snapshots rather than editing them.
- When a gate cannot run, write down which gate and why, in the phase-exit note.
- If a human decision is missing, pause that thread and continue on an unblocked one — do not implement a
  guess and present it as a decision.
