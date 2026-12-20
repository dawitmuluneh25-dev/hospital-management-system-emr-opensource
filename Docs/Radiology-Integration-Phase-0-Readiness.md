# Radiology Integration — Phase 0 readiness and decision brief

Status: **prepared for signature**, 2026-12-17. Phase 0 is the decision phase of
`Radiology-Integration-Implementation-Plan.md` §16. It cannot be closed by engineering alone: five
decisions need a signature and three need a dated owner. This document exists so that the signing
meeting is a review of prepared recommendations rather than a design session, and so that everything
Phase 0 can close without a signature is already closed.

Read with: `Docs/knowledge-base/radiology-integration/12-decision-log.md` (DT-1…DT-13 and the open
D1–D8), `00-handoff.md` §9 (prerequisites) and §10 (backlog).

---

## 1. Where Phase 0 stands

| Phase 0 requirement (plan §16) | State | Evidence |
|---|---|---|
| Legacy ingest baseline captured **with a test** | **done** | `Code/Utilities/LegacyDicomContractTest` — 23 checks, exit 0; drift injection fails it (exit 1) |
| Build gate runnable on the build host | **done** | `dotnet` 8.0.302 + net461 reference assemblies; solution builds with 0 errors |
| Order ownership decided (D1) | **signed 2026-12-20** — EMR-owned | `12-decision-log.md` §1.1 |
| PACS/RIS capability confirmed (D2) | **signed 2026-12-20** — dcm4chee Arc 5.29.2, DICOMweb + DIMSE, on-premise | `12-decision-log.md` §1.1, `Docs/conformance/` |
| Viewer strategy decided (D3) | **signed 2026-12-20** — legacy viewer kept, DICOMweb route added | `12-decision-log.md` §1.1 |
| Pixel storage confirmed (D4) | **signed 2026-12-20** — PACS-only confirmed | `12-decision-log.md` §1.1, DT-3 |
| Gateway runtime confirmed (D5) | **signed 2026-12-20** — .NET 8 service confirmed | `12-decision-log.md` §1.1, DT-1 |
| Patient identity confirmed (D6) | **signed 2026-12-20** — statement on file; the document itself is still to be attached | `12-decision-log.md` §1.1 |
| De-identification scope (D7) | **signed** (dated 2026-12-30) — not in scope now | `12-decision-log.md` §1.1 |
| Legacy controller hardening (D8) | **signed** (dated 2026-12-21) — separate change | `12-decision-log.md` §1.1 |
| AE-title / IP matrix | **template ready**, values need the network owner | §4 |
| Firewall and certificate requests raised | **open — IT** | `11-configuration-guide.md` §4–5 |
| Conformance statements reviewed | **done** — three candidates documented in `Docs/conformance/`, compared in the decision log §2.1; dcm4chee selected | §5 |

Nothing in Phase 1 was blocked by the open items: it is built, merged and verified behind flags that
default to `'0'` (commit `31287aba`). **D2 is signed**, so the transport question is answered: the
archive is dcm4chee Arc 5.29.2 with DICOMweb and DIMSE, on-premise. What remains is not a decision but
a deployment fact — the real host, port, AE title and TLS profile. Until that endpoint exists, gateway
proofs run against real third-party software installed locally rather than against the archive that
will be deployed (`00-handoff.md` §8.4): the loopback doubles have been retired for the transport
paths, but the production archive itself remains unproven.

---

## 2. How to use this document

1. Each decision below has a **recommendation** with its evidence, and the **consequence of the other
   answer** — the point of the meeting is to accept or reject the recommendation, not to re-derive it.
2. A decision is recorded by editing `12-decision-log.md`: move the row from §2 (open) to §1 (taken),
   add the date and the approver, and leave a superseded row rather than editing history.
3. If a decision goes against its recommendation, stop the affected phase and re-plan it. Do **not**
   proceed with the recommendation while the log says otherwise — a phase that implements a different
   answer than the log records is a defect.
4. To actually run the signing meeting — invite text, attendee list, minute-by-minute agenda, the
   pre-meeting requests that must go out first, and the log block to paste afterwards — use
   `Radiology-Integration-Signing-Meeting-Pack.md`.

---

## 3. The eight decisions

