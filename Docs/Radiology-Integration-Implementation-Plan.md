# Radiology Module — Architecture Assessment & Implementation Plan

| | |
|---|---|
| **Repository** | `hospital-management-system-emr-opensource` (fork: `dawitmuluneh25-dev/...`), branch `master` |
| **System** | Danphe EMR / HIMS — ASP.NET Core MVC 2.x on **.NET Framework 4.6.1**, EF6, SQL Server, Angular 7 SPA |
| **Scope** | Add external PACS, HL7, image viewer, external RIS and end-to-end radiology workflow support |
| **Constraint** | **No modification of existing functionality.** Every change below is additive; existing tables, routes, screens and the legacy DICOM ingest path keep working unchanged |
| **Status** | Design proposal — no code or schema was changed to produce this document |
| **Date** | 2026-12-15 |

---

## 1. Executive summary

The system already contains a working, if minimal, radiology **order → report → billing** loop: requisitions and reports in `RAD_*` tables, a hospital-side "mini PACS" schema (`DCM_*`) in a separate `Danphe_PACS` database, a JSON/HTTP DICOM uploader, and a Cornerstone 2.x viewer that replays stored Part-10 bytes. What it does **not** contain is any network-level imaging interoperability: no DICOM DIMSE service, no DICOMweb, no modality worklist, no HL7, no external PACS or RIS connector, and no study index that survives outside the local database.

**Recommendation:** do not modify the web application's core. Add a **separate, out-of-process Radiology Integration Gateway (RIG)** that owns all DICOM/HL7 network I/O and PACS/RIS connections, and extend the EMR with a small set of **new, additive** endpoints, tables and screens that the gateway calls and the SPA consumes. The EMR stays the system of record for orders, reports and billing; the PACS becomes the system of record for pixel data; the gateway becomes the system of record for interface traffic, retries and reconciliation.

This is a *strangler* pattern: the legacy JSON ingest (`POST /api/Dicom`) and the legacy Cornerstone viewer continue to work for historical studies, while all new studies flow through DICOMweb/DIMSE and are indexed for the new viewer. Nothing is removed, so backward compatibility is structural rather than promised.

Three decisions drive everything else and must be settled before build starts (§17): **who owns the order** (EMR or RIS), **which PACS** and its conformance profile, and **whether pixel data stays in SQL Server** (it should not, for new studies).

---

## 2. As-is assessment

### 2.1 Platform and stack

| Layer | Reality (verified) |
|---|---|
| Web | ASP.NET Core MVC 2.x (`Microsoft.AspNetCore.*` 2.0.0), `TargetFramework net461` (`Code/Websites/DanpheEMR/DanpheEMR.csproj`) |
| Language | C# 7.3 (no `LangVersion` override) — no C# 8+ syntax |
| Data | EF 6.2.0 (`System.Data.Entity`), one `DbContext` per module in `Code/Components/DanpheEMR.DalLayer`; connection strings via `IOptions<MyConfiguration>` |
| Databases | `DanpheEMR_OpenSource` (EMR) + `Danphe_PACS` (DICOM metadata/blobs) + `DanpheAdmin` (RBAC + audit) on one SQL Server instance |
| Front end | Angular 7.1 (TS 3.1.6, RxJS 6.4), NgModule architecture, served from `wwwroot/DanpheApp/dist` inside the Razor shell `Views/Home/Index.cshtml` |
| Hosting | IIS with `AspNetCoreModule`, `processPath="%LAUNCHER_PATH%"` (`web.config`) — in-process hosting, single app pool |
| Cross-cutting | Serilog (file + Seq), Audit.NET → `DanpheAudit`, FluentValidation (explicit invocation), AutoMapper, Swashbuckle (dev only), SignalR (`FonePayHub`) |
| Background work | **None hosted.** `DanpheEMR.Jobs` is a console EXE run once and exit; no Hangfire/Quartz/`IHostedService`/`Timer` anywhere. In-app "background" work is `Task.Run(...)` fire-and-forget |
| CI/CD | `bitbucket-pipelines.yml` builds only the Angular app (`npm install`, `ng build --watch`, `ng build --prod`) with no server build, no test stage, no deploy step |
| DB delivery | No EF migrations (`**/Migrations/*.cs` absent). EMR schema ships as a 190 MB `.bak`; only `DanpheAdmin` and a destructive `CleanUpScript.sql` exist as scripts. **No DDL for any `RAD_*`/`DCM_*` table is in the repository** |

### 2.2 Radiology domain as implemented

| Concern | Current implementation |
|---|---|
| Masters | `RAD_MST_ImagingType`, `RAD_MST_ImagingItem` (with `ProcedureCode`, `TemplateId`, `IsValidForReporting`), `RAD_MST_FilmType`, `RAD_CFG_ReportTemplates`, `RAD_MST_TemplateStyle` |
| Orders | `RAD_PatientImagingRequisition` — `ImagingRequisitionId`, `PatientId`, `PatientVisitId`, `ImagingTypeId/ItemId`, `ImagingDate`, `OrderStatus`, `Urgency`, `BillingStatus`, `BillingTransactionItemId`, `ServiceItemId`, `PrescriberId/Name`, `IsScanned`, `ScannedBy/On`, `ScanRemarks`, `FilmTypeId`, `FilmQuantity` |
| Reports | `RAD_PatientImagingReport` — 1:1 with requisition (`ImagingRequisitionId` is the PK), `ReportText`, `Signatories`, `PatientStudyId`, `ImageFullPath`, `ReportTemplateIdsCSV`, `PerformerId/Name`, `ReferredById/Name`, `PrintCount` |
| Imaging storage | `DCM_PatientStudy` (`PatientStudyId`, `PatientId` as **string**, `StudyInstanceUID`, `StudyDate`, `Modality`, `IsMapped`), `DCM_Series`, `DCM_DicomFiles` (`SOPInstanceUID`, `FilePath`, **`FileBinaryData` varbinary**, `FileToolData` annotations) |
| Ingest | `POST /api/Dicom` accepts JSON `DicomWrapperVM` (pre-parsed metadata + `FileBytes`), de-duplicates by UID, writes the file under `DestinationPathAPI\{PatientName}-{studyId}\...` **and** stores the same bytes in SQL |
| Viewer | Cornerstone 2.2.8 + `cornerstone-tools` + `cornerstone-wado-image-loader` (used only as a `wadouri` decoder), `dicom-parser`; reads `GET /api/Dicom?reqType=getAllData` and `GET /api/Dicom/byDicomFileId`; annotations saved with `PUT /api/Dicom` |
| Reports UI | Angular `radiology` module: requisition list, reports list, add/edit report, file upload, ward billing, edit doctors; print via Word `.dotx` + OpenXML AltChunk (`RadiologyReportController`) |
| Billing linkage | Requisition carries billing status/item id; cancellation and ward billing go through `/api/Billing/*`; two stored procedures (`SP_Bill_OrderStatusUpdate_Radiology`, `SP_Update_RadiologyProvider_In_BillTransactionItem`) are referenced but **not defined in the repo** |
| Code health | `RadiologyController.cs` is 3,900 lines with business logic inline, five `DbContext`s constructed per request, a commented-out block from line 2176–3705, and an orphan `PostReport` action. Only `IRadiologySettingService` exists as a service layer |

### 2.3 Authentication and authorization (critical for integration design)

