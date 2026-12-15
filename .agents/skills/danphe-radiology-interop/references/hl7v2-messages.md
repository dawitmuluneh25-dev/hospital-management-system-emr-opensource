# HL7 v2.5.1 over MLLP — message recipes

Scope: the RIG's MLLP listener (RIS/HIS → EMR) and sender (EMR → RIS/HIS). Version is v2.5.1
unless the RIS vendor mandates v2.3.1; Z-segments are passed through untouched.

## MLLP framing

```
<VT> message <FS><CR>
 0x0B           0x1C 0x0D
```

- One frame carries exactly one message. A frame with no `FS` inside the timeout window is
  discarded and the connection dropped — never half-parsed.
- The receiver strips the envelope before parsing; the ACK it returns is itself framed the same way.
- Receive buffer cap and idle timeout are configured per endpoint, not hard-coded.
- Over TLS for anything leaving the host (port 2575 per plan §8.3). Plain MLLP only on loopback
  during development.
- A connection may carry many messages; do not close after one ACK unless the peer closes.

## MSH rules (get these right or nothing else works)

| Field | Meaning | Rule here |
|---|---|---|
| `MSH-1` / `MSH-2` | Field and encoding characters | Read them from the message. Never assume `|^~\&`. |
| `MSH-3` / `MSH-4` | Sending app / facility | Must match a registered `RAD_INT_Endpoint` |
| `MSH-5` / `MSH-6` | Receiving app / facility | Ours; mismatch is a NAK, not a silent drop |
| `MSH-7` | Message datetime | Preserved as sent; stored UTC alongside |
| `MSH-9` | Message type (`ADT^A08`, `ORM^O01`, …) | Dispatch key |
| `MSH-10` | Control ID | **Idempotency key.** Repeats are ACKed without reprocessing |
| `MSH-11` | Processing ID (`P`/`T`) | Test messages must never write clinical data |
| `MSH-12` | Version ID | v2.5.1 expected; v2.3.1 accepted only if the structure parses |

`MSH-10` uniqueness is enforced by a unique index on `RAD_INT_MessageLog.ControlId` per direction.
Replay of an already-processed control ID returns the original ACK and does nothing else.

## ACK / NAK

- `ACK^A08^ACK` etc.: `MSA-1` = `AA` (accept), `AE` (error), `AR` (reject); `MSA-2` = the inbound
  `MSH-10`.
- Application errors are `AE` with `ERR` populated: segment id, sequence, field position, and a
  code from the HL7 table (e.g. `101` required field missing, `102` invalid data type, `103` table
  value not found, `207` application internal error).
- **ACK only after the inbox commit.** A NAK must be specific enough to fix the message without
  reading the server log.
- On a NAK the sender retries per backoff; on `AR` it must not retry blindly — permanent rejections
  go to the dead-letter queue with the reason.

## ADT^A08 / ADT^A40 (patient and visit updates)

Segment plan: `MSH` `EVN` `PID` `PV1` [`PV2`] [`Z*`].

| Concept | Segment.field | EMR target |
|---|---|---|
| Patient identifier | `PID-3` (id^check^assigning authority^type) | `PAT_Patient.PatientCode` |
| Patient name | `PID-5` (family^given^middle^suffix) | `FirstName/MiddleName/LastName` |
| Birth date | `PID-7` | `DateOfBirth` |
| Sex | `PID-8` | `Gender` |
| Visit number | `PV1-19` | `PatientVisitId` |
| Patient class | `PV1-2` | visit type mapping |
| Event type / datetime | `EVN-1`, `EVN-2` | workflow event detail |

Rules:

- `A08` = update. Only fields present are applied; an empty `PID-5` never blanks a stored name.
- `A40` = merge. The surviving identifier wins; all `RAD_INT_*` and `RAD_*` references move to it,
  and the merged identifier is retained as an alias so a late-arriving study still resolves. Merges
  are audited with both identifiers.
- An ADT for an unknown patient creates nothing on its own unless the facility's policy allows
  pre-registration; the default is "log and route to the unmatched queue".
- Demographics are never overwritten from a study (DICOM) — HL7 ADT and the EMR own identity.

## ORM^O01 (orders)

