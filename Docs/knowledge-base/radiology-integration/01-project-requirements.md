# Project requirements

## 1. Objective

Add a modern, integrated radiology workflow to the existing Danphe EMR / HIMS. The system already
has a radiology module — requisitions, reports, billing hooks, a separate PACS database of DICOM blobs
and a Cornerstone viewer — but it is closed: images arrive only through a JSON push from an external
listener, nothing speaks DICOM or HL7, reports cannot come from an external RIS, and there is no study
index worth querying. The work closes that gap without replacing the module.

Five goals, in the order they were stated:

1. **External PACS integration** — forwarding, storage and retrieval of studies.
2. **HL7 integration** — orders and results exchanged with an external RIS/HIS.
3. **Medical image viewer integration** — a viewer that reads studies from the PACS, not from SQL blobs.
4. **External RIS integration** — accept an outside RIS as the order and/or report author.
5. **End-to-end optimisation of the radiology workflow** — order → acquisition → report → distribution,
   measured, with unmatched studies and failures visible rather than silent.

## 2. Hard constraint

> **Do not modify existing functionality; preserve backward compatibility throughout.**

This is not a stylistic preference; it is the acceptance gate for every phase. Operationally it means:

| Rule | Consequence |
|---|---|
| Additive only — new tables, new routes, new files | No `ALTER`/`DROP` on existing tables or columns; no change to `api/Radiology*`, `api/Dicom*`, `RAD_*` or `DCM_*` contracts |
| New paths behind flags, default **off** | A release is rolled back by configuration, not by reverting code |
| Legacy paths survive permanently | The JSON ingest (`POST /api/Dicom`) and the existing Cornerstone viewer keep working; modalities that cannot speak DICOM will keep using them |
| No refactoring of legacy code on the way past | The 3,900-line `RadiologyController` stays as it is until a later phase has test coverage |
| Security hardening of legacy endpoints is separate | Adding `[AuthorizationFilter]` to existing controllers changes behaviour, so it is a separately approved change |

## 3. Scope

### In scope

- An out-of-process **Radiology Integration Gateway (RIG)** owning DICOM SCP/SCU, DICOMweb, HL7 MLLP and
  the PACS/RIS connections.
- New additive EMR surface: integration controllers, a study index and messaging tables (`RAD_INT_*`),
  service-identity authentication, study-scoped viewer tokens, workflow events and audit.
- DICOM (PS3.3/3.4/3.6/3.7/3.8/3.15), DICOMweb (PS3.18), HL7 v2.5.1 over MLLP, and a later FHIR R4 read
  API — see `02-implementation-plan.md` §4.
- An incremental, idempotent DDL convention under `Database/Incremental/`.
- New SPA routes for the study list and viewer; existing screens keep working unchanged.
- Test harness against a real test PACS (Orthanc/dcm4chee) and an MLLP simulator.

### Out of scope

Recorded as explicitly *not* proposed, because each is a separate programme with its own risk profile:

- Rewriting `RadiologyController` or deleting its dead code.
- Moving the web app off .NET Framework 4.6.1 / off EF6.
- Replacing the existing Angular 7 SPA or upgrading Angular.
- Changing existing report, billing or requisition screens.
- Removing the legacy JSON ingest or the existing Cornerstone viewer.
- Fixing the pre-existing committed secrets, the licence-parameter state, or the CI pipeline's
  Angular-only build (the CI fix is a prerequisite for release, tracked separately).

## 4. Non-functional requirements

| Area | Requirement |
|---|---|
| Durability | A received study or message is persisted before it is acknowledged; nothing is lost on a crash |
| Idempotency | Re-sent SOP instances and repeated HL7 control IDs are no-ops, keyed on `SOPInstanceUID` / `MSH-10` |
| Patient safety | No fuzzy patient matching; unresolved identities go to an unmatched queue, never to a guessed patient |
| Privacy | PHI excluded from logs by a redaction policy; HL7 payloads stored encrypted or under restrictive ACL |
| Auditability | Order/report changes in `DanpheAudit`; study access in `RAD_INT_WorkflowEvent` plus an ATNA-style record |
| Interoperability | Conformance is proven against a real PACS and a real MLLP peer, not only in unit tests |
| Performance | 500 MB multi-series CT via STOW, 20 concurrent viewers, 100k-study index queries — measured at p95 |
| Availability | Single-server deployment accepted as a known risk; queue durability and service recovery actions are the mitigation |
| Reversibility | Flags off + service stopped returns the system to today's behaviour; DB changes are additive, so no down-migration exists or is needed |
| Operability | Every queue is inspectable; dead letters replayable by an operator without a database session |

## 5. Acceptance criteria

Phase-level exit criteria are in `02-implementation-plan.md` §16 and repeated as gates in
`05-interoperability-guide.md`. The project as a whole is done when:

1. A modality sends a study that lands in the PACS and in the EMR index, with no operator action.
2. A radiologist reads that study in the modern viewer while an older study still opens in the legacy
   viewer.
3. An external RIS can create an order and deliver a signed report, both visible in the EMR.
4. Turnaround (order → acquired → signed) is measured and reported, and critical results are
   acknowledged.
5. With every flag off, the system behaves exactly as it did before the change.

## 6. Decisions that block the start

Eight decisions must be signed before Phase 1; they are listed with owners in `12-decision-log.md`.
The three that change the shape of everything else: who owns the order (EMR or RIS), what services the
PACS actually offers (DIMSE only, or DICOMweb too), and whether new pixel data stays out of SQL Server
(it should).