- **Two parallel mechanisms.** A JWT (HS256, key in `appsettings.json`, 1440-minute lifetime) is issued at login with `currentUser` and `userId` claims; a **session** holds `currentuser`, `validpermissionlist`, `user-roles`.
- `ExceptionMiddleware` throws `SessionExpiredException` when `Session.Get<RbacUser>("currentuser")` is null for any non-excluded path (`Middlewares/ExceptionMiddleware.cs:38-74`). **Therefore any endpoint an external system must call cannot rely on session state.**
- `[AuthorizationFilter("policy")]` exists and validates the JWT then resolves policy→role mappings via `RolePolicyService`/`RBAC_Policies`, but its **only occurrence in the codebase is commented out** (`BillingController.cs:1538`). `DanpheDataFilter` / `DanpheViewFilter` exist and are not applied to the radiology or DICOM controllers. Effective enforcement today is "logged-in session exists", not permission-based.
- `RBAC` (`DanpheEMR.Security`) provides roles, permissions, routes, `IsSysAdmin`, and `EncryptPassword`/`DecryptPassword` (TripleDES/ECB, MD5-derived key, hard-coded salt).
- **No CORS configuration exists** (`AddCors`/`UseCors` absent) — everything is same-origin today.

### 2.4 Audit, logging, configuration

- Audit.NET writes to `DanpheAudit` in `DanpheAdmin` with `Data` JSON + `LastUpdatedDate`; disabled globally unless `IsAuditEnable` is true (`Startup.cs:51-70, 166-178`). EF-level auditing for contexts deriving `AuditDbContext`; custom fields via `AddAuditCustomField("ChangedByUserId", ...)`.
- Serilog: console + daily file `Logs/DanpheEMR-.log` + Seq sink at `http://localhost:5341/`; MSSqlServer sink present but commented out. No correlation-ID convention.
- Configuration: **one** `appsettings.json` (with comments, so not strict JSON), bound to `MyConfiguration`. Integration credentials for SSF/HIB/IRD/SMS are **JSON blobs in `CORE_CFG_Parameters`** in the database, not in config; `HttpClient` is constructed per call with a Basic auth header. Secrets committed to the repo today include the JWT signing key and a Seq API key.

### 2.5 Integration patterns that already exist (and can be reused)

| Pattern | Precedent | Implication for radiology |
|---|---|---|
| Out-of-process companion service owning device I/O | LIS analysers: EMR is a pure HTTP client of `LISDataBaseUrl + "api/MachineData/"` (`Services/LIS/LISService.cs:35`); the listener itself is **not in this repo** | Exactly the model to reuse for PACS/HL7: keep protocol I/O outside IIS |
| Config in DB, not files | `CORE_CFG_Parameters` groups `SSF`, `GovInsurance`, `IRD`, `Lab`, `Radiology` | Put PACS/HL7 settings in `Radiology`-group parameters (no new config plumbing) |
| Fire-and-forget external call | `Task.Run(() => BillingBL.SyncToSSFServer(...))` | Acceptable for claims; **not** acceptable for DICOM/HL7 — needs a durable queue |
| Feature flags | `MyConfiguration.EnableDirectFonePay`, `RealTimeSSFClaimBooking`, DB parameter `Radiology/EnableDicomImages` | Same mechanism gates every phase below |
| SignalR for live status | `FonePayHub` at `/FonePayTransactionStatus` | Reusable for worklist/study-arrival notifications |
| Silent failure on outage | `LISService` swallows HTTP errors and returns an empty list | A trap to avoid: interface failures must be visible and reconcilable |

### 2.6 Deployment model

IIS in-process hosting (single app pool), Kestrel bootstrap via `Program.cs`, SDK pinned at 8.0.302 in `global.json`, NuGet via `packages.config` into `Code/Solutions/packages`, Angular built to `dist/DanpheApp` and referenced by the Razor shell. No containerisation, no app-pool documentation, no server-side CI.

### 2.7 What does not exist (verified, not assumed)

1. No DICOM DIMSE (C-STORE SCP/SCU, C-FIND, C-MOVE, C-GET) and no modality worklist.
2. No DICOMweb (QIDO-RS, WADO-RS, STOW-RS); the "WADO" loader is a local byte decoder.
3. No HL7 v2 or FHIR interface; no MLLP listener/sender; no message log.
4. No external PACS or RIS connectivity — "PACS" in the code is a database name, a legacy-named action (`ImgingFilesFromPACS`) and an optional UI hyperlink from `Radiology/PACSServerConfiguration`.
5. No server-side DICOM parsing library (no fo-dicom/Dicom.Net), therefore no metadata extraction, compression handling or de-identification.
6. No study index outside `DCM_*`, no storage tiering, no retention/purge (`DELETE /api/Dicom/{id}` is an empty method).
7. No radiology service layer, no test project for radiology, no schema DDL for `RAD_*`/`DCM_*`.
8. No permission enforcement on radiology/DICOM endpoints.

---

## 3. Gap analysis against the five goals

| Goal | Current state | Required capability |
|---|---|---|
| External PACS: forwarding, storage, retrieval | Local SQL blobs + disk copy; no outbound connection | DICOM C-STORE SCU + STOW-RS out; C-FIND/C-MOVE/C-GET + QIDO/WADO in; per-modality routing rules; store-and-forward with retry |
| HL7 integration | None | MLLP v2.5.1: ADT^A08/A40 in, ORM^O01 in/out, ORU^R01 out (and in, when RIS reports), MDM^T02 for documents |
| Medical image viewer | Cornerstone 2.x over DB blobs | Viewer over DICOMweb (WADO-RS) with study/series/instance metadata from QIDO-RS; short-lived scoped tokens; keep legacy path for old studies |
| External RIS | None | Accession-based order/report exchange, one owner-direction per deployment, reconciliation of unknown accession numbers |
| End-to-end workflow | Linear, silent states (`OrderStatus`, `IsScanned`, `IsMapped`) | Explicit state machine, event log, SLA timers, worklists, critical-result notification, orphan-study reconciliation |

---

## 4. Standards and interfaces

### 4.1 Applicable standards

| Standard | Use here | Notes |
|---|---|---|
| **DICOM PS3.3/3.4/3.6** IODs, services, data dictionary | C-STORE, C-FIND, C-MOVE/C-GET, MWL | Modality worklist item = scheduled procedure step |
| **DICOM PS3.7/3.8** DIMSE + network protocol | AE titles, association negotiation, transfer syntaxes | Explicit VR Little Endian + JPEG/JPEG2000 as negotiated |
| **DICOM PS3.15** Security profiles | TLS, de-identification, audit | Site must agree on a security profile before go-live |
| **DICOMweb PS3.18** | QIDO-RS, WADO-RS, STOW-RS, (optionally UPS-RS) | The viewer's contract; also the forward path for a cloud/enterprise viewer |
| **HL7 v2.5.1** (MLLP) | ADT^A08/A40, ORM^O01, ORU^R01, MDM^T02, (SIU^S12–S26 optional) | v2.3.1 fallback only if the RIS/vendor demands it |
| **HL7 FHIR R4** | Read-only interop API (ImagingStudy, DiagnosticReport, ServiceRequest, Observation, Patient, Practitioner, DocumentReference) | Phase 6+; also the natural fit for the existing SSF/HIB FHIR-style integrations |
| **IHE Radiology** — SWF.b, RWF, IRA, XDS-I.b | Vocabulary and actor split for PACS/RIS/viewer | Use SWF.b to justify MWL + MPPS + storage commitment |
| **ATNA / RFC 3881 + DICOM audit** | Audit trail of study access and export | Maps onto existing `DanpheAudit` + file/Syslog |
| **DICOM PS3.15 Annex E** | De-identification for teaching/export | Only for outbound research/export flows |
| **ISO 27799 / local privacy law** | PHI handling, minimum necessary, retention | Drives log redaction and access review |

### 4.2 Interface matrix

