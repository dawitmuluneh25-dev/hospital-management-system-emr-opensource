---
id: qr-ae
title: Query/Retrieve Application Entity specification
source: https://dcm4chee-arc-cs.readthedocs.io/en/latest/networking/specs/query-retrieve/query-retrieve.html
section: "4.2.2"
tags: [c-find, c-move, c-get, mwl, uwl, query, retrieve, extended-negotiation, relational, fuzzy, export, c-store-scu, matching]
use_when: Writing C-FIND/C-MOVE/C-GET clients, checking which keys can be matched or returned, or understanding export (C-STORE SCU) failure handling.
---

# 4.2.2 Query/Retrieve Application Entity

**Partial ingestion**: the source page was cut off inside the Unified Worklist table (Table 4.34). Tables 4.35-4.38 and 4.2.2.4.1.4
(retrieval SOP Class conformance) were not captured. `<TODO>` marks upstream gaps.

## SOP Classes (Table 4.18)

Verification SCU+SCP. Patient Root FIND/MOVE/GET: **SCP only** in this table. Study Root FIND/MOVE: SCU+SCP; Study Root GET: SCP only.
All Storage SOP Classes: **SCU only** (the AE is a C-STORE SCU for MOVE/export). UIDs in `02-...`.
*(Table 1.1 in the overview says Patient Root FIND/MOVE are also "User = Yes"; see gotchas.)*

## Association policies

- Unlimited simultaneous associations from peers (configurable). The AE itself initiates multiple simultaneous associations
  (one new association to the Move Destination for **each** C-MOVE being processed); no maximum.
- Asynchronous operations: unlimited by default, configurable. Implementation Class UID `1.2.40.0.13.1.3`, `dcm4che-5.xx.yy`.

## Association initiation: sending images (C-STORE SCU), 4.2.2.3

Proposes: Verification, Study Root FIND, Study Root MOVE (Implicit VR LE, role SCU) and all supported Storage SOP Classes (role SCU,
transfer syntaxes per family, see `02-...`). `4.2.2.3.1.1` description is `<TODO>`; `4.2.2.3.1.4` image SOP conformance is `<TODO>`.
Verification as SCU is a diagnostic tool only.

**C-STORE response handling when exporting (Table 4.28)**: Success 0000 = exported OK (PENDING/SUCCESS goes back in C-MOVE
response). Refused A700-A7FF (Out of Resources), Error A900-A9FF (Data Set does not match SOP Class), Error C000-CFFF (Cannot Understand)
= **permanent failure**: association released, export failure reported, error status in C-MOVE response. Warnings **B000** (Coercion),
**B007** (Data Set does not match SOP Class), **B006** (Elements Discarded), **0107** (Attribute List Error), **0116** (Attribute Value
Out of Range) = **treated as success**. Any other status = permanent failure. Success/error is logged in Service Logs, **nothing is
posted to the UI**. **Images are never automatically resent** after an error status.

| Communication failure | Behaviour |
| --- | --- |
| DIMSE timeout waiting for response | A-ABORT; export failure reported; error status in C-MOVE response |
| PDU/TCP low-level timeout | same |
| Association aborted by SCP / socket closed | export failure reported |

## Association acceptance: query and retrieval, 4.2.2.4

Default accepted contexts (Table 4.30): Verification; Patient Root FIND/MOVE/GET and Study Root FIND/MOVE/GET (Implicit VR LE, SCP) with
extended negotiation: **FIND = Relational, Date Range, Fuzzy, Timezone**; **MOVE/GET = Relational**. Storage SOP Classes: SCU.
Accepted abstract/transfer syntax lists are configurable. `4.2.2.4.1.1` description is `<TODO>`.

### Query behaviour (4.2.2.4.1.3)

- **Hierarchical and relational queries** supported. **No attribute is returned by default**: only attributes requested in the query
  identifier come back. Responses use values from the **DB**; exported SOP Instances are updated with latest DB values before export, so
  demographic changes show up in both C-FIND responses and C-MOVE exports.
- Patient Root: all required keys on Patient, Study, Series, Image levels; **Patient ID must have at least a partial value if Patient's
  Name is absent in a Patient-level query**.
- Study Root: all required keys on Study, Series, Image levels; if no partial values for Study attributes, **Patient ID or Patient's Name
  must have at least a partial value**.
- Matching type codes used in tables 4.31-4.34 (legend not given on that page; same letters as the QIDO legend in `06`): `S` single value,
  `*` wildcard, `U` universal, `R` range, `L` UID list, `SQ` sequence, `M` (not defined in source), `NONE` = no matching, value returned on request.

### Key matching attributes (Study Root C-FIND, Table 4.32; Patient Root, Table 4.31, adds a Patient level with the same patient keys)