Segment plan: `MSH` `PID` `PV1` `ORC` `OBR` [`NTE`] [`Z*`].

| Concept | Field | Note |
|---|---|---|
| Accession / placer number | `ORC-2`, `OBR-2` | Placer order number |
| Filler order number | `ORC-3`, `OBR-3` | Study correlation on the filler side |
| Order status | `ORC-1` | `NW` new, `SC` scheduled, `CM` complete, `CA` cancel |
| Procedure | `OBR-4` (code^text^system) | Maps to `RAD_MST_ImagingItem.ProcedureCode` |
| Requested datetime | `OBR-6` | Stored UTC |
| Ordering provider | `ORC-12`, `OBR-16` | `PrescriberId/Name` |
| Clinical indication | `OBR-13` / `NTE` | Free text; PHI — treat as sensitive |

- `NW` creates a requisition through `POST /api/Integration/Radiology/orders`, idempotent on
  `ORC-2`. Generated accession is `RAD-{ImagingRequisitionId:D8}` when the EMR owns numbering
  (decision D1); when the RIS owns numbering the inbound accession is stored verbatim and the
  accession becomes the join key everywhere.
- `CA` cancels only while nothing has been acquired. After acquisition, cancellation is a clinical
  action on the report, not a message.
- Unknown procedure code = `AE` with the code in `ERR`, not a guess.

## ORU^R01 (results / reports)

Segment plan: `MSH` `PID` `PV1` `ORC` `OBR` `OBX`(1..n) [`NTE`] [`Z*`].

| Concept | Field | Note |
|---|---|---|
| Report text | `OBX-5` with `OBX-2='TX'` | Plain narrative report |
| Encapsulated document | `OBX-5` with `OBX-2='ED'` | Base64 PDF; also referenced by file, never inline when large |
| Observation identifier | `OBX-3` | Distinguishes impression / findings / recommendation |
| Result status | `OBR-25`, `ORC-1` | `F` final, `P` preliminary, `C` corrected, `X` cancelled |
| Reporter | `OBR-32` / `OBR-34` | `PerformerId/PerformerName` |
| Result datetime | `OBR-22` | Signing time |

- A `P` (preliminary) result never overwrites a signed report; it is stored as a draft and
  surfaced as such.
- `C` (corrected) creates an amendment — the previous version is retained, never mutated. Report
  versioning is a clinical-safety requirement, and `RAD_PatientImagingReport` must not be updated
  in place for corrections.
- Encapsulated PDF bytes go to the file store with an ACL; the database keeps a reference.

## MDM^T02 (document notification)

Used when the RIS prefers to send the report as a document rather than an ORU. Treatment is
equivalent to ORU with `OBX-2='ED'`: the document is stored, linked to the study, and the report
row is created with `OrderStatus` from the document status. Do not implement both flows for the
same vendor.

## Encoding and escaping

- Declare a character set in `MSH-18`. UTF-8 is preferred; `8859/1` is accepted. Mixed encodings
  across messages from one vendor is a defect to raise, not to paper over.
- Escape sequences (`\F\`, `\S\`, `\R\`, `\E\`, `\T\`) are decoded on read and encoded on write.
  A name containing `^` or `~` that is not escaped corrupts the field boundary downstream.
- Trailing empty fields may be omitted by senders; a parser must treat missing and empty as the
  same thing, and must not rely on field count.
- Repeating fields (`~`) and components (`^`) are parsed structurally. Never split on `|` manually.

## Z-segments and vendor variance

- Unknown `Z*` segments are preserved verbatim in the message log, not parsed and not dropped.
- Vendor-specific fields inside standard segments are left untouched unless a mapping is agreed and
  recorded in `references/data-mappings.md`.
- Golden fixtures per vendor live with the tests (see `testing-and-ops.md`); a new vendor variant is
  a new fixture, not an `if` in the parser.

## What the RIG does not do with HL7

- It does not author reports, decide status, or compute billing.
- It does not forward an inbound order to the PACS as a worklist item directly — MWL reads the EMR
  index, so there is one source of truth for scheduling.
- It does not retry an `AR`. It does not ACK before commit. It does not accept a message whose
  `MSH-4` facility is unregistered.