| Interface | Direction | Protocol / standard | Owner of the interaction |
|---|---|---|---|
| Modality → EMR worklist | modality pulls | DICOM C-FIND MWL (SCP in RIG) | RIG |
| Modality → archive | modality pushes | DICOM C-STORE (SCP in RIG) | RIG |
| RIG → PACS archive | push | DICOM C-STORE (SCU) and/or STOW-RS | RIG |
| Viewer → images | pull | QIDO-RS + WADO-RS (RIG proxies PACS) | RIG |
| HIS/EMR → RIS | push order | HL7 ORM^O01 over MLLP | RIG |
| RIS → EMR | result | HL7 ORU^R01 (text + encapsulated PDF) | RIG |
| EMR ↔ ADT feed | in | HL7 ADT^A08/A40 (patient/visit updates) | RIG |
| EMR internal API | both | HTTPS JSON `/api/Integration/Radiology/*` | EMR (new controllers) |
| SPA | pull | HTTPS JSON `/api/RadiologyStudies/*` | EMR (new controllers) |

---

## 5. Target architecture

### 5.1 System context

```mermaid
flowchart LR
  subgraph Clinical["Clinical users (browser)"]
    SPA["Angular 7 SPA<br/>radiology module + viewer"]
  end

  subgraph App["Existing EMR (IIS, net461) — unchanged core"]
    WEB["RadiologyController / DicomController<br/>(legacy, untouched)"]
    NEW["NEW: RadiologyStudiesController<br/>IntegrationRadiologyController"]
    DB[("DanpheEMR_OpenSource<br/>RAD_* + new RAD_INT_*")]
  end

  subgraph RIG["NEW: Radiology Integration Gateway (Windows Service, .NET 8)"]
    DIMSE["DICOM SCP/SCU<br/>C-STORE · MWL · C-FIND/MOVE"]
    DWEB["DICOMweb<br/>QIDO · WADO · STOW"]
    HL7["HL7 v2 MLLP<br/>ADT · ORM · ORU · MDM"]
    Q["Durable queue<br/>+ reconciliation"]
    IDX[("RAD_INT_* index<br/>(same SQL instance)")]
  end

  PACS[("External PACS")]
  RIS["External RIS"]
  MOD["Modalities<br/>CT · MR · US · CR"]
  LEG["Legacy ingest<br/>JSON DicomWrapperVM"]

  SPA -->|JSON| NEW
  SPA -->|"legacy JSON"| WEB
  NEW --> DB
  NEW -->|"signed viewer token"| SPA
  SPA -->|WADO-RS via token| DWEB
  MOD -->|C-STORE| DIMSE
  MOD -->|MWL C-FIND| DIMSE
  DIMSE --> Q -->|C-STORE / STOW| PACS
  DIMSE -->|register study| NEW
  NEW -->|outbound order| Q --> HL7 --> RIS
  RIS -->|ORU / ADT| HL7 --> NEW
  DWEB -->|QIDO/WADO| PACS
  LEG --> WEB
  Q --> IDX
```

### 5.2 Boundaries and responsibilities

| Component | Owns | Must not |
|---|---|---|
| **EMR web app (existing + new controllers)** | Orders, reports, billing, patient/visit identity, RBAC, audit of user actions, viewer token issue | Open DICOM/HL7 sockets; parse DICOM; hold pixel data for new studies |
| **Radiology Integration Gateway (new service)** | DICOM associations, transfer syntax negotiation, MLLP sessions, retries, queues, reconciliation, PACS/RIS credentials, message log | Decide clinical content or billing; bypass EMR validation |
| **PACS** | Pixel data, long-term archive, study lifecycle, its own viewer ACL | — |
| **RIS** | Reporting workflow **when it is the order owner**, coding, transcription | Write directly into EMR tables (only via the integration API) |
| **SQL Server** | Metadata, index, message log, workflow events | Store new pixel data as blobs |

### 5.3 Why a separate gateway instead of hosting inside IIS

1. IIS in-process hosting recycles app pools; a `C-STORE` association or MLLP session cannot survive a recycle, and Windows Service recovery is the appropriate supervisor.
2. DICOM/HL7 libraries (fo-dicom 5, NHapi/nHapi, `System.IO.Pipelines`) target modern .NET; keeping the gateway on .NET 8 avoids constraining the EMR's net461 build.
3. Network exposure: an inbound listener needs its own firewall rule, certificate and AE-title allowlist; granting those to the public web app would widen its attack surface.
4. It mirrors an existing, accepted pattern — the LIS analyser listener is already an out-of-process service the EMR calls over HTTP.

If the organisation cannot deploy a second service, the fallback is a **net461 console service** hosting fo-dicom 4.x + NHapi and reusing `DanpheEMR.DalLayer`; it is workable but loses library currency and forces duplicate EF6 plumbing. Decide in Phase 0.

---

## 6. Key workflows

### 6.1 Order → acquisition → archive (EMR owns the order)

1. Clinician orders an imaging item → `RAD_PatientImagingRequisition` created (existing `AddRequisitions`), billing item linked.
2. Integration hook publishes an `OrderCreated` event: `accession = RAD-{ImagingRequisitionId:D8}` (deterministic, idempotent, human-safe).
3. RIG exposes the order through MWL (`AccessionNumber`, `PatientID`, `ScheduledProcedureStepStartDate`, requested procedure description, modality from `ImagingTypeId`).
4. Modality queries MWL, performs the study, C-STOREs to RIG.
5. RIG validates (UID format, patient identity match on `PatientID` + accession), registers the study in the index, forwards to PACS (C-STORE or STOW-RS), and calls `POST /api/Integration/Radiology/studies`.
6. EMR marks the requisition `IsScanned=1` (existing column) and appends a workflow event; SignalR notifies the reporting worklist.
7. Radiologist opens the study in the viewer (WADO-RS), writes the report (`POST /api/Radiology/Report`, unchanged), signs it.
8. Signing triggers `ORU^R01` to the RIS/HIS if configured, `MDM^T02` when the report is distributed as a document, and the existing billing status update SP.

### 6.2 RIS owns the order (external RIS deployment)

`ORM^O01` in → RIG maps `ORC-2` (placer order) and `OBR-4` (universal service id) to an imaging item by `ProcedureCode` → EMR creates the requisition through the same integration API with `Source=RIS` → the rest of 6.1 follows, except reports come back from RIS as `ORU^R01` (text in `OBX-5`, or an encapsulated PDF in `OBX-5` with `OBX-2=ED`) and are stored as `RAD_PatientImagingReport` rows with `PerformerName` from `OBR-32/OBR-34`.

### 6.3 Study arrives without an order (walk-in / prior)

RIG registers the study with `AccessionNumber` empty or unknown → EMR creates a **pending-match** row in `RAD_INT_UnmatchedStudy` → the radiology desk links it to a patient/visit (or creates a retrospective requisition) in a new screen → the link is written to `RAD_INT_StudyLink` and the study becomes visible in the patient timeline. This replaces the current `IsMapped` flag workflow for new studies without changing the old one.

### 6.4 Report retrieval from PACS (prior studies)

Viewer "prior studies" tab → EMR asks RIG for QIDO-RS by `PatientID`/`PatientBirthDate` (scoped to the local identifier namespace) → results cached in the index with a TTL → user opens the study → WADO-RS fetch. No PACS credential ever reaches the browser.

### 6.5 Failure and reconciliation

Every inbound association/message is persisted **before** any downstream call (inbox), then processed with an outbox entry per destination. Failures retry with exponential backoff; poison messages land in `RAD_INT_DeadLetter` and surface in an operator screen with replay. A nightly reconciliation compares the PACS study list for the day (QIDO-RS or C-FIND) against `RAD_INT_Study` and reports gaps in both directions.

---

## 7. Data model and mappings

### 7.1 New tables (all additive; no existing table altered)

