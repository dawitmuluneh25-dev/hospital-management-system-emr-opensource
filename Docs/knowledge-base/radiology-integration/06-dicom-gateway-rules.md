# DICOM gateway — conformance and behaviour

Scope: the RIG as DICOM SCP/SCU and DICOMweb proxy. Standards: DICOM PS3.3 (IODs), PS3.4
(services), PS3.7/3.8 (DIMSE, network), PS3.15 (security), DICOMweb PS3.18.

## Two paths, one archive

The PACS decides which path is primary — this is decision D2 in plan §17. Build both, enable per
endpoint in `RAD_INT_Endpoint`:

| Path | When | Direction |
|---|---|---|
| DIMSE C-STORE / C-FIND / C-MOVE | PACS lacks DICOMweb, or modality sends DIMSE | modality → RIG → PACS |
| DICOMweb STOW-RS / QIDO-RS / WADO-RS | PACS exposes it, or viewer needs HTTP | RIG → PACS; viewer → RIG |

Never assume one implies the other. A PACS can accept C-STORE and still have no STOW-RS.

## AE titles and associations

- Register every AE title in `RAD_INT_Endpoint` (`Kind='PACS'|'RIS'|'MODALITY'`, `AeTitle`, `Host`,
  `Port`, `UseTls`, `IsActive`, `RoutingRule`). An unregistered calling AE title is rejected at
  association, before any data is read.
- Requested presentation contexts: **Explicit VR Little Endian (1.2.840.10008.1.2.1)** as the
  baseline, plus the compressed syntaxes the PACS conformance statement actually lists. Do not
  advertise a syntax the RIG cannot decapsulate.
- `ImplementationClassUID` and `ImplementationVersionName` must be RIG-specific — never reuse the
  PACS vendor's identifiers.
- Maximum PDU size 16384 unless the PACS statement says otherwise; one association per study
  transfer, released cleanly, with a timeout on every wait state.
- Association rejection (transient vs permanent), timeout and abort are three different outcomes
  with three different retry policies. Do not collapse them into "failed".

## C-STORE SCP (modality → RIG)

Order of operations, and the ACK must follow it:

1. Accept the association, negotiate contexts.
2. Parse the dataset far enough to read the identity keys (see below).
3. **Commit** the object — inbox row plus a reference to the stored bytes (staging area or the
   PACS forward queue). Only now is the object durable.
4. Return a C-STORE response with `Success` (0000).
5. Asynchronously: register the study in the EMR index, forward to the PACS, mark availability.

If step 3 fails, return a failure status (`A700` out of resources, `0110` processing failure) so the
modality retries. Never return `Success` for an object that exists only in memory.

Identity keys read at ingest: `StudyInstanceUID` (0020,000D), `SeriesInstanceUID` (0020,000E),
`SOPInstanceUID` (0008,0018), `AccessionNumber` (0008,0050), `PatientID` (0010,0020) with
`IssuerOfPatientID`, `PatientName` (0010,0010), `StudyDate` (0008,0020), `StudyTime` (0008,0030),
`Modality` (0008,0060), `AdmissionID` (0038,0010), `ReferringPhysicianName` (0008,0090).

Rules:

- Idempotent on `SOPInstanceUID`: a re-sent instance updates nothing and still returns `Success`.
- A study whose `(PatientID, Issuer)` does not resolve to a `PAT_Patient` row goes to
  `RAD_INT_UnmatchedStudy` with the raw values. It is **not** rejected (the images are clinically
  real) and it is **not** attached to a guessed patient.
- `AccessionNumber` mismatch with an existing study of the same UID is a data-quality event:
  keep the first accession, log the conflict, do not overwrite.

## MWL C-FIND SCP (modality pulls worklist)

- Query keys the modality may send: `PatientID`, `AccessionNumber`, `ScheduledProcedureStepStartDate`,
  `Modality`, `ScheduledStationAETitle`.
- Response item carries `AccessionNumber` (0008,0050), `RequestedProcedureID` (0040,1001),
  `ScheduledProcedureStepStartDate` (0040,0002), `ScheduledStationAETitle` (0040,0001),
  `Modality` (0008,0060), `StudyInstanceUID` (0020,000D) when already known, and the patient keys.
