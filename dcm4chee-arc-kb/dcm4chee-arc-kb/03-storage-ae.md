---
id: storage-ae
title: Storage Application Entity specification
source: https://dcm4chee-arc-cs.readthedocs.io/en/latest/networking/specs/storage/storage.html
section: "4.2.1"
tags: [c-store, storage-commitment, n-action, n-event-report, overwrite-policy, attribute-update-policy, status-codes, rejection-note, verification]
use_when: Sending objects to the archive, interpreting C-STORE/STOW failures, requesting storage commitment, or tuning duplicate/attribute-update behaviour.
---

# 4.2.1 Storage Application Entity

Accepts associations for **Verification, Storage, Storage Commitment Push Model**. Initiates associations **only** for
Storage Commitment (to send N-EVENT-REPORT). Standard Conformance. UIDs in `02-...`.

## Association policies

| Item | Value |
| --- | --- |
| Max simultaneous associations accepted from peers | unlimited by default, configurable |
| Max simultaneous associations initiated (for commitment notifications) | **5** |
| Asynchronous operations (outstanding transactions) | unlimited by default, configurable |
| Outstanding Storage Commitment requests before notification | no limit |
| Implementation Class UID / Version Name | `1.2.40.0.13.1.3` / `dcm4che-5.xx.yy` (shared by all AEs; updated each release) |

## Storage Commitment (SCP)

- **Only accepts N-ACTION from remote AEs whose AE Title is configured.**
- For each Composite SOP Instance UID in the N-ACTION: present in DB? then the object is fetched from storage and its checksum
  recalculated; commit only if equal to the checksum computed on receive (section 4.2.1.3.1.3).
- Notification (N-EVENT-REPORT) is sent over a **new association** to the AE that sent the N-ACTION (4.2.1.3.1.1). Retries on
  error/communication failure: **max attempts and wait time are configurable**. All error/refusal statuses are treated as permanent.
- Does **not** cache N-ACTIONs for instances not yet received: if the N-ACTION precedes the objects, those instances are not committed.
- Optional **Retrieve AE Title (0008,0054)** supported in N-EVENT-REPORT. Optional Storage Media File-Set ID & UID **not** supported.
- Supports commitment for SOP Instances of any Storage SOP Class the AE supports.
- Proposed presentation context (default): Storage Commitment Push Model `1.2.840.10008.1.20.1`, Implicit VR LE `1.2.840.10008.1.2`, role SCP, no ext. neg.

| N-ACTION response | Code | Meaning |
| --- | --- | --- |
| Success | 0000 | request accepted |
| Error: Processing Failure | 0110 | cannot parse / DB or system failure |

| N-EVENT-REPORT Event Type ID (0000,1002) | Meaning |
| --- | --- |
| 1 | Storage Commitment Request Successful (all instances) |
| 2 | Complete - Failures Exist (Failed SOP Sequence (0008,1198) with Failure Reason (0008,1197)) |

| Failure Reason | Meaning |
| --- | --- |
| 0112 | No Such Object Instance |
| 0119 | Class Instance Conflict |
| 0110 | Processing Failure |

## Accepting associations (4.2.1.4)

- Can be restricted to specific host IPs and/or AE Titles.
- Default accepted contexts: Verification (Implicit VR LE, SCP), Storage Commitment (Implicit VR LE, SCP), all Storage SOP Classes
  with TS per family (see `02-...`). Accepted abstract/transfer syntax lists are configurable.
- Original DICOM kept in **Part 10 file format**; Level 2 (Full) conformant Storage SCP; private and SOP Class Extended elements kept.
- A subset of elements is also in the DB to support query/retrieve and updates (user input, demographic/study messages).
- No dependency on number of associations; any number/size of instances per association; objects of one study/series may arrive
  over different associations.
- Returns failure if images cannot be stored on disk.

### Overwrite Policy (duplicate SOP Instance UID), 5 options

| Value | Behaviour |
| --- | --- |
| `NEVER` | never overwrite; silently ignore the new instance, returning success |
| `ALWAYS` | always overwrite |
| **`SAME_SOURCE` (default)** | overwrite only if from the same Source AE or HTTP client; otherwise silently ignore (success) |
| `SAME_SERIES` | overwrite only if same Study and Series Instance UID too; otherwise store additionally |
| `SAME_SOURCE_AND_SERIES` | overwrite only if same source AND same series; otherwise ignore silently or store additionally depending on whether same series |

### Attribute Update Policy (per Patient / Study / Series level), 4 options

| Value | Behaviour |
| --- | --- |
| `NONE` | never update from initial values of first received instance |
| **`SUPPLEMENT` (default for Patient, Study, Series)** | add attributes absent/empty before |
| `MERGE` | overwrite with non-empty attributes from later instances |
| `OVERWRITE` | overwrite with all attributes from later instances |

## C-STORE response statuses (Table 4.13)

| Status | Code hex (dec) | Meaning / comment |
| --- | --- | --- |
| Success | 0000 (0) | stored in system database |
| Refused: Out of Resources | A700 (42752) | not enough disk space; not saved |
| Refused: Duplicate Rejection Note | A770 (42864) | rejection note already received |
| Refused: Subsequent Occurrence of Rejected Object | A771 (42865) | object previously rejected |
| Refused: Rejection Failed - No Such Instance | A772 (42866) | referenced object not in archive |
| Refused: Rejection Failed - Class Instance Conflict | A773 (42867) | SOP Class UID conflict |
| Refused: Rejection Failed - Already Rejected | A774 (42868) | |
| Refused: Rejection for Retention Policy Expired not Authorized | A775 (42869) | not allowed by LDAP config |
| Refused: Retention Period of Study not yet Expired | A776 (42870) | |
| Refused: No Patient ID (from trusted Assigning Authority) | A777 (42871) | Patient ID missing/untrusted issuer |
| Refused: Conflicting Patient ID in Object | A778 (42872) | |
| Refused: Conflicting Patient Attributes in Object | A779 (42873) | attribute `{Keyword <Tag>}` differs |
| Refused: Deletion of Study in progress | A77A (42874) | |
| Refused: Relational Mismatch | A77B (42875) | Study/Series UID differs from earlier object with same SOP Instance UID |
| Refused: Different Study Instance UID | C409 (50185) | differs from Accepted Study Instance UID |
| Refused: Failed to parse DICOM stream | C499 (50329) | |
| Refused: Processing Failure | 0110 (272) | |
| Refused: Not Authorized | 0124 (292) | storage denied |
| Error: Data Set does not match SOP Class | A900 (43264) | only a subset of mandatory elements checked; can be configured to save such datasets temporarily for diagnosis |
| Error: Cannot understand | C000 (49152) | cannot parse Data Set |
| Error: Failed to parse DICOM stream | C499 (50329) | |
| Warning: Coercion of Data Elements | B000 (45056) | **disabled by default** (some SCUs treat as error) |

Decimal codes are returned in Failure Reason (0008,1197) for STOW-RS failures too.

Notes from source: previously received objects of an association are kept on later failure; no successfully received image is
discarded, even if the C-STORE response could not be sent; on association loss the association is closed. Rejection codes appear under
"Refused" because rejection notes are stored in the DB for further processing.

### Communication failure behaviour (Table 4.14)

| Event | Result |
| --- | --- |
| DIMSE timeout waiting for next C-STORE request | A-ABORT; error in Service Log; already-received instances kept |
| Low-level PDU/TCP timeout | A-ABORT; a partially received data set is discarded; earlier ones kept |
| Association aborted by SCU / socket closure | error logged; already-received instances kept |

## Verification

Standard conformance as SCP (and SCU per table).