| Table | Purpose | Key columns |
|---|---|---|
| `RAD_INT_Study` | Local index of studies known to the enterprise | `StudyIndexId` PK, `StudyInstanceUID` (unique), `AccessionNumber`, `PatientId`, `PatientVisitId`, `ImagingRequisitionId` (nullable), `StudyDate`, `Modality`, `StudyDescription`, `SeriesCount`, `InstanceCount`, `StorageBackend` (`PACS`/`LOCAL`/`LEGACY_DB`), `PacsAeTitle`, `IsAvailable`, `LastSyncedOn` |
| `RAD_INT_StudyLink` | Study ↔ requisition/report linkage and provenance | `StudyLinkId`, `StudyIndexId`, `ImagingRequisitionId`, `ImagingReportId`, `LinkSource` (`MWL`/`ACCESSION`/`MANUAL`), `CreatedBy`, `CreatedOn` |
| `RAD_INT_UnmatchedStudy` | Studies with no order | `UnmatchedId`, `StudyInstanceUID`, `PatientIdRaw`, `PatientNameRaw`, `AccessionRaw`, `ReceivedOn`, `ResolvedStudyIndexId` |
| `RAD_INT_MessageLog` | Inbound/outbound HL7 + DICOM event log | `MessageLogId`, `Direction`, `Protocol`, `MessageType`, `ControlId`, `AccessionNumber`, `PayloadRef`, `Status`, `AttemptCount`, `FirstSeenOn`, `LastAttemptOn`, `ErrorText` |
| `RAD_INT_Outbox` | Durable outbound queue | `OutboxId`, `Destination`, `PayloadType`, `PayloadJson`, `IdempotencyKey` (unique), `NextAttemptOn`, `AttemptCount`, `State` |
| `RAD_INT_WorkflowEvent` | State transitions per requisition | `EventId`, `ImagingRequisitionId`, `FromState`, `ToState`, `Actor`, `ActorType` (`USER`/`SYSTEM`/`INTERFACE`), `OccurredOn`, `Detail` |
| `RAD_INT_ViewerToken` | Short-lived, study-scoped viewer access | `TokenId`, `UserId`, `StudyInstanceUID`, `IssuedOn`, `ExpiresOn`, `ConsumedOn`, `IssuerIp` |
| `RAD_INT_Endpoint` | PACS/RIS endpoint registry (AE titles, hosts, TLS, routes) | `EndpointId`, `Name`, `Kind` (`PACS`/`RIS`/`MODALITY`), `AeTitle`, `Host`, `Port`, `UseTls`, `IsActive`, `RoutingRule` |

All tables carry `CreatedBy/CreatedOn/ModifiedBy/ModifiedOn` to match house convention. DDL ships as idempotent scripts (see §11).

### 7.2 Field-level mappings

| Enterprise concept | EMR source | DICOM | HL7 v2.5.1 | FHIR R4 |
|---|---|---|---|---|
| Patient identifier | `PAT_Patient.PatientCode` | `PatientID` (0010,0020) + `IssuerOfPatientID` = hospital code | `PID-3` (with assigning authority) | `Patient.identifier` |
| Patient name | `PAT_Patient.FirstName/MiddleName/LastName` | `PatientName` (0010,0010) `Family^Given` | `PID-5` | `Patient.name` |
| Birth date / sex | `PAT_Patient.DateOfBirth`, `Gender` | `PatientBirthDate` (0010,0030), `PatientSex` (0010,0040) | `PID-7`, `PID-8` | `Patient.birthDate`, `gender` |
| Visit | `PatientVisitId` | `AdmissionID` (0038,0010) or `VisitComments` | `PV1-19` (visit number) | `Encounter.identifier` |
| Order / accession | `ImagingRequisitionId` → `RAD-{id:D8}` | `AccessionNumber` (0008,0050) | `ORC-2` / `OBR-2` (placer), `ORC-3`/`OBR-3` (filler) | `ServiceRequest.identifier` |
| Procedure | `RAD_MST_ImagingItem.ProcedureCode` | `RequestedProcedureCodeSequence` / `ProcedureCodeSequence` | `OBR-4` (code^text^system) | `ServiceRequest.code` |
| Study | `DCM_PatientStudy.StudyInstanceUID` | `StudyInstanceUID` (0020,000D) | `ORC-4`/`OBR-3` (filler order = study) | `ImagingStudy.identifier` |
| Report text | `RAD_PatientImagingReport.ReportText` | `TextSR`/encapsulated PDF (secondary capture only) | `OBX-5` (`OBX-2=TX` or `ED`) | `DiagnosticReport.conclusion`, `presentedForm` |
| Report status | `ImagingReportModel.OrderStatus` | — | `OBR-25` + `ORC-1` (`SC`/`CM`/`CA`) | `DiagnosticReport.status` |
| Reporter | `PerformerId/PerformerName` | `ReferringPhysicianName`/`PerformingPhysicianName` | `OBR-32`/`OBR-34` | `DiagnosticReport.performer` |
| Ordering doctor | `PrescriberId/Name` | `ReferringPhysicianName` (0008,0090) | `ORC-12`/`OBR-16` | `ServiceRequest.requester` |

**Identity rule:** the DICOM `PatientID` must be the hospital patient code with an explicit issuer; `DCM_PatientStudy.PatientId` is currently a `string` and unvalidated, which is the main duplicate-study risk. RIG normalises and rejects studies whose `(PatientID, Issuer)` do not resolve, routing them to `RAD_INT_UnmatchedStudy` rather than silently creating orphans.

### 7.3 Storage policy

- **New studies:** pixel data lives in the PACS only. `RAD_INT_Study.StorageBackend='PACS'`.
- **Legacy studies:** remain in `DCM_DicomFiles.FileBinaryData` and on disk; indexed with `StorageBackend='LEGACY_DB'` so both viewers can find them. Optional Phase 5 background job re-pushes legacy blobs into the PACS via C-STORE, then flips the backend flag (blobs kept, never deleted, for audit).
- Rationale: `varbinary(max)` blobs in the OLTP database are why current scans are slow to open and why the 190 MB `.bak` exists. Removing them for new data is the single largest performance win available, and it is additive.

---

## 8. API design

All new endpoints follow house conventions: `CommonController` base, `[Route("api/[controller]")]`, `DanpheHTTPResponse<T>` envelope (`Results`/`Status`/`ErrorMessage`), `InvokeHttp*` wrappers, FluentValidation for inputs, and registration in `DanpheServicesExtensions`.

### 8.1 EMR → SPA (session/JWT, existing auth model)

| Method | Route | Purpose |
|---|---|---|
| GET | `/api/RadiologyStudies?patientId=&from=&to=` | Index-backed study list (replaces per-request `DCM_*` scans for new studies) |
| GET | `/api/RadiologyStudies/{studyUid}/series` | Series/instance tree from the index (no PACS round-trip) |
| POST | `/api/RadiologyStudies/{studyUid}/viewer-token` | Issues a 5-minute, study-scoped, user-bound token (§9) |
| GET | `/api/RadiologyStudies/unmatched` | Pending-match worklist |
| PUT | `/api/RadiologyStudies/unmatched/{id}/link` | Link an orphan study to patient/visit/requisition |
| GET | `/api/RadiologyWorklist/state?requisitionId=` | Current workflow state + event history |
| GET | `/api/RadiologyIntegration/health` | Gateway connectivity/backlog summary for the admin screen |

### 8.2 RIG → EMR (service identity, no session)