Columns: **Q** the question, **Rec** the prepared recommendation, **Why** the evidence, **If not** what
changes when the recommendation is rejected, **Owner** who signs.

### D1 — Order ownership

- **Q**: does the EMR own orders (it emits `ORM^O01`) or does a RIS (it receives `ORM^O01`)?
- **Rec**: **EMR-owned until a RIS is procured.**
- **Why**: accessions are already derived from `RAD_PatientImagingRequisition.ImagingRequisitionId`
  (`RAD-{id:D8}`), reports live in `RAD_PatientImagingReport`, and billing is triggered from the order.
  Nothing in the current system accepts an external order. EMR-owned keeps one writer per accession.
- **If not**: the RIS becomes the accession authority, so `RAD-{id:D8}` stops being the join key, the
  requisition table becomes a replica, and Phase 5 needs a migration plan plus a reconciliation job for
  every open order. That is a materially larger programme — decide it deliberately.
- **Owner**: Radiology head + IT. **Needs**: confirmation of whether a RIS is planned within 24 months.

### D2 — What the PACS actually speaks

- **Q**: DICOMweb (STOW-RS/WADO-RS/QIDO-RS), DIMSE only, or both? On-premise or cloud?
- **Rec**: **require DIMSE C-STORE + C-FIND as the floor, use DICOMweb where it is offered; on-premise
  preferred.**
- **Why**: every modality speaks DIMSE, so the inbound side must be DIMSE regardless; DICOMweb halves
  the work on the outbound and viewer side where it exists. Cloud adds TLS, latency and egress cost to
  every study.
- **If not** (DIMSE-only PACS): Phase 2 outbound is C-STORE SCU only, Phase 3 needs a WADO-RS shim or the
  existing Cornerstone `wadouri` path, and the RIG holds no HTTP transport to the archive.
- **If not** (cloud PACS): add certificate pinning, a bandwidth/egress estimate, and a documented
  failure mode for the WAN link — plus a decision on whether studies are cached locally.
- **Owner**: Radiology vendor. **Needs**: the vendor's DICOM conformance statement — no substitute.

**Evidence received 2026-12-20: three candidate archives documented.** `Docs/conformance/` now holds a
conformance statement for each candidate — Sante PACS Server 4.6.4, dcm4chee Arc 5.29.2 and Orthanc
1.13.1 — and `12-decision-log.md` §2.1 compares them. The short version: DIMSE C-STORE and C-FIND are
supported by all three, all three are on-premise, and **DICOMweb is the only differentiator** (native in
dcm4chee, plugin-only in Orthanc, not claimed by Sante). **Sante publishes no conformance statement at
all** — its document is assembled from the product page and network guide and carries ten explicit
object-level gaps, so choosing Sante makes a `storescu`/`findscu` sweep against the installed system a
Phase 2 prerequisite.

The 2026-12-19 test-PACS material from `orthanc-dicom-conformance-kb/` (Orthanc 1.13.1) and
`dcm4chee-arc-kb/` (dcm4chee Arc 5.36) still stands as the harness reference and had constrained the
design as follows:

| Product | Storage | Q/R | MWL | DICOMweb | Constraint it imposes |
|---|---|---|---|---|---|
| Orthanc 1.13.1 | C-STORE SCP **and** SCU | C-FIND/MOVE/GET in both roles | SCP only | plugin | Can act as a C-STORE SCU, so it can be the sender in a re-push test |
| dcm4chee Arc 5 | Storage AE **SCP only** | Q/R AE **SCU only** | SCP | native QIDO/STOW/WADO | Cannot be assumed to push studies; any archive-to-archive re-push must not rely on its Storage AE |

Two consequences worth noting in the meeting: the software supports the recommendation's DIMSE floor,
so **the test side of D2 can be treated as answered**; and `dcm4chee-arc-kb/99-gotchas.md` records a
conflict between that product's overview and its Q/R tables, so its Q/R roles must be confirmed against
the running product before Phase 3 depends on them.

What is **still** unanswered is the production PACS — and that is the part that decides the outbound
design, the certificate and the firewall rules. Do not read the test-PACS evidence as closing D2.

### D3 — Viewer

