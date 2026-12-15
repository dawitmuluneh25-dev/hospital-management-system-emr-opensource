# Data model and field mappings

Source of truth: plan §7. This file is the working copy used while coding; if the two diverge, the
plan is authoritative and this file is corrected.

## Field-level mapping

| Enterprise concept | EMR source | DICOM | HL7 v2.5.1 | FHIR R4 |
|---|---|---|---|---|
| Patient identifier | `PAT_Patient.PatientCode` | `PatientID` (0010,0020) + `IssuerOfPatientID` = hospital code | `PID-3` (with assigning authority) | `Patient.identifier` |
| Patient name | `PAT_Patient.FirstName/MiddleName/LastName` | `PatientName` (0010,0010) as `Family^Given` | `PID-5` | `Patient.name` |
| Birth date / sex | `PAT_Patient.DateOfBirth`, `Gender` | `PatientBirthDate` (0010,0030), `PatientSex` (0010,0040) | `PID-7`, `PID-8` | `Patient.birthDate`, `gender` |
| Visit | `PatientVisitId` | `AdmissionID` (0038,0010) | `PV1-19` | `Encounter.identifier` |
| Order / accession | `ImagingRequisitionId` → `RAD-{id:D8}` | `AccessionNumber` (0008,0050) | `ORC-2`/`OBR-2` (placer), `ORC-3`/`OBR-3` (filler) | `ServiceRequest.identifier` |
| Procedure | `RAD_MST_ImagingItem.ProcedureCode` | `RequestedProcedureCodeSequence` / `ProcedureCodeSequence` | `OBR-4` (code^text^system) | `ServiceRequest.code` |
| Study | `DCM_PatientStudy.StudyInstanceUID` | `StudyInstanceUID` (0020,000D) | `ORC-4`/`OBR-3` (filler order = study) | `ImagingStudy.identifier` |
| Report text | `RAD_PatientImagingReport.ReportText` | `TextSR` / encapsulated PDF (secondary capture only) | `OBX-5` (`OBX-2`=`TX` or `ED`) | `DiagnosticReport.conclusion`, `presentedForm` |
| Report status | `ImagingReportModel.OrderStatus` | — | `OBR-25` + `ORC-1` (`SC`/`CM`/`CA`) | `DiagnosticReport.status` |
| Reporter | `PerformerId` / `PerformerName` | `ReferringPhysicianName` / `PerformingPhysicianName` | `OBR-32` / `OBR-34` | `DiagnosticReport.performer` |
| Ordering doctor | `PrescriberId` / `Name` | `ReferringPhysicianName` (0008,0090) | `ORC-12` / `OBR-16` | `ServiceRequest.requester` |

Names: `PatientName` is `Family^Given^Middle^Prefix^Suffix` and the EMR stores the parts separately.
Joining and splitting happens in one mapper class, tested once — not in every call site.

## Identity rule (the main duplicate-study risk)

`DCM_PatientStudy.PatientId` is currently a free `string` with no validation, which is how the same
patient ends up with several study identities. Therefore:

- `PatientID` sent by a modality must equal `PAT_Patient.PatientCode`, with an explicit issuer.
- The RIG resolves `(PatientID, Issuer)` before creating anything. Unresolved → `RAD_INT_UnmatchedStudy`
  with raw values preserved; the images are still stored (they are clinically real).
- No fuzzy matching on name and date of birth. A wrong-patient link is worse than an unmatched study.
- `RAD_INT_StudyLink.LinkSource` records how a link was made: `MWL`, `ACCESSION` or `MANUAL`, with
  `CreatedBy`/`CreatedOn`. Every manual link is reviewable.
- `A40` merge moves references and keeps the old identifier as an alias — see `hl7v2-messages.md`.

## Accession rule

`RAD-{ImagingRequisitionId:D8}` when the EMR owns numbering (default, decision D1). It is the
correlation key across ORM, DICOM `AccessionNumber`, MWL and the index, so:

- it is generated once, at requisition creation, and never re-derived;
- when the RIS owns numbering, the inbound accession is stored verbatim and the rule is bypassed —
  flag this in the endpoint configuration, not in code branches scattered across services;
- a study whose `AccessionNumber` is empty is not rejected: index it by UID alone and let the
  unmatched queue resolve it.

## New tables (all additive, `RAD_INT_*` prefix)