| Method | Route | Purpose |
|---|---|---|
| POST | `/api/Integration/Radiology/orders` | Create requisition from `ORM^O01` (idempotent on `ORC-2`) |
| GET | `/api/Integration/Radiology/orders/{accession}` | Order snapshot for MWL/ORM correlation |
| POST | `/api/Integration/Radiology/studies` | Register a received study and link it (idempotent on `StudyInstanceUID`) |
| POST | `/api/Integration/Radiology/reports` | Accept an external report (`ORU^R01`) into `RAD_PatientImagingReport` |
| GET | `/api/Integration/Radiology/patients/{patientCode}` | Demographics for MWL/ADT correlation |
| POST | `/api/Integration/Radiology/adt` | Apply `ADT^A08/A40` patient updates |

Controller shape (illustrative, matching house style):

```csharp
[Route("api/Integration/Radiology")]
public class IntegrationRadiologyController : CommonController
{
    private readonly IRadiologyIntegrationService _svc;

    public IntegrationRadiologyController(IRadiologyIntegrationService svc,
                                          IOptions<MyConfiguration> config) : base(config)
    { _svc = svc; }

    [HttpPost]
    [Route("studies")]
    [ServiceIdentity("radiology-gateway")]   // new, additive filter (see §9)
    public IActionResult RegisterStudy([FromBody] StudyRegistration_DTO dto)
    {
        Func<object> func = () => _svc.RegisterStudy(new RadiologyDbContext(connString), dto);
        return InvokeHttpPostFunction(func);
    }
}
```

**Backward compatibility:** these are new routes only. `api/Radiology`, `api/RadiologyReport`, `api/Dicom` are untouched, so the existing SPA build and the legacy uploader keep working. The SPA gains new routes; existing components are not modified until Phase 3, and then only additively (a new tab, not a replaced screen).

### 8.3 Gateway endpoints (internal network only)

| Surface | Port | Exposure |
|---|---|---|
| DICOM SCP (C-STORE, MWL C-FIND) | 11112 (TLS) | Modality VLAN only, AE-title allowlist |
| DICOMweb (QIDO/WADO/STOW) | 8443 (HTTPS) | Viewer network only; bearer viewer token |
| HL7 MLLP | 2575 (TLS) | RIS/HIS host only, IP allowlist |
| Admin/health (`/health`, `/metrics`) | 8081 | Localhost/ops only |

---

## 9. Security, privacy and audit

### 9.1 Service identity (solves the session problem)

- New `IntegrationTokenConfig` (issuer/audience/key, **separate from the user JWT key**) in `MyConfiguration`; RIG obtains a client-credentials token; EMR validates it in a new `ServiceIdentityAttribute` (additive filter, not applied to existing controllers).
- Defence in depth: token + IP allowlist (loopback/VLAN) + `RateLimitFilter` (already available in the codebase) + request-size limits.
- No service credential is ever issued to a browser.

### 9.2 Viewer access

`POST /api/RadiologyStudies/{studyUid}/viewer-token` returns a JWT bound to `(UserId, StudyInstanceUID, exp=5min, jti)`, stored in `RAD_INT_ViewerToken`. The browser sends it to DICOMweb; RIG validates signature, expiry and study scope, then proxies QIDO/WADO **using its own PACS credentials**. Consequence: PHI-bearing PACS URLs and credentials never reach the client, and every image access is attributable. **Correction 2026-12-23:** single use was planned here, was implemented as a redemption method with no caller, and is therefore not a property of the running system; the method has been deleted and a viewer token is reusable until it expires (see 09-security-and-audit.md). Single use could not be wired as written either: one viewer page load makes four reads with the same token, plus one per image clicked.

### 9.3 Transport and storage

- TLS 1.2+ everywhere: HTTPS for APIs, DICOM TLS (PS3.15) for modalities/PACS, MLLP over TLS for HL7. Certificates per endpoint, stored in the Windows certificate store, referenced by thumbprint — not copied into JSON config.
- At rest: SQL TDE where licensed; PACS handles its own encryption. New tables contain **no pixel data**.
- Secrets: PACS/RIS credentials go into the existing `CORE_CFG_Parameters` `Radiology` group (house pattern) **or** DPAPI-protected config — not `appsettings.json`. The committed JWT key and Seq API key are pre-existing findings outside this scope; record them as security debt to fix in a separate, approved change.

### 9.4 Privacy rules

- Minimum necessary: DICOM QIDO responses are filtered to the columns the viewer needs (no `PatientAddress`, no free-text comments).
- Log redaction: Serilog destructuring policy drops `PatientName`, `PatientID`, `AccessionNumber` beyond a hashed correlation token. Message payloads in `RAD_INT_MessageLog` are stored encrypted or referenced by file with restricted ACL, because HL7 payloads contain full demographics.
- Break-glass: viewing a study outside the user's department requires a reason and writes an elevated audit event.
- Retention: index rows follow the medical-record retention rule; message log is pruned on a schedule (configurable, default 90 days) with only audit-relevant fields kept long-term.

### 9.5 Audit

| Event | Destination |
|---|---|
| Order created/changed, report drafted/signed/amended, study linked/unlinked | existing `DanpheAudit` via `AuditDbContext` + `AddAuditCustomField` |
| Study viewed / images exported / viewer token issued | `RAD_INT_WorkflowEvent` + audit file in ATNA-style (RFC 3881 fields: event, source, participant, object) |
| Interface message received/sent/failed | `RAD_INT_MessageLog` (operational) + audit for order/report-affecting messages |
| Permission/policy changes | existing RBAC audit |

New RBAC policies to add (rows in `RBAC_Policies`, mapping to roles): `radiology-order`, `radiology-report`, `radiology-view`, `radiology-admin`, `radiology-integration-admin`. Because `AuthorizationFilter` currently has no live usage, apply it **to the new controllers only** and schedule enforcement on legacy controllers as a separate, explicitly approved hardening task — that changes behaviour and would violate the "no modification" constraint if done here.

---

## 10. Reliability and error handling

| Concern | Design |
|---|---|
| Inbound durability | Persist to `RAD_INT_MessageLog` (inbox) before any processing; acknowledge DICOM/MLLP only after commit |
| Outbound durability | `RAD_INT_Outbox` + unique `IdempotencyKey` (`{StudyUID}:{SopUID}` or `{ControlId}`); at-least-once delivery with dedupe on the receiver |
| Retries | Exponential backoff (1 min → 1 h, cap 24 h), per-destination circuit breaker; no infinite retry on 4xx-equivalent rejections |
| Poison handling | `RAD_INT_DeadLetter` + operator screen with replay/discard and reason capture |
| Partial failures | Study registered but forward-to-PACS failed → study marked `IsAvailable=0`, visible to the radiology desk as "received, not archived", retried in background |
| Duplicate studies | UID uniqueness enforced in `RAD_INT_Study` and in the PACS push (query-before-store on `StudyInstanceUID`) |
| PACS outage | Modalities still send to RIG (it accepts and spools), EMR continues reporting existing studies; viewer shows "archive unavailable" with retry |
| RIS outage | Outbound `ORM` queues; inbound reporting continues |
| EMR outage | RIG keeps accepting and storing; registration calls retry; nothing is lost |
| Clock/timezone | Store UTC; DICOM `StudyDate/Time` in DA/TM local convention is normalised on ingest; Nepali (BS) dates are display-only, never used as keys |
| Data integrity | Foreign keys from `RAD_INT_*` to existing `RAD_*`/`PAT_*` are `NO ACTION` on delete; no cascades into clinical data |

---

## 11. Observability