- **Q**: extend Cornerstone 2.2.8 to DICOMweb, adopt cornerstone3D, or embed OHIF?
- **Rec**: **keep Cornerstone 2.2.8 exactly as-is for legacy studies, add a separate DICOMweb viewer
  route for new studies.**
- **Why**: the existing viewer is the only path that can open the legacy `DCM_DicomFiles` blobs, and it
  works. Replacing it is the one change that would strand legacy studies. A second route costs one
  Angular module and keeps both paths testable.
- **If not** (replace outright): Phase 3 must re-implement blob viewing or leave historical studies
  unreadable — a clinical-records problem, not a UI problem.
- **Owner**: Radiology head + IT. **Needs**: a one-day spike against a test PACS before the choice is
  fixed, if cornerstone3D is the preference.

### D4 — Pixel storage for new studies

- **Q**: PACS-only, or continue storing pixels in SQL?
- **Rec**: **confirm PACS-only (`StorageBackend='PACS'`) for new studies; freeze `DCM_DicomFiles`.**
- **Why**: already implemented that way behind flags (DT-3). `varbinary(max)` blobs are why scans are
  slow and why the backup is ~190 MB.
- **If not**: the whole storage policy, the backup/DR estimate and the Phase 2 index design change.
  Reversing this is a re-plan, not a toggle.
- **Owner**: IT + radiology head.

### D5 — Gateway runtime

- **Q**: .NET 8 Windows Service, or a net461 service reusing `DanpheEMR.DalLayer`?
- **Rec**: **confirm .NET 8** — already implemented that way (DT-1, `Code/RadiologyGateway`).
- **Why**: DICOM and HL7 libraries target modern frameworks, and the service needs long-lived sessions
  that IIS recycling destroys. Sharing EF6 models across processes would create two writers to the EMR
  database.
- **If not**: the gateway is rebuilt on net461 with older libraries; the service-identity and DTO work
  survives, the transport layer does not.
- **Owner**: IT.

### D6 — Patient identity

- **Q**: is `PAT_Patient.PatientCode` authoritative and stable enterprise-wide? Is an MPI planned?
- **Rec**: **treat `PatientCode` as authoritative *only* with a written stability guarantee from
  hospital administration; otherwise treat every inbound study as unmatched.**
- **Why**: `RAD_INT_UnmatchedStudy` and the manual-link flow already exist for exactly this case. The
  integration never fuzzy-matches — a wrong link is a clinical-safety event, a queued study is an
  operational one.
- **If not** (no guarantee, no MPI): expect a heavy reconciliation workload from day one; staff the
  queue and define the linking SOP before Phase 2 go-live.
- **Owner**: hospital administration.

### D7 — De-identification and export

- **Q**: is there a teaching or research export need requiring PS3.15 Annex E now?
- **Rec**: **not now; define the trigger (first research request) and revisit then.**
- **Why**: no export requirement has been raised. De-identification is a separate flow with its own
  audit obligations and an irreversible-failure mode (a missed identifier in an export).
- **If not** (needed now): Phase 6 grows a de-identification pipeline and a compliance review before
  any export is allowed.
- **Owner**: compliance.

### D8 — Hardening the legacy controllers

- **Q**: approve adding `[AuthorizationFilter]` to `RadiologyController`/`DicomController` as a separate
  change?
- **Rec**: **approve as a separate change, scheduled after Phase 2 has test coverage — not bundled with
  the integration work.**
- **Why**: both endpoints are currently reachable without a policy attribute, which is a real exposure,
  but adding one changes behaviour for every deployed modality and the SPA. It needs its own test pass.
- **If not**: the exposure stays; record it as an accepted risk with a review date rather than leaving
  it undocumented.
- **Owner**: IT security.

---

## 4. AE-title / IP matrix (template)

Fill every row before Phase 2 starts. A row with no owner is a firewall request nobody raised.

