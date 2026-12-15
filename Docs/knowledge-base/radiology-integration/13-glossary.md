# Glossary

Terms as they are used in this project — deliberately narrow definitions, because the same word often
means something different in vendor documentation.

## Systems

| Term | Meaning here |
|---|---|
| **EMR** | The existing Danphe web application (net461, IIS). System of record for orders, reports, patients and billing |
| **PACS** | Picture Archiving and Communication System. System of record for pixel data and its retention |
| **RIS** | Radiology Information System. May own order authoring and/or reporting, per decision D1 |
| **RIG** | Radiology Integration Gateway — the new out-of-process .NET 8 Windows Service that owns all DICOM/HL7 traffic and the retries |
| **Modality** | The imaging device (CT, MR, CR, US) that produces studies |
| **HIS** | Hospital Information System; here, the ADT/order source when it is not the EMR |
| **Viewer** | The browser application that renders images. Currently Cornerstone 2.2.8 reading from the EMR; target state reads DICOMweb through the RIG |
| **Legacy ingest** | `POST /api/Dicom` with a JSON `DicomWrapperVM` payload, written by an external listener. Kept permanently |
| **Legacy viewer** | The existing Cornerstone `wadouri` component reading `/api/Dicom/byDicomFileId` |

## DICOM

| Term | Meaning here |
|---|---|
| **DIMSE** | The classic DICOM message protocol over a TCP association (C-STORE, C-FIND, C-MOVE) |
| **C-STORE** | Send/receive a DICOM object. As an SCP on the RIG, it is how a modality delivers a study |
| **C-FIND** | Query. As an SCP on the RIG, it answers modality worklist (MWL) queries |
| **C-MOVE / C-GET** | Retrieve objects from another node. Used only when the PACS has no DICOMweb |
| **MWL** | Modality Worklist — the scheduled-procedure list a modality pulls so the technologist does not retype patient data |
| **MPPS** | Modality Performed Procedure Step — what was actually acquired, reported back by the modality |
| **DICOMweb** | The RESTful binding of DICOM (PS3.18): QIDO-RS (query), WADO-RS (retrieve), STOW-RS (store). UPS-RS is out of scope unless a later phase needs it |
| **AE title** | The 16-character application-entity name that identifies a DICOM node. Every modality, PACS and the RIG need one, and they are registered in `RAD_INT_Endpoint` |
| **Transfer syntax** | The encoding of a dataset (Explicit VR Little Endian baseline, plus negotiated compressed syntaxes). The RIG forwards datasets without decoding pixels |
| **Storage commitment** | The PACS's confirmation that it has taken durable custody of an object. Used when offered; its absence is a recorded risk |
| **Presentation context** | The proposed pairing of an abstract syntax (service) and transfer syntax during association negotiation |
| **DICOM TLS (PS3.15)** | Encrypted DICOM transport; required for modality and PACS links outside the host |
| **Conformance statement** | The vendor document that says exactly which services, roles, transfer syntaxes and attributes a PACS or modality supports. Phase 0 evidence |

## HL7 v2

| Term | Meaning here |
|---|---|
| **MLLP** | Minimal Lower Layer Protocol: `<VT>` message `<FS><CR>` framing used to move HL7 v2 messages over TCP |
| **ADT** | Admit/Discharge/Transfer message family. `A08` updates, `A40` merges patient identifiers |
| **ORM** | Order message (`O01`) — how an order reaches the RIS |
| **ORU** | Observation-result message (`R01`) — how a report comes back, as text or an encapsulated document |
| **MDM** | Medical Document Management (`T02`) — document notification, an alternative to ORU for report delivery |
| **MSH** | Message header segment: encoding characters, sending/receiving facilities, message type, control ID, version |
| **ACK / NAK** | Acknowledgement. `AA` accept, `AE` application error, `AR` reject. NAK carries `ERR` with segment/field detail |
| **Control ID (`MSH-10`)** | The message's identity. Used as the idempotency key: a repeated control ID is ACKed and not reprocessed |
| **Z-segment** | Vendor-defined segment (`Z*`). Preserved verbatim, never parsed as standard data |

## FHIR and IHE

| Term | Meaning here |
|---|---|
| **FHIR R4** | The RESTful clinical data standard. In this project it is a **read-only** interop surface in a late phase (`ImagingStudy`, `DiagnosticReport`, `ServiceRequest`, `Observation`, `Patient`, `Practitioner`, `DocumentReference`) |
| **IHE Radiology — SWF.b** | Scheduled Workflow. The actor model used to justify MWL + MPPS + storage commitment |
| **IHE RWF / IRA / XDS-I.b** | Reporting workflow, imaging record access, and cross-enterprise document sharing for imaging. Used as vocabulary, not as a certification target |
| **ATNA / RFC 3881** | The audit record model (event, source, participant, object) used for study-access auditing |
| **PS3.15 Annex E** | DICOM de-identification profile. Applies only to teaching/research export, never to the ingest path |

## Project-specific

| Term | Meaning here |
|---|---|
| **Accession** | The order's join key. Generated as `RAD-{ImagingRequisitionId:D8}` when the EMR owns numbering; otherwise stored verbatim from the RIS. Never re-derived after go-live |
| **Study index** | `RAD_INT_Study` — one row per `StudyInstanceUID` known to the enterprise, with `StorageBackend` saying where its pixels live |
| **`StorageBackend`** | `PACS` (new studies), `LOCAL` (in RIG staging, awaiting PACS confirmation), `LEGACY_DB` (pre-existing SQL blobs). A study is viewable in exactly one viewer, decided by this value |
| **Unmatched study** | A received study whose patient or order cannot be resolved. Preserved, queued in `RAD_INT_UnmatchedStudy`, never attached to a guessed patient |
| **Services identity / integration token** | The credential the RIG uses to call the EMR, separate from the user JWT. Enforced by `ServiceIdentityAttribute` |
| **Viewer token** | A 5-minute JWT bound to `(UserId, StudyInstanceUID, jti)`, minted by the EMR and validated by the RIG, so PACS credentials and URLs never reach the browser |
| **Inbox / outbox** | `RAD_INT_MessageLog` (persist-before-ack) and `RAD_INT_Outbox` (durable outbound queue with unique `IdempotencyKey`) |
| **Dead letter** | `RAD_INT_DeadLetter` — poison messages with a reason, replayable or discardable by an operator |
| **Break-glass** | Viewing a study outside the user's department, requiring a recorded reason and an elevated audit event |
| **Flag-off default** | Every new path is disabled until a `CORE_CFG_Parameters` value in the `Radiology` group enables it |