| Signal | Implementation |
|---|---|
| Structured logs | Serilog (existing sinks) with `CorrelationId = AccessionNumber ?? StudyInstanceUID`, `Interface`, `Direction`, `PeerAeTitle`, `DurationMs`; PHI excluded by policy |
| Metrics | Counters/histograms per interface: messages in/out, failures, retry depth, queue age, WADO bytes/sec, per-modality volume; exposed by RIG `/metrics` |
| Tracing | Optional OpenTelemetry in RIG (W3C traceparent propagated to EMR calls) — additive, no EMR change |
| Health | RIG `/health` (PACS reachable, queue depth, DB reachable) and EMR `GET /api/RadiologyIntegration/health` for the admin screen |
| Alerts | Queue age > 10 min, dead-letter > 0, PACS unreachable > 5 min, HL7 NAK rate > 1%, study volume deviation > 3σ |
| Dashboards | Daily volume by modality, turnaround time (order → acquired → signed), unmatched studies, failed forwards |

Note: the current codebase's habit of swallowing integration errors (LIS) and the commented-out Serilog SQL sink mean observability has to be built deliberately, not inherited.

---

## 12. Testing strategy

| Level | Scope | Tooling |
|---|---|---|
| Unit | Mapping (DICOM↔EMR, HL7↔EMR), accession generation, state machine, idempotency keys | xUnit in the RIG solution; a new `DanpheEMR.Tests` (net461, xUnit) for new EMR services only |
| Integration | C-STORE in/out, MWL C-FIND, QIDO/WADO/STOW round-trip, ORU/ORM parse and emit | Orthanc or dcm4chee as test PACS; `storescu`/`storescp`/`findscu` from dcm4che as modality simulators; Mirth or an MLLP simulator for HL7 |
| Contract | Golden HL7 messages (ADT/ORM/ORU per vendor), DICOM conformance statements per device | Stored fixtures + schema validation |
| API | New EMR endpoints, auth (service token, viewer token), error envelopes | Postman/newman or `WebApplicationFactory` on the new controllers |
| Security | Token scope/expiry, IP allowlist, TLS handshake, PHI redaction assertions, audit completeness | OWASP ZAP baseline; log-grep assertions |
| Performance | 500 MB multi-series CT STOW, 20 concurrent viewers, 100k-study index queries | k6/Locust for HTTP; `storescu` loop for DICOM |
| Clinical acceptance | Phantom studies, label/annotation fidelity in both viewers, report/sign/distribute loop, downtime drills | Radiologist-supervised UAT scripts |

Regression rule: before Phase 3 touches the SPA, capture baseline screenshots and a legacy-viewer smoke test, and re-run them after every change; the legacy ingest endpoint gets an automated replay test so its contract cannot drift.

---

## 13. Migration and backward compatibility

**Hard rules**
1. No `ALTER`/`DROP` on existing tables or columns; new tables and nullable columns only (and prefer new tables).
2. No route removal or contract change on `api/Radiology*`, `api/Dicom*`.
3. Every new code path is behind a flag, default **off**, read through the existing mechanisms (`CORE_CFG_Parameters` group `Radiology`, `MyConfiguration`).
4. The legacy JSON ingest stays permanently available (modalities that cannot do DICOM will keep using it).

**Schema delivery.** The repo has no incremental DDL convention (only a full `.bak` and a destructive cleanup script). Introduce `Database/Incremental/RAD_INT_001_tables.sql`, `..._002_indexes.sql`, etc., each idempotent (`IF NOT EXISTS`), with a `RAD_INT_SchemaVersion` row recorded on apply. This is a new, additive convention the team can adopt without touching existing scripts.

**Backfill.** After Phase 2: index every `DCM_PatientStudy` row into `RAD_INT_Study` with `StorageBackend='LEGACY_DB'` (batched job, idempotent by UID). Optionally re-push legacy blobs to the PACS in Phase 5 and flip the backend flag, keeping blobs readable for audit.

**Coexistence of viewers.** New viewer is a new route; legacy `view-report` keeps its `dicom-study-list` and `PACSServerConfiguration` hyperlink. A study is viewable in exactly one of the two based on `StorageBackend`, so no user sees a broken viewer.

---

## 14. Deployment and operations

| Item | Plan |
|---|---|
| EMR | No change to hosting. New controllers/DB tables deploy with the normal IIS xcopy/publish; app-pool recycle is safe because nothing long-lived is added to IIS |
| RIG | Windows Service (`DanpheRadiologyGateway`), .NET 8 self-contained, NSSM or native `sc create` with recovery actions; runs under a dedicated low-privilege service account with SQL `db_datareader/db_datawriter` on the index tables only |
| Network | New firewall rules: 11112/TLS (modality VLAN), 8443/TLS (viewer VLAN), 2575/TLS (RIS host), outbound to PACS/RIS ports; documented AE-title ↔ IP matrix |
| Certificates | Per-endpoint certs in LocalMachine\My; rotation procedure documented; DICOM TLS client cert for PACS if required |
| Config | RIG `appsettings.json` for endpoints/timeouts + Windows certificate thumbprints; secrets via DPAPI or the `Radiology` parameter group |
| CI | Extend the pipeline with a real server build (`msbuild` on the solution) and a RIG `dotnet publish`; add test stages. The existing pipeline builds only Angular and contains a non-terminating `ng build --watch` — fixing it is a prerequisite, not part of the radiology feature |
| Rollback | Flags off + stop the RIG service returns the system to today's behaviour; DB changes are additive so no down-migration is needed; keep the previous RIG build for one release |
| Runbook | Start/stop, AE-title changes, cert rotation, dead-letter replay, reconciliation run, PACS cutover, downtime drill |

---

## 15. Risks, assumptions, dependencies

### 15.1 Risks

| # | Risk | Impact | Mitigation |
|---|---|---|---|
| R1 | PACS conformance gaps (no STOW-RS, no C-FIND, proprietary compression) | Blocks retrieval/forwarding | Conformance statement review in Phase 0; DIMSE path as primary, DICOMweb secondary |
| R2 | Patient identity mismatch (`PatientId` string, no MPI) | Orphan/duplicate studies, wrong-patient risk | Accession + issuer-based matching, unmatched queue, mandatory reconciliation report |
| R3 | Network/security approval lead time | Schedule slip | Start firewall/cert requests in Phase 0 |
| R4 | Existing code has no tests and a 3,900-line controller | Regression risk when adding hooks | Additive endpoints only; no refactor inside the legacy controller until Phase 6 |
| R5 | No versioned schema mechanism | Drift between environments | New idempotent incremental scripts + version row; verify against restored `.bak` |
| R6 | PHI leakage via logs/message log | Privacy breach | Redaction policy, encrypted payload storage, access review |
| R7 | Session-based auth assumed by reuse | Integration endpoints unusable externally | Service-identity filter, no session dependency |
| R8 | Storage growth (PACS + index) | Cost/performance | No new blobs in SQL; index pruning policy; PACS retention owned by PACS |
| R9 | Single-server deployment (IIS + service + SQL) | Availability | Service recovery actions, queue durability, documented single-point risk |
| R10 | Vendor HL7 variance (v2.3.1, Z-segments) | Mapping churn | Version-specific parsers, golden-message fixtures, Z-segment passthrough |
| R11 | Viewer licensing (OHIF/cornerstone3D or commercial) | Cost/legal | Decide in Phase 0; Cornerstone stays as fallback |

### 15.2 Assumptions

- One SQL Server instance hosts EMR, Admin and PACS databases (verified in this environment); the gateway can reach it.
- The PACS supports at least C-STORE (SCU/SCP) and one query mechanism (C-FIND or QIDO-RS).
- A second Windows service can be deployed on the application server or a dedicated host.
- Hospital identifier = `PAT_Patient.PatientCode`, stable and unique per patient.
- `ImagingRequisitionId` is monotonic per deployment, so `RAD-{id:D8}` accessions stay unique.
- HL7 v2.5.1 unless the RIS mandates otherwise.

### 15.3 Dependencies

