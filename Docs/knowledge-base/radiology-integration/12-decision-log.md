# Decision log

Two blocks: decisions already taken (with rationale and where they are recorded), and the eight that
must be signed before Phase 1. A decision moves from the second block to the first only when someone
with the authority named acts — not when implementation makes it convenient.

## 1. Decisions taken

### 1.1 Phase 0 sign-off

Signed at the Phase 0 decision meeting. These are organisational decisions, not design opinions: each
one is a fact about the hospital that no amount of code could establish. **All eight were signed on
2026-12-20**, D2 last: it needed the PACS vendor's conformance statement, and the three statements in
`Docs/conformance/` settled the transport question (dcm4chee Arc 5.29.2, DICOMweb and DIMSE,
on-premise). What D2 did not settle — the installed host, port, AE title and TLS profile — is a
deployment fact, listed in §2.

| ID | Decision | Result | Date | Approver | Bearing on the build |
|---|---|---|---|---|---|
| **D1** | Order ownership: EMR-owned until a RIS is procured | **followed** | 2026-12-20 | Dereje Welde (radiology head) | Accession stays `RAD-{ImagingRequisitionId:D8}`; `RAD_PatientImagingRequisition` stays the single authority; no external order intake is built |
| **D3** | Viewer: keep legacy Cornerstone 2.2.8 for existing studies, add a separate DICOMweb route for new ones | **followed** | 2026-12-20 | Dereje Welde (radiology head) | Legacy viewer and `DCM_DicomFiles` remain readable permanently (DT-2); Phase 3 adds a route, does not replace a component |
| **D4** | Pixel storage: PACS-only for new studies; `DCM_DicomFiles` frozen | **followed** (confirmation) | 2026-12-20 | Fitsum G (IT lead) | Confirms DT-3, which is already implemented; `StorageBackend='PACS'` is the path for new studies |
| **D5** | Gateway runtime: .NET 8 Windows Service | **followed** (confirmation) | 2026-12-20 | Fitsum G (IT lead) | Confirms DT-1; `Code/RadiologyGateway` is the delivered topology, not a prototype |
| **D6** | Patient identity: `PatientCode` authoritative, written stability statement on file; studies match by default | **followed** | 2026-12-20 | Dawit K (administration) | Matching proceeds without human interposition; `RAD_INT_UnmatchedStudy` stays as the safety net for identity failures, not as the normal path |
| **D7** | De-identification/export: not in scope now; trigger is the first teaching or research request | **followed** | 2026-12-30 | Dawit M (compliance) | No PS3.15 Annex E pipeline is built in Phase 6 unless that trigger fires |
| **D8** | Legacy controller hardening: approve as a separate change, scheduled after Phase 2 has coverage | **followed** | 2026-12-21 | Fitsum G (IT security) | `[AuthorizationFilter]` is **not** added by this programme; the exposure stays open until that separate change lands |
| **D2** | PACS product and transport: **dcm4chee Arc 5.29.2**, DICOMweb (STOW-RS/QIDO-RS/WADO-RS/UPS-RS) **and** DIMSE, on-premise | **followed** | 2026-12-20 | IT lead (Fitsum G) | Outbound may use STOW-RS where configured, with C-STORE kept as the floor; Phase 3 can proxy DICOMweb directly instead of shimming it. Certificate scope and archive firewall rules are now answerable from the vendor statement in `Docs/conformance/` |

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

**None of the Phase 0 set.** All eight were signed on 2026-12-20 (D7 dated 2026-12-30, D8 dated
2026-12-21) — see §1.1. D2 was the last, settled as **dcm4chee Arc 5.29.2**, DICOMweb plus DIMSE,
on-premise.

### 2.0 Two questions the code deliberately refuses to answer

These are not Phase 0 decisions. They are recorded here because the build stops at each one, and a reader
who finds "no open decisions" would reasonably assume otherwise.

**Direction taken 2026-12-21** (project owner, recorded in `Docs/Radiology-Integration-Phase-4-Closure-Decision.md`
§8): **Q1 — the EMR is authoritative, inbound ADT is recorded and never applied**; **Q2 — the EMR owns report
status, an external result lands as preliminary and a radiologist signs it**. Neither is a signature: the
authority for Q1 is administration and for Q2 is the radiology head, and no named approver has acted yet, so
both rows below still describe what the code does rather than what is decided of record.

