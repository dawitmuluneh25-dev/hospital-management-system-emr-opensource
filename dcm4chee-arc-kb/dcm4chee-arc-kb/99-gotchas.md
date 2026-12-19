---
id: gotchas
title: Contradictions, TODOs and traps in the source
source: https://dcm4chee-arc-cs.readthedocs.io/en/latest/ (cross-cutting, derived)
section: Cross-cutting
tags: [gotchas, contradictions, todo, typos, ingestion-gaps]
use_when: Before asserting behaviour; whenever two statements seem to conflict.
---

# Gotchas

Derived while compiling. Use the safer reading and flag uncertainty to the user.

## Source contradictions

1. **Patient Root Q/R SCU role.** Overview Table 1.1 says Patient Root FIND and MOVE are User=Yes, Provider=Yes. The Q/R AE table (4.18) says
   Patient Root FIND/MOVE/GET are **SCU No, SCP Yes**; only Study Root FIND/MOVE are SCU Yes. Treat the archive as a Study Root SCU.
2. **Storage Commitment notification association.** 4.2.1.3.1.1 (and 4.2.1.3.1.3) say it **always opens a new association**. 4.2.1.4.1.5 says
   the **default is to reuse the N-ACTION association**, falling back to a new one, and "can be configured to always open a new association".
   Don't promise either; peers must accept an inbound association to their SCU listener to be safe.
3. **Commitment depth.** 4.1.2.1 and 4.2.1.3.1.3: re-read object and verify checksum. 4.2.1.4.1.5: only checks DB presence and "does not require
   the Composite SOP Instances to actually be successfully written to archive media".
4. **Deletion.** 4.2.1.4.1.5 says the archive "never automatically deletes" instances. 4.1.2.1 describes automatic deletion on retention expiry,
   cache-archive mode, and delayed deletion of `113039` rejections. The later statement is a legacy dcm4chee sentence; assume deletion is
   possible when those features are configured.
5. **JPEG Lossless Process 14 UID.** Storage table: `1.2.840.10008.1.2.4.57`. Q/R proposed list: `1.2.840.10008.1.2.4.54`. `.57` is the
   standard Process 14 UID; treat `.54` as a typo.
6. **Version banner.** Some pages show 5.35 while others show 5.36 (cached builds). Revision history stops at 5.29.2.
7. **Q/R AE table titles.** Tables 4.19/4.20 are captioned "Storage Application Entity" but describe the Q/R AE. Text references "Table 4.2.1.1-1" for
   SOP Classes (old numbering).
8. **Default AE title table (4.74)** lists `STORAGE-SCU`, `STORAGE-SCP`, `QUERY-RETRIEVE-SCP` with titles `EX_STORE_SCU`, `EX_STORE_SCP`, `EX_QUERY_SCP` and ports
   none/4000/5000. These do not match the AE model used elsewhere in the same document (Storage/Q-R/Workflow AEs, WildFly deployment) and look
   like template carry-over. Don't treat them as real archive defaults; read the AE list from LDAP/Web UI of the actual installation.
9. **QIDO series-level tag typo**: "Request Attributes Sequence > Study Instance UID" is printed as `0002000D`; the DICOM tag is `0020000D`.
10. **Request matching letter `M`** appears in Q/R tables 4.31-4.34 but is not defined on that page.

## Empty (`<TODO>`) sections: do not invent

4.1.3 Sequencing of Real-World Activities; 4.2.2.3.1.1 and 4.2.2.3.1.4 (Q/R SCU activity, image SOP conformance); 4.2.2.4.1.1 (Q/R
description); 4.2.3.3.1.1, 4.2.3.3.1.3, 4.2.3.3.2.1, 4.2.3.3.2.3 (MPPS forward / IAN sequencing and SOP conformance); 4.2.3.4 (Workflow
association acceptance policies).

## Behaviour traps

- **Duplicates are silently ignored (with success status)** under `NEVER`, `SAME_SOURCE` (default) when the sender differs, and parts of
  `SAME_SOURCE_AND_SERIES`. A client sending a corrected object with the same SOP Instance UID from a *different* AE/client will see success but
  no change.
- **Coercion warning B000 is disabled by default**; don't wait for it to learn that attributes were coerced.
- **Warnings are success on export**: B000/B007/B006/0107/0116 from the destination are treated as success; errors and refusals are permanent and
  **never auto-resent** and **not shown in the UI** (only Service Logs).
- **Q/R reads the DB, not storage**: attributes not in the configured DB subset cannot be queried or returned. `NONE` attributes in the tables are
  returned but not matchable.
- **QIDO without Patient ID can return 413**; page and narrow. Study Root C-FIND at Study level needs a partial Patient ID or Patient's Name when no other
  partial values are given.
- **Storage Commitment is not cached**: send objects first, then the N-ACTION; the sender must be a **configured AE title**.
- **Only Implicit VR LE is proposed** for Storage Commitment by default; peers that insist on Explicit VR must be configured.
- **WADO-URI**: no metadata retrieval; Window Width must be > 4; unsupported requested TS silently falls back to Implicit VR LE.
- **WADO-RS frames** only for multi-frame objects. **WADO-WS rendered** only `image/jpeg`; no annotation, region or anonymize.
- **HL7 character sets**: ISO 2022 escapes unsupported; use UTF-8 or the listed single-byte sets.
- **TLS 1.0/1.1 are enabled by default** (1.2 preferred): tighten in configuration for modern security baselines. Source lists 3DES and CBC suites as optional.
- **De-identification is one-way**: no encrypted re-identification data set; UID mapping is deterministic across the whole archive.
- **No media storage** (no DICOMDIR) and **no WADO-URI metadata**.

## Ingestion gaps in this KB

Not fetched: the 4.4.2 configuration-parameter pages (map in `07-network-and-config.md`), the 13 audit-message pages, four one-line functional
definitions (QIDO-RS, WADO-URI, WADO-RS, WADO-WS in 4.1.2.5-4.1.2.8), Q/R tables 4.35-4.38 and 4.2.2.4.1.4, and the tail of Table 4.34.
Full SOP Class rows (several hundred) are summarized; the authoritative lists are Tables 1.1, 4.1 and 4.18.