| Dependency | Owner | Needed by |
|---|---|---|
| PACS vendor conformance statement + test AE titles | Radiology vendor | Phase 0 exit |
| RIS interface specification (message types, trigger events) | RIS vendor | Phase 0 exit |
| Firewall/VLAN changes, certificates | IT/network | Phase 1 |
| AE title and IP matrix from each modality vendor | Biomedical engineering | Phase 2 |
| Clinical sign-off on report templates, critical-result policy | Radiology head | Phase 4 |
| Privacy/legal review of audit and retention | Compliance | Phase 1 |

---

## 16. Phased implementation plan

Effort ranges are indicative (1 developer ≈ 1 week); they exclude vendor lead time.

| Phase | Content | Exit criteria | Indicative |
|---|---|---|---|
| **0 — Discovery & decisions** | Confirm order ownership, PACS/RIS conformance, viewer choice, storage policy; capture AE-title/IP matrix; baseline legacy viewer and ingest with tests | Signed decisions on §17; conformance statements reviewed; firewall/cert requests raised | 1–2 wk |
| **1 — Foundations** | New tables + incremental scripts; `IntegrationTokenConfig` + `ServiceIdentityAttribute`; `IRadiologyIntegrationService` skeleton; RIG service shell with health/metrics; audit + log redaction | RIG starts as a service, authenticates, writes/reads index; no behaviour change with flags off | 2–3 wk |
| **2 — DICOM in/out** | C-STORE SCP, forward to PACS (C-STORE/STOW), STOW-RS inbound, study registration API, `RAD_INT_Study` index, unmatched queue, retry/outbox, reconciliation job | A modality sends a study end-to-end into PACS and the EMR index; failure injection recovers without loss | 3–4 wk |
| **3 — Viewer & worklists** | QIDO/WADO through RIG, viewer tokens, new study list/tabs in SPA, legacy coexistence, priors lookup | Radiologist reads a new study in the modern viewer; legacy studies still open in the old one | 3 wk |
| **4 — HL7** | MLLP listener/sender, ADT^A08/A40, ORU^R01 (text + PDF), message log, dead letter, operator screen | ADT updates propagate; external report lands as a signed report row; NAKs are diagnosable and replayable | 3–4 wk |
| **5 — RIS + MWL** | ORM^O01 both directions, accession correlation, MWL C-FIND SCP, order/report ownership switch, legacy blob re-push to PACS | Orders flow per chosen ownership; technologist sees the worklist on the modality; legacy studies archived to PACS | 3–4 wk |
| **6 — Workflow optimization** | State machine + SLA timers + worklists + critical-result notification + turnaround dashboards + optional FHIR read API | Turnaround measured and reported; critical results acknowledged; FHIR endpoints serve ImagingStudy/DiagnosticReport | 4–5 wk |

Sequencing rationale: each phase is independently shippable and reversible; Phase 2 delivers the largest clinical value (images actually archived in PACS) before any UI change, so the viewer work in Phase 3 builds on real data.

**What is explicitly *not* proposed:** rewriting `RadiologyController`, migrating to .NET 8 for the web app, replacing EF6, changing existing report/billing screens, or deleting the legacy ingest. Those are separate programmes with their own risk profiles.

---

## 17. Decisions and their status

**Status: all 8 signed** — the authoritative record, with approvers and dates, is
`12-decision-log.md` §1.1. D2 was the last, settled 2026-12-20. This list is kept as the decision statement; if it
disagrees with the log, the log wins and this section is the defect.

1. **Order ownership** — **signed: EMR-owned until a RIS is procured** (radiology head, 2026-12-20).
   Accession stays `RAD-{ImagingRequisitionId:D8}`; Phase 5 builds no external order intake.
2. **PACS product and services** — **signed: dcm4chee Arc 5.29.2**, DICOMweb (STOW-RS, QIDO-RS,
   WADO-RS, UPS-RS) **and** DIMSE, on-premise (IT lead, 2026-12-20). Consequence: outbound *may* use
   STOW-RS, but C-STORE stays the floor and the default so the transport can be a configuration change
   rather than a rewrite; Phase 3 can proxy DICOMweb directly instead of shimming it. The installed
   host, port, AE title and TLS profile are deployment facts, still unknown — run `--probe-pacs`
   against the real instance and attach the report.
3. **Viewer** — **signed: keep Cornerstone 2.2.8 for legacy studies, add a separate DICOMweb route for
   new studies** (radiology head, 2026-12-20). No component is replaced.
4. **Pixel storage for new studies** — **signed: PACS-only confirmed, `DCM_DicomFiles` frozen** (IT lead,
   2026-12-20). Confirms DT-3.
5. **Gateway runtime** — **signed: .NET 8 Windows Service confirmed** (IT lead, 2026-12-20). Confirms DT-1
   and the `Code/RadiologyGateway` topology.
6. **Patient identity** — **signed: `PatientCode` authoritative against a written stability statement
   on file; studies match by default** (administration, 2026-12-20). The statement itself must be added
   to the repository before Phase 2 go-live; without it this decision reverts to unmatched-by-default.
7. **De-identification/export** — **signed: not in scope now**, trigger is the first teaching or research
   request (compliance, dated 2026-12-30).
8. **Security hardening of legacy controllers** — **signed: approved as a separate change**, scheduled
   after Phase 2 has coverage (IT security, dated 2026-12-21). `[AuthorizationFilter]` is not added by
   this programme; the current exposure remains recorded and open.

---

## 18. Repository topology and scaffolding

Decided before the first commit, because branch and project layout are expensive to change later and
cheap to settle now.

### 18.1 Starting point