| # | Question | What the code does meanwhile | Where it stops |
|---|---|---|---|
| **Q1** | **Demographic authority**: when an `ADT^A08` arrives, is the HIS or the EMR the authority for a patient's name, date of birth and sex? | Records the message and what the sender *claimed*, in `RAD_INT_MessageLog`. Writes nothing to `PAT_Patient` | `RadiologyIntegrationService.RecordAdt` says so in its own response, not only in a log |
| **Q2** | **Report-status ownership**: who may set a report to final — the EMR's signing flow, or the RIS that reported it? | `EnqueueResult` takes a status as an input and forwards it. `Hl7OruBuilder` refuses a status it does not recognise and never defaults to `F` | `Hl7OruBuilder.NormaliseStatus` |

Both are clinical-record questions rather than interface ones, which is why they are not answered by an
implementation choice. Q1 blocked the write half of ADT (§8.7); Q2 does not block outbound delivery (§8.9)
because the sender can transmit a status it was given, but it does block **inbound** `ORU` → report rows,
where somebody has to decide whether an external report may overwrite a signed one.

Two consequences worth stating, because "D2 is signed" is not the same as "D2 is verifiable":

1. **The endpoint is still not known.** Which host, port, AE title and TLS profile the installed
   dcm4chee will use is a deployment fact, not a decision. Until it exists, every gateway proof is
   against a loopback double and Phase 2's exit criterion cannot be signed.
2. **The test archive and the production archive may differ.** `Docs/conformance/` describes
   dcm4chee Arc 5.29.2 generically; the installed version, its DICOMweb base URL and whether UPS-RS is
   enabled are site facts. Run `--probe-pacs` against the real instance and attach the report here.

With DICOMweb now available, outbound may use STOW-RS where configured — but **C-STORE remains the
floor and the default**, because it works against every candidate and because a transport swap should
be a configuration change, not a rewrite.

### 2.1 What the three candidate archives actually support

Three conformance statements now exist under `Docs/conformance/`, one per candidate archive. Read as a
set, they answer two of D2's three sub-questions definitively and leave the third — which archive is
being installed — as the only real open question.

| | Sante PACS Server 4.6.4 | dcm4chee Arc 5.29.2 | Orthanc 1.13.1 |
|---|---|---|---|
| Document status | **No vendor DCS exists.** Santesoft publishes a statement only for its separate *Worklist Server*; this document is assembled from the product page and network guide, with every object-level table marked "not published" | Official vendor statement, restated | Official documentation, restated; 1.13.1 renamed it a "conformance summary" for this reason |
| C-STORE SCP (inbound) | Yes | Yes | Yes |
| C-STORE SCU (outbound) | Yes | Yes | Yes |
| C-FIND / C-MOVE / C-GET | SCP **and** SCU | SCP and SCU | SCP and SCU |
| MWL C-FIND SCP | Yes (fed by HL7) | Yes | Yes (via plugin) |
| DICOMweb (STOW/QIDO/WADO) | **Not claimed** — the web portal serves studies to OHIF and Sante's own viewer, but no transaction conformance is published | **Yes, native** — STOW-RS, QIDO-RS, WADO-RS/URI/WS, UPS-RS | Via plugin, not core |
| TLS | Yes, separate TLS port (example 11121 plain / 11123 TLS), local PEM, cipher suites not published | Yes, Basic + AES TLS profiles, TLS 1.2 preferred | Optional, `DicomTls*` options, off by default |
| Deployment | Windows server application, on-premise | On-premise (Java) | On-premise |
| Max associations | Unlimited inbound; outgoing configurable | In statement | In statement |

**Consequences for D2's recommendation** ("DIMSE floor, DICOMweb where offered, on-premise preferred"):

- The **DIMSE floor is satisfied by all three**, so the inbound listener and any C-STORE outbound path
  are correct regardless of which archive wins. That part of Phase 2 is safe to build.
- **On-premise is satisfied by all three**, so the cloud branch of D2 (pinning, egress estimates, WAN
  failure mode) does not apply to any current candidate.
- **DICOMweb is the only differentiator that changes code.** If the archive is dcm4chee, Phase 3's
  viewer route can be a straight WADO-RS client and Phase 2 may forward by STOW-RS. If it is Sante or
  Orthanc-core, Phase 3 needs the WADO-RS shim or the existing Cornerstone `wadouri` path, and Phase 2
  forwards by C-STORE only.