| Table | Purpose | Key columns |
|---|---|---|
| `RAD_INT_Study` | Local index of known studies | `StudyIndexId`, `StudyInstanceUID` (unique), `AccessionNumber`, `PatientId`, `PatientVisitId`, `ImagingRequisitionId` (nullable), `StudyDate`, `Modality`, `StudyDescription`, `SeriesCount`, `InstanceCount`, `StorageBackend`, `PacsAeTitle`, `IsAvailable`, `LastSyncedOn` |
| `RAD_INT_StudyLink` | Study ↔ requisition/report linkage and provenance | `StudyLinkId`, `StudyIndexId`, `ImagingRequisitionId`, `ImagingReportId`, `LinkSource`, `CreatedBy`, `CreatedOn` |
| `RAD_INT_UnmatchedStudy` | Studies without an order or unknown patient | `UnmatchedId`, `StudyInstanceUID`, `PatientIdRaw`, `PatientNameRaw`, `AccessionRaw`, `ReceivedOn`, `ResolvedStudyIndexId` |
| `RAD_INT_MessageLog` | Inbound/outbound HL7 and DICOM event log (inbox) | `MessageLogId`, `Direction`, `Protocol`, `MessageType`, `ControlId`, `AccessionNumber`, `PayloadRef`, `Status`, `AttemptCount`, `FirstSeenOn`, `LastAttemptOn`, `ErrorText` |
| `RAD_INT_Outbox` | Durable outbound queue | `OutboxId`, `Destination`, `PayloadType`, `PayloadJson`, `IdempotencyKey` (unique), `NextAttemptOn`, `AttemptCount`, `State` |
| `RAD_INT_WorkflowEvent` | State transitions per requisition | `EventId`, `ImagingRequisitionId`, `FromState`, `ToState`, `Actor`, `ActorType`, `OccurredOn`, `Detail` |
| `RAD_INT_ViewerToken` | Short-lived study-scoped viewer access | `TokenId`, `UserId`, `StudyInstanceUID`, `IssuedOn`, `ExpiresOn`, `ConsumedOn`, `IssuerIp` |
| `RAD_INT_Endpoint` | PACS/RIS/modality registry | `EndpointId`, `Name`, `Kind`, `AeTitle`, `Host`, `Port`, `UseTls`, `IsActive`, `RoutingRule` |
| `RAD_INT_DeadLetter` | Poison messages with replay state | `DeadLetterId`, `Source`, `PayloadRef`, `Reason`, `FirstFailedOn`, `ReplayedOn`, `ReplayedBy` |

All carry `CreatedBy`/`CreatedOn`/`ModifiedBy`/`ModifiedOn` per house convention. Foreign keys into
`RAD_*`/`PAT_*` are `NO ACTION` on delete — there are no cascades into clinical data.

## Storage policy

| Backend | Meaning | Viewer |
|---|---|---|
| `PACS` | Pixel data lives in the PACS only | Modern DICOMweb viewer |
| `LOCAL` | In RIG staging, awaiting PACS confirmation | Modern viewer, read-only, marked "not archived" |
| `LEGACY_DB` | Pre-existing `DCM_DicomFiles.FileBinaryData` + disk copy | Existing Cornerstone `wadouri` viewer |

- New studies never add rows to `DCM_DicomFiles`. That table is frozen legacy.
- Legacy blobs are kept even after an optional re-push to the PACS — they are the audit copy.
- `RAD_INT_*` tables contain no pixel data. Ever.
- A study is viewable in exactly one viewer, decided by `StorageBackend`, so no user hits a broken
  viewer during coexistence.

## Schema delivery

There are no EF migrations in this repository and the EMR schema exists only as a `.bak` plus a
destructive cleanup script. The new convention, additive and adoptable without touching existing
scripts:

```
Database/Incremental/RAD_INT_001_tables.sql
Database/Incremental/RAD_INT_002_indexes.sql
Database/Incremental/RAD_INT_003_seed_endpoints.sql
```

Each script: idempotent (`IF NOT EXISTS` for tables, indexes, constraints), safe to re-run, no
`ALTER`/`DROP` on existing objects, and it records its own application in `RAD_INT_SchemaVersion`.
Verify by running the script twice against a local dev database and confirming no error and no
duplicate rows. Never run anything against a hospital database.

## Backfill

After Phase 2, index every `DCM_PatientStudy` row into `RAD_INT_Study` with
`StorageBackend='LEGACY_DB'`. Batched, idempotent by `StudyInstanceUID`, resumable, and it must
tolerate rows with null `StudyInstanceUID` by skipping and reporting them rather than failing.

## Nullability and time

- `PatientId` in `RAD_INT_Study` is nullable only for unmatched studies; once resolved it is
  required.
- All datetimes are UTC. DICOM `DA`/`TM` are local by convention and are normalised on ingest.
  Nepali (BS) dates are display-only and never keys.
- `StudyDate` keeps the source value plus a normalised UTC column, so a query never has to guess.