| # | System | Role | AE title | IP | Port | TLS | Direction | Purpose | Owner |
|---|---|---|---|---|---|---|---|---|---|
| 1 | CT scanner | Modality | | | 11112 | required | → RIG | C-STORE inbound | |
| 2 | MR scanner | Modality | | | 11112 | required | → RIG | C-STORE inbound | |
| 3 | US / CR / DR | Modality | | | 11112 | required | → RIG | C-STORE inbound | |
| 4 | PACS | Archive | | | | required | RIG ⇄ PACS | C-STORE out, C-FIND, (QIDO/WADO if offered) | |
| 5 | RIS (if any) | Orders/reports | | | 2575 | required | RIG ⇄ RIS | MLLP / HL7 | |
| 6 | RIG host | Gateway | DANPHE_RIG | | 11112 / 8443 / 8081 | required | ⇄ EMR | HTTPS to `api/Integration/Radiology` | |
| 7 | EMR (IIS) | System of record | — | | 443 | required | ⇄ RIG | Integration API | |
| 8 | Viewer network | Browser | — | | 443 | required | → RIG | DICOMweb, study-scoped token | |

Rules that apply to every row: TLS 1.2+ only; the RIG is the only host allowed to reach the PACS; the
browser never receives a PACS URL or credential; `AllowedRemoteAddresses` in `IntegrationTokenConfig`
must list the RIG host, not a subnet, unless the subnet is a dedicated VLAN.

---

## 5. Inputs that must exist before Phase 2 (external lead time)

| Input | From | Blocks |
|---|---|---|
| PACS DICOM conformance statement | vendor | D2, all of Phase 2 |
| RIS interface specification (if a RIS exists) | vendor | D1, Phase 4–5 |
| Written statement on `PatientCode` stability / MPI plan | hospital administration | D6, reconciliation staffing |
| Firewall rules for rows 1–4 and 6–8 of §4 | IT network | any traffic at all |
| Server certificate for the RIG host (and its thumbprint) | IT | TLS on every listener |
| Test PACS instance (Orthanc or dcm4chee) and an MLLP simulator | IT | backlog item 7, Phase 2 verification |
| Radiology sign-off on the unmatched-study linking SOP | radiology head | Phase 2 go-live |

---

## 6. Baseline capture: what is automated and what is not

Automated, and part of the repository:

```powershell
# from the repository root; exit code = number of failed checks
dotnet build Code\Utilities\LegacyDicomContractTest\LegacyDicomContractTest.csproj -v m `
  "/p:TargetFrameworkRootPath=$env:USERPROFILE\.nuget\packages\microsoft.netframework.referenceassemblies.net461\1.0.3\build\"
.\Code\Utilities\LegacyDicomContractTest\bin\Debug\net461\LegacyDicomContractTest.exe (Get-Location).Path

# after an intentional contract change, regenerate and review the diff
.\Code\Utilities\LegacyDicomContractTest\bin\Debug\net461\LegacyDicomContractTest.exe (Get-Location).Path --write-snapshot
```

It freezes the payload shape (a realistic `DicomWrapperVM` post still deserialises field by field), the
four models' member names and types, and the controller's route, base class, `[HttpPost] Post()`
signature and `fileData` key. It does **not** exercise the database behind the action and cannot see
JSON formatting options — say so rather than implying the ingest is fully covered.

Not automated, needs a human, one sitting, before Phase 2:

1. Open the legacy viewer on a known study (`/DicomViewer` route, `api/Dicom/byDicomFileId?id=…`) in the
   deployed build and capture a screenshot with the study UID visible.
2. Open the radiology report screen for the same requisition and capture it.
3. Store both under the project documentation as the "before" reference for Phase 3 coexistence.

---

## 7. Phase 0 exit checklist

- [x] D1, D3–D8 signed in `12-decision-log.md` with date and approver (all followed their
      recommendations; no phase is stopped) — **D2 still open**, blocked on the vendor conformance
      statement
- [x] D2 signed 2026-12-20: dcm4chee Arc 5.29.2, DICOMweb + DIMSE, on-premise
- [x] Conformance statements received for all three candidates; dcm4chee selected (`Docs/conformance/`)
- [ ] AE-title / IP matrix (§4) complete, every row owned
- [ ] Firewall and certificate requests raised
- [x] Build gate runnable and green
- [x] Legacy ingest baseline frozen by an automated test
- [ ] Legacy viewer and report screenshots captured (§6)
- [ ] Test PACS and MLLP simulator available (backlog item 7)

When the first four are ticked, Phase 2 can start. Phase 1 is already merged and safe: with the
`Radiology` flags at `'0'` the system behaves exactly as before that commit.