**The sweep that closes the Sante gap now exists.** `--probe-pacs` (configuration guide §3.4) asks an installed archive which SOP classes and transfer syntaxes it accepts, by association negotiation only — no objects are written. If Sante is chosen, run it against the installed system and attach the JSON report here; that converts "the vendor publishes nothing" into evidence, which is the only substitute §2.1 accepts.

**The gap that no document closes:** which archive is the *production* one. Sante's document also cannot
be closed by reading — it carries ten object-level gaps (SOP Classes, transfer syntaxes, query keys,
character sets, MPPS, Storage Commitment), and the only substitutes are a written statement from
Santesoft or a `storescu`/`findscu` sweep against an installed system. If Sante is chosen, that sweep
becomes a Phase 2 prerequisite rather than a nice-to-have: accepting a modality we have not proven we
can accept is how the first day of go-live fails.

### 2.2 Third-party archive evidence (2026-12-20)

D2 is signed but its endpoint does not exist, so the gateway was verified against real third-party
DICOM software instead of against itself: the **`dcm4che` 5.35.2 toolkit** — the project dcm4chee Arc
is built on — running locally (`dcmqrscp` as archive, `stowrsd` as DICOMweb peer, `storescu` as the
modality). Full detail and commands are in `00-handoff.md` §8.4.

| Check | Result |
|---|---|
| `--probe-pacs` against `dcmqrscp` | exit **0**; every SOP class on the DIMSE floor accepted |
| real `storescu` → RIG → `dcmqrscp` | archived; `sent=1`, `failures=0`, `deadLettered=0`; same SOP/Study UIDs in the archive |
| gateway with a cleartext STOW base URL | forwarding refused to start, item held, nothing delivered (fail-closed guard) |
| production `StowRsClient` → `stowrsd` | `HTTP 200`, no Failed SOP Sequence, object stored |
| same client, no listener | `NOT DELIVERED`, exit 1 |
| archive outage mid-flow, then recovery | held `pending=1` through the outage, delivered on recovery, **no duplicate** |

**What this does and does not settle.** It settles "the gateway has only been tested against its own
doubles": every transport path now has a peer written by someone else. It does **not** settle D2's
deployment fact — `dcmqrscp` has no QIDO/WADO, no AE provisioning and no retention policy, and
`stowrsd` has no TLS, so the gateway's own outbound STOW path could only be exercised through the client
(`Code/Utilities/StowRsLiveCheck`) rather than the forwarding service. One run against the installed
dcm4chee over HTTPS and one study from a real modality remain the only evidence that closes Phase 2.

The **inbound** direction has since closed: the gateway accepts STOW-RS itself and was driven by
dcm4che's `stowrs` client including the refusals — wrong token, absent token, cleartext (`00-handoff.md`
§8.5). So both directions now have evidence against software we did not write; neither yet has evidence
against the archive we will deploy.

## 3. How these are used

- Every phase exit review references the decision IDs it depends on. A phase that implements a
  different answer than the log records is a defect, not a variation.
- When an open decision is signed, move it to block 1 with the date and the approver, and update the
  affected sections of `02-implementation-plan.md` rather than leaving both versions live.
- Reversing a taken decision is allowed but must be recorded as a new row that supersedes the old one —
  never by editing history.

## 4. Phase 5 addendum — no new decision was needed for the worklist

The first Phase 5 slice (modality worklist) reached code without a further sign-off, and that is worth
stating explicitly rather than leaving to inference:

- **Order ownership** is already signed as EMR-owned until a RIS is procured, so `ORM^O01` intake has no
  sender. Building it would have created a path whose only test is a message this team wrote.
- **Report status ownership** is already signed as EMR-owned (Q2), so the worklist is a **read-only
  projection** of requisitions. Nothing in it writes clinical state.
- **Access control** for the listener follows the existing rule for DIMSE: AE-title allowlist plus the
  network rule, with TLS still absent. That gap is recorded in `00-handoff.md` §8.13 and is a Phase 2/5
  deployment dependency, not a new choice.

One implementation rule was fixed here and should be treated as binding on later slices, because
reversing it silently changes what a technologist sees:

> **An order whose imaging type maps to no DICOM modality is excluded from the worklist and counted, and
> a C-FIND that could not be answered returns `ProcessingFailure` rather than an empty success.**

The reasoning, in one line each: a response without `(0008,0060)` is one a modality cannot match, so
sending it would be noise; and an empty success tells a technologist the day is clear, which is only
allowed to be true.

If a site disagrees — for example because it wants unmapped orders returned so a console shows them —
that is a decision for the radiology head to sign, recorded as a new row superseding this rule.
