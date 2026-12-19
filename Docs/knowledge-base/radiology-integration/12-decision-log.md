# Decision log

Two blocks: decisions already taken (with rationale and where they are recorded), and the eight that
must be signed before Phase 1. A decision moves from the second block to the first only when someone
with the authority named acts — not when implementation makes it convenient.

## 1. Decisions taken

### 1.1 Phase 0 sign-off

Signed at the Phase 0 decision meeting. These are organisational decisions, not design opinions: each
one is a fact about the hospital that no amount of code could establish. Seven were signed on
2026-12-20; **D2 was not signed and remains open** (§2) because it cannot be answered without the PACS
vendor's conformance statement.

| ID | Decision | Result | Date | Approver | Bearing on the build |
|---|---|---|---|---|---|
| **D1** | Order ownership: EMR-owned until a RIS is procured | **followed** | 2026-12-20 | Dereje Welde (radiology head) | Accession stays `RAD-{ImagingRequisitionId:D8}`; `RAD_PatientImagingRequisition` stays the single authority; no external order intake is built |
| **D3** | Viewer: keep legacy Cornerstone 2.2.8 for existing studies, add a separate DICOMweb route for new ones | **followed** | 2026-12-20 | Dereje Welde (radiology head) | Legacy viewer and `DCM_DicomFiles` remain readable permanently (DT-2); Phase 3 adds a route, does not replace a component |
| **D4** | Pixel storage: PACS-only for new studies; `DCM_DicomFiles` frozen | **followed** (confirmation) | 2026-12-20 | Fitsum G (IT lead) | Confirms DT-3, which is already implemented; `StorageBackend='PACS'` is the path for new studies |
| **D5** | Gateway runtime: .NET 8 Windows Service | **followed** (confirmation) | 2026-12-20 | Fitsum G (IT lead) | Confirms DT-1; `Code/RadiologyGateway` is the delivered topology, not a prototype |
| **D6** | Patient identity: `PatientCode` authoritative, written stability statement on file; studies match by default | **followed** | 2026-12-20 | Dawit K (administration) | Matching proceeds without human interposition; `RAD_INT_UnmatchedStudy` stays as the safety net for identity failures, not as the normal path |
| **D7** | De-identification/export: not in scope now; trigger is the first teaching or research request | **followed** | 2026-12-30 | Dawit M (compliance) | No PS3.15 Annex E pipeline is built in Phase 6 unless that trigger fires |
| **D8** | Legacy controller hardening: approve as a separate change, scheduled after Phase 2 has coverage | **followed** | 2026-12-21 | Fitsum G (IT security) | `[AuthorizationFilter]` is **not** added by this programme; the exposure stays open until that separate change lands |
| **D2** | What the PACS speaks: DIMSE, DICOMweb, or both; on-premise or cloud | **open** | — | PACS vendor | See §2. Blocks outbound design, certificate scope and the firewall rules for the archive |

Three records worth keeping with the signatures:

- **D6 is only as strong as the statement behind it.** The decision above records that a written
  stability statement is on file. If that document does not actually exist and cannot be produced, D6
  reverts to "unmatched by default" — every inbound study queued for manual linkage — which is a
  staffing commitment, not a configuration change. **Attach the statement to this repository before
  Phase 2 go-live.**
- **D7 and D8 carry later dates than the meeting** (2026-12-30 and 2026-12-21). Recorded as supplied;
  if those are typos for the meeting date they should be corrected, because the log's dates are the
  audit trail.
- **No decision was taken against its recommendation**, so no phase is stopped and no re-plan is
  triggered by §3's rule.

### 1.2 Design decisions taken during implementation