| Level | Attribute (tag) : matching |
| --- | --- |
| Patient keys (also on Study level in Study Root) | Patient's Name (0010,0010) S,*,U; Patient ID (0010,0020) S,*,U; Issuer of Patient ID (0010,0021) S,*,U; Issuer of Patient ID Sequence (0010,0024) SQ,*,U; Birth Date (0010,0030) S,*,U,R; Sex (0010,0040) S,*,U,M |
| Study | Study Date (0008,0020) S,*,U,R; Study Time (0008,0030) U,R; Accession Number (0008,0050) S,*,U; Issuer of Accession Number Sequence (0008,0051) SQ,*,U; Study ID (0020,0010) S,*,U,M; **Study Instance UID (0020,000D) S,U,L**; Referring Physician's Name (0008,0090) S,*,U; Study Description (0008,1030) S,*,U,M; **Modalities in Study (0008,0061) S,*,U,M**; Procedure Code Sequence (0008,1032) SQ,*,U; Admission ID (0038,0010) S,*,U; Issuer of Admission ID Sequence (0038,0014) SQ,*,U |
| Series | Modality (0008,0060) S,*,U,M; Series Number (0020,0011) S,*,U; **Series Instance UID (0020,000E) S,*,U,L**; Body Part Examined (0018,0015) S,*,U,M; Laterality (0020,0060) S,*,U,M; PPS Start Date/Time (0040,0244/0245) S,*,U,R; Series Description (0008,103E) S,*,U,M; Station Name (0008,1010) S,*,U,M; Institutional Department Name (0008,1040) S,*,U,M; Institution Name (0008,0080) S,*,U,M; Institutional Department Type Code Seq (0008,1041) SQ,*,U; Institution Code Seq (0008,0082) SQ,*,U; Request Attributes Sequence (0040,0275) SQ,U |
| Image | Instance Number (0020,0013) S,*,U; SOP Class UID (0008,0016) S,*,U,L; **SOP Instance UID (0008,0018) S,*,U,L**; Content Date/Time (0008,0023/0033) S,*,U,R; Completion Flag (0040,A491) S,*,U,M; Verification Flag (0040,A493) S,*,U,M; Concept Name Code Sequence (0040,A043) SQ,*,U; Verifying Observer Sequence (0040,A073) SQ,*,U; Referenced Request Sequence (0040,A370) SQ,*,U |
| Return-only (`NONE`) examples | Specific Character Set, Timezone Offset From UTC, Patient's Birth Time, Other Patient IDs/Names, Patient's Age/Size/Weight/BMI, Medical Alerts, Allergies, Series Date/Time, Manufacturer, Manufacturer's Model Name, Institution Address, Image Type, Number of Frames, Rows, Columns, Bits Allocated, Document Title, MIME Type of Encapsulated Document, Content Label/Description, Segment Sequence, Referenced Series Sequence, and the long list of patient/clinical-trial/species attributes in the table |

### Modality Worklist C-FIND (Table 4.33)

Patient keys as above (S,*,U...), plus MWL level: Study Instance UID S,U,L; Accession Number S,*,U; Issuer of Accession Number Sequence SQ,*,U;
**Requested Procedure ID (0040,1001) S,*,U,M**; Admission ID S,*,U; Issuer of Admission ID Sequence SQ,*,U; **Scheduled Procedure Step Sequence
(0040,0100) SQ**; Institutional Department Name / Institution Name S,*,U,M; Institution Code Seq SQ,*,U; **Worklist Label (0074,1202) S,*,U,M**.
All other worklist attributes (referring/requesting physician, order placer/filler numbers, requested procedure fields, patient location,
etc.) are `NONE` (returned, not matchable).

### Unified Worklist C-FIND (Table 4.34, partially captured)

Patient keys as above; UPS level keys: SOP Instance UID S,*,U,L; Scheduled Procedure Step Priority (0074,1200) S,*,U,M; SPS Modification
DateTime (0040,4010) S,*,U,R; Procedure Step Label (0074,1204) S,*,U,M; Worklist Label (0074,1202) S,*,U,M; Scheduled Station Name/Class/
Geographic Location Code Sequences (0040,4025/4026/4027) SQ,*,U; Scheduled Human Performers Sequence (0040,4034) SQ,*,U; SPS Start DateTime
(0040,4005) S,*,U,R; Expected Completion DateTime (0040,4011) S,*,U,R; SPS Expiration DateTime (0040,4008) S,*,U,R; Scheduled Workitem Code
Sequence (0040,4018) SQ,*,U; Input Readiness State (0040,4041) S,*,U,M; Admission ID; Referenced Request Sequence; Procedure Step State
(0074,1000) S,*,U,M; Institution Code Sequence SQ,*,U. The rest of the table was truncated.

### Retrieval (4.2.2.4.1.4)

Not captured (see warning). Functional behaviour from `01-...`: C-MOVE/GET serve objects from storage; fallback-archive forwarding in two
modes; incomplete study/series marking and retry on next retrieve.