This checkout is **already a fork**. The only remote is `origin`
(`github.com/dawitmuluneh25-dev/hospital-management-system-emr-opensource`), branch `master`, tracking
`origin/master`; no `upstream` remote is configured, and history carries merges from upstream
contributors (e.g. PR #97 from `bikesh-2806/…`). "Fork it again" is therefore not a live option; the
real choice is *one repository or two*.

### 18.2 Decision

**One repository: this fork. Two solutions, three builds, two deployables.**

| Solution / build | Target | Produces | Deployed by |
|---|---|---|---|
| `Code/Solutions/DanpheEMR.sln` | net461, MSBuild | IIS web app | xcopy/publish to IIS |
| `Code/RadiologyGateway/DanpheRadiologyGateway.sln` | net8.0, `dotnet publish` | Windows Service | `sc create`/NSSM on the app server |
| `wwwroot/DanpheApp` (inside the web app) | node 10 / Angular 7 | SPA assets | part of the IIS publish |

Separate **deployment** is required; separate **repositories** are not, and would cost more than they
save:

| Option | Verdict |
|---|---|
| Build in this fork (chosen) | One source of truth for the RIG↔EMR contract; one PR can change both sides; one place for `AGENTS.md` and `.agents/skills` |
| Second fork of the EMR | Adds a hop, duplicates upstream-tracking, still needs the same additive edits. Only justified if the EMR-side work is to be offered upstream separately (§18.7) |
| Separate repo for the RIG only | Defensible later (§18.7), but now it forces a versioned package or copy-paste drift for the shared DTOs, and the plan's one-developer, one-server context does not need independent release management |

Repository separation does not protect the legacy system. Deployment and flags do (§13): legacy routes,
`DCM_*` blobs and the Cornerstone viewer stay in place regardless of where the new files live.

### 18.3 Layout

```
Code/
  Solutions/DanpheEMR.sln                    # existing; +1 Project entry (append only)
  RadiologyGateway/                          # NEW solution, independent of DanpheEMR.sln
    DanpheRadiologyGateway.sln
    global.json                              # pin SDK 8 here; Code/Solutions/global.json does not apply
    src/Danphe.RadiologyGateway/             # Windows Service host, /health, /metrics
    src/Danphe.Radiology.Dicom/              # C-STORE SCP/SCU, MWL C-FIND
    src/Danphe.Radiology.Hl7/                # MLLP + v2.5.1 parse/emit
    tests/                                   # xUnit
  Components/
    DanpheEMR.RadiologyIntegration/          # NEW net461 SDK-style class library
    DanpheEMR.Contracts/                     # NEW netstandard2.0; DTOs shared by EMR and RIG
  Websites/DanpheEMR/
    Controllers/RadiologyIntegration/        # auto-included, no csproj edit
    Services/RadiologyIntegration/           # auto-included
    wwwroot/DanpheApp/src/app/radiology/     # new routes/components only
Database/Incremental/RAD_INT_00*.sql
Docs/Radiology-Integration-Implementation-Plan.md
```

### 18.4 Why the integration domain is its own project

The two project styles in this solution differ in a way that decides the layout:

| Project | Style | `<Compile Include>` entries |
|---|---|---|
| `DanpheEMR.csproj` | SDK-style (`Microsoft.NET.Sdk.Web`) | **0** — files are globbed |
| `DanpheEMR.DalLayer.csproj` | legacy | **50** — every file listed by hand |
| `DanpheEMR.ServerModel.csproj` | legacy | **670** — every file listed by hand |

Putting eight entities and a DbContext into the legacy projects means ~10 hand-edited lines inside a
670-entry list: a permanent merge-conflict surface against upstream, for no benefit. A new **SDK-style
`net461` class library** gets implicit globbing, so those files cost **zero** csproj edits forever, and
it gives reviewers a hard boundary — everything integration lives in one new project, and no legacy file
needs to be read to review it. `DanpheEMR.csproj` already references components by
`<ProjectReference>` (`DanpheEMR.csproj:256-261`), so wiring it in mirrors `DanpheEMR.AccTransfer`.

### 18.5 Footprint on existing files

Four lines, all append-only:

1. `Code/Solutions/DanpheEMR.sln` — one `Project(...)` entry (the file currently declares 10).
2. `Code/Websites/DanpheEMR/DanpheEMR.csproj` — one `<ProjectReference>`.
3. `DependencyInjection/DanpheServicesExtensions.cs` — one service registration.
4. `Utilities/MyConfiguration.cs` — one `IntegrationTokenConfig` property.

Plus one new CI stage for the RIG (`dotnet build`, `dotnet test`, `dotnet publish`). The existing
pipeline's Angular-only build and its non-terminating `ng build --watch` remain a separate
prerequisite fix, not part of this feature (§14).

### 18.6 Branching, tags and commit hygiene

- Phase branches off `master` (`radiology/p1-foundations`, `p2-dicom`, …), merged per phase behind
  flags, tagged `radiology-p1`…`p6`. `master` stays deployable at every point.
- No long-lived `radiology` branch: six phases of divergence against a 3,900-line legacy controller and
  a shared `Startup.cs` is the actual cost driver, not the number of repositories.
- `Code/Solutions/global.json` pins SDK `8.0.302` for that subtree only, so `Code/RadiologyGateway/`
  needs its own pin; do not move the RIG under `Code/Solutions` to inherit it.
- The root `.gitignore` covers `bin`, `obj`, `packages`, `node_modules/`; the Angular build output is
  already ignored by the nested `wwwroot/DanpheApp/.gitignore` (`/dist`), so that was never a gap.
  The real gap was `*.bak`: `Database/2. EMR-Db/DanpheInternationalDB/Dev_DanpheEMR_INT1.bak` is
  189.62 MB (198,835,712 bytes) and was untracked and unignored; its `.zip` sibling is 30.89 MB
  (32,394,672 bytes) and **is tracked**. `*.bak` is now ignored at the root.
- Do **not** add a bare `dist` rule. 23 tracked paths live under vendored `…/dist/` folders
  (`wwwroot/assets/global/plugins/jstree`, `wwwroot/themes/theme-default/assets/lib/bootstrap`,
  `…/dropzone`); a broad rule would silently drop new files in them from future commits.

### 18.7 Revisit triggers

Extract the RIG into its own repository only if one of these becomes true:

- it must be released to multiple hospitals on an independent cadence;
- an external contractor needs RIG access but not EMR source (access control, not architecture);
- the EMR-side changes are to be contributed upstream, in which case the RIG stays behind.

Until then, one repository with two solutions is the cheapest correct shape.

---

## Appendix A — Evidence index

| Claim | Where verified |
|---|---|
| net461, ASP.NET Core 2.x, EF 6.2.0 | `DanpheEMR.csproj`, `DanpheEMR.DalLayer.csproj`, `packages/Audit.EntityFramework.14.0.2` |
| Session gate in middleware | `Middlewares/ExceptionMiddleware.cs:38-74` |
| `AuthorizationFilter` unused (only commented sample) | `Filters/AuthorizationFilter.cs:42-151`, `BillingController.cs:1538` |
| RBAC tables/policies | `DanpheEMR.Security/RbacDbContext.cs:16-45`, `Services/Authorization/RolePolicyService.cs:29-58` |
| Audit configuration | `Startup.cs:51-70,166-178` |
| No CORS | no `AddCors`/`UseCors` under `Code/Websites/DanpheEMR` |
| Radiology tables and 1:1 report link | `DanpheEMR.DalLayer/RadiologyDbContext.cs:43-98` |
| DICOM tables and blob storage | `DanpheEMR.DalLayer/DicomDbContext.cs:19-27`, `Controllers/DicomViewer/DicomController.cs:38-50,233-353` |
| Legacy ingest contract | `ServerModel/DICOMModels/DicomWrapperVM.cs` |
| Cornerstone 2.x viewer | `wwwroot/DanpheApp/package.json:37-43`, `shared/danphe-dicom-viewer/**` |
| No HL7 / DICOM lib / DICOMweb | greps over `Code/Components`, `Controllers`, `Services` (no matches) |
| No hosted background work | no Hangfire/Quartz/`IHostedService` matches in `Code/` |
| LIS out-of-process precedent | `Services/LIS/LISService.cs:35,63-77,541-550` |
| DB-config integration pattern | `Services/SSF/SSFService.cs:479-488`, `Services/Insurance/InsuranceService.cs:86-95`, `BillingBL.cs:203-207` |
| IIS hosting | `Code/Websites/DanpheEMR/web.config` |
| No EF migrations / schema from `.bak` | `Database/**` listing; no `Migrations` folder |
| CI builds Angular only | `bitbucket-pipelines.yml` |
| Repo is a fork, single `origin`, no `upstream` | `git remote -v`; `git rev-parse --abbrev-ref HEAD` → `master` |
| Mixed csproj styles (0 / 50 / 670 compile items) | `DanpheEMR.csproj`, `DanpheEMR.DalLayer.csproj`, `DanpheEMR.ServerModel.csproj` |
| Component references are `<ProjectReference>` | `DanpheEMR.csproj:256-261` |
| Solution declares 10 projects | `Code/Solutions/DanpheEMR.sln` |
| SDK pinned 8.0.302 in one subtree only | `Code/Solutions/global.json` |
| Root `.gitignore` lacked `*.bak` (189.62 MB untracked backup, now ignored); Angular `dist` already ignored by nested file; 23 tracked vendor `dist/` paths | `.gitignore`; `git check-ignore -v`; `wwwroot/DanpheApp/.gitignore`; `git ls-files \| grep dist/` |

While preparing this plan, no application code, route, table or screen was created or modified, and no
existing functionality was altered. Repository-level agent tooling added afterwards (`.agents/skills/`,
`AGENTS.md`, `tools/sync-agent-skill.ps1`) is separate and documented in `AGENTS.md`.