| ID | Decision | Rationale | Recorded in |
|---|---|---|---|
| **DT-1** | The PACS/RIS integration runs in a **separate process** (Radiology Integration Gateway, .NET 8 Windows Service), not inside the IIS web app | IIS recycles app pools, so no long-lived DIMSE/MLLP session can live there; DICOM/HL7 libraries target modern frameworks; modality and RIS traffic must not be exposed through the web tier; mirrors the existing out-of-process LIS pattern | plan §5.3 |
| **DT-2** | The EMR change is **additive only**, every new path behind a flag that defaults to off, and the legacy JSON ingest and Cornerstone viewer survive permanently | This is the project's hard constraint translated into an enforceable rule; it makes rollback a configuration change | plan §13, `05-interoperability-guide.md` |
| **DT-3** | **New studies store pixels in the PACS only**; `DCM_DicomFiles` is frozen legacy, and legacy blobs are kept as the audit copy | `varbinary(max)` blobs in the OLTP database are why scans are slow and why the backup is 189.62 MB; removing them for new data is the largest available performance win and is additive | plan §7.3 |
| **DT-4** | Schema ships as **idempotent incremental scripts** under `Database/Incremental/`, with a version row, instead of EF migrations | The repo has no migration mechanism and the EMR schema exists only inside a vendor `.bak`; a new additive convention can be adopted without touching existing scripts | plan §13 |
| **DT-5** | Machine callers authenticate with a **separate service identity** (`IntegrationTokenConfig` + `ServiceIdentityAttribute`), never the user JWT or session | `ExceptionMiddleware` rejects any request without a session user, so external systems cannot call existing actions; a shared key between user and machine tokens would be a privilege-escalation path | plan §9.1 |
| **DT-6** | **One repository** for both the EMR changes and the gateway: two solutions, three builds, two deployables | Shared contract DTOs, one PR able to change both sides, one home for `AGENTS.md` and the skill set; repository separation does not protect the legacy system — deployment and flags do | plan §18.2 |
| **DT-7** | The integration domain (entities, DbContext, services) lives in a **new SDK-style net461 project**, not in `ServerModel`/`DalLayer` | Those projects hand-list 670 and 50 compile items; adding to them creates a permanent merge-conflict surface against upstream, while an SDK-style project globs its files and gives reviewers a single boundary | plan §18.4 |
| **DT-8** | Shared DTOs live in a **`netstandard2.0` contracts project** consumed by both net461 and net8 | The gateway and the EMR must agree on payload shapes; a single source avoids a versioned package or copy-paste drift | plan §18.3 |
| **DT-9** | `*.bak` is ignored at the repository root; **no bare `dist` rule** is added | A 189.62 MB backup was untracked and unignored; conversely, 23 tracked vendor paths live under `…/dist/` folders (jstree, bootstrap glyphicons, dropzone), so a broad ignore would silently drop future files | plan §18.6, `.gitignore` |
| **DT-10** | Two project skills, split by responsibility: `danphe-emr-dotnet-stack` (how to write code here) and `danphe-radiology-interop` (what to build and what must not change) | One skill covering both would be too large to stay accurate; the split lets the stack skill stay stable while the project skill changes per phase. Canonical copies live in the repo under `.agents/skills/` and are published with `tools/sync-agent-skill.ps1` | `README.md`, `05-interoperability-guide.md` |
| **DT-11** | The machine-facing integration controller derives from **`Controller`**, not `CommonController`, and returns `DanpheHTTPResponse<T>` itself | The plan's illustrative `IntegrationRadiologyController : CommonController` cannot work for machine callers: `CommonController` carries `[DanpheDataFilter]`, which requires a `currentUser` claim from the *user* JWT. Machine callers hold a service token, so inheriting it would 401 every call. The house envelope is preserved by constructing it directly; the alternative (a second unauthenticated base class in `Utilities/`) would have edited a shared legacy file | `Controllers/RadiologyIntegration/IntegrationRadiologyController.cs` (class comment), Phase 1 note |
| **DT-12** | `"/api/Integration/"` is added to `ExceptionMiddleware`'s `pathPrefixes` (session-expiry bypass) | That middleware throws `SessionExpiredException` whenever `Session.Get<RbacUser>("currentuser")` is null, so a machine call would fail before reaching `ServiceIdentityAttribute`. The bypass is scoped to a prefix that no pre-existing route used, and `/api/Integration/` remains gated by service identity — the session is bypassed, not authentication | `Middlewares/ExceptionMiddleware.cs` (comment on the entry), Phase 1 note |
| **DT-13** | `ServiceIdentityAttribute` clears `JwtSecurityTokenHandler.InboundClaimTypeMap` before validating a service token | `System.IdentityModel.Tokens.Jwt` 5.1.4 (the version this app resolves transitively) remaps inbound short claim names to WS-Federation URIs — `sub` becomes `ClaimTypes.NameIdentifier`. With the default map, the `sub` lookup silently misses and **every well-formed service token is rejected as anonymous**. Found by end-to-end verification, not by review: the `net461` smoke test exercises the service directly and never passed through the filter | `Filters/ServiceIdentityAttribute.cs` (comment at the handler), this log |

## 2. Decisions still open

**One of eight.** D1, D3–D8 were signed on 2026-12-20 (D7 dated 2026-12-30, D8 dated 2026-12-21) — see §1.1.

| ID | Question | Why it matters | Decision owner | What unblocks it |
|---|---|---|---|---|
| **D2** | What does the PACS actually offer: STOW-RS/WADO-RS, or DIMSE only? On-premise or cloud? | Picks the primary transport per endpoint, and cloud affects TLS, latency and egress cost. Also fixes the certificate scope and the archive firewall rules | Radiology vendor | The vendor's DICOM conformance statement. The Orthanc 1.13.1 and dcm4chee Arc 5.36 documents in the repository root describe the **test** archives; they do not answer this for the production PACS |

Until D2 is signed, the C-STORE SCU forwarder is built to the DIMSE floor only (C-STORE + C-FIND,
which every candidate answer requires) and DICOMweb forwarding stays unimplemented — building it now
would be implementing a guess and would breach §3's rule.

## 3. How these are used

- Every phase exit review references the decision IDs it depends on. A phase that implements a
  different answer than the log records is a defect, not a variation.
- When an open decision is signed, move it to block 1 with the date and the approver, and update the
  affected sections of `02-implementation-plan.md` rather than leaving both versions live.
- Reversing a taken decision is allowed but must be recorded as a new row that supersedes the old one —
  never by editing history.