- Only requisitions in a scheduled state are returned; cancelled orders must disappear from the
  worklist immediately, and that is a hard clinical-safety requirement.
- MWL is read-only against the EMR. Requisitions are never created or changed by a worklist query.

## Forward to PACS (RIG → PACS)

- Query-before-store on `StudyInstanceUID` when the PACS offers any query service; store only what
  is missing. On a PACS with no query, rely on the local index plus duplicate-tolerant C-STORE.
- A partial forward leaves the study `IsAvailable=0` — visible to the radiology desk as
  "received, not archived" — and the outbox retries the missing instances only.
- Storage commitment (PS3.4 N-ACTION) is used when the PACS offers it; its absence is a documented
  risk, not a blocker.
- Never delete the local inbox object until the PACS confirms, and never mark a study archived on
  the strength of a queued request.

## DICOMweb through the RIG

The browser talks only to the RIG, never to the PACS.

| Service | Route shape | Notes |
|---|---|---|
| QIDO-RS | `GET /studies?PatientID=…`, `GET /studies/{uid}/series`, `/{uid}/series/{s}/instances` | Return only the attributes the viewer uses. No addresses, no free-text comments. |
| WADO-RS | `GET /studies/{uid}/series/{s}/instances/{i}` and `/frames/{f}` | Stream; never buffer a whole study in memory. Support `multipart/related; type="application/dicom"`. |
| STOW-RS | `POST /studies` | `multipart/related` request body; respond `200` with `ReferencedSOPSequence` + `FailedSOPSequence`. Partial success is a normal outcome and must be reported per instance. |

- `Accept` negotiation is explicit: DICOM JSON (`application/dicom+json`) for metadata, DICOM
  (`application/dicom`) or transcoded JPEG for pixels. Reject unsupported types with `406`.
- Authentication is the viewer token (see `security-audit.md`); the token is study-scoped, so a
  request for a different `StudyInstanceUID` than the token carries is `403`, not `404`.
- Forwarding QIDO/WADO upstream uses the RIG's own PACS credentials. The client's token never
  reaches the PACS.
- HTTP semantics matter here as much as in FHIR: `400` malformed, `401` missing/expired token,
  `403` scope, `404` unknown study, `406` unacceptable, `409`/`412` for conditional conflicts,
  `422` semantically invalid, `503` with `Retry-After` when the PACS is unreachable.

## Transfer syntaxes and pixel data

- The RIG does not decode pixels. It stores and forwards the dataset as received, so the PACS keeps
  full fidelity and the RIG stays cheap.
- Transcoding (for a viewer that cannot render a compressed syntax) is a viewer-layer decision in
  Phase 3, and if needed is done by the PACS or a dedicated transcoder — not by parsing frames in
  the gateway.
- Encapsulated PDF / Secondary Capture is how a report reaches the PACS when the RIS wants the
  document archived as an object; DICOM SR is the structured alternative. Pick one per D3/D8.

## Timing and identity hygiene

- Store UTC in the database. DICOM `DA`/`TM` are local-time by convention: normalise on ingest and
  never use a Nepali (BS) display date as a key.
- UIDs are opaque strings, case-sensitive, max 64 characters; never parse meaning out of them, never
  regenerate a `StudyInstanceUID`.
- `InstitutionName` (0008,0080) and the issuer of patient ID come from configuration per facility,
  not from anything the modality sends.

## Failure modes to design for explicitly

| Mode | Behaviour |
|---|---|
| PACS refuses association | Categorise (rejected-permanent vs transient), stop retrying on permanent, alert |
| PACS accepts but storage fails | Instance stays queued; study not `IsAvailable`; retry with backoff |
| Duplicate study from two modalities | Single `RAD_INT_Study` row by UID, second ingest is a no-op |
| Study with unknown patient | `RAD_INT_UnmatchedStudy`, worklist visible, images preserved |
| Study arrives, order does not | Unmatched queue; manual link creates `RAD_INT_StudyLink` with `LinkSource='MANUAL'` |
| Viewer token expired mid-read | `401` with a re-issue hint; the SPA requests a fresh token, no data loss |
| PACS outage during reporting | Existing studies remain readable from the index; viewer shows "archive unavailable" |
