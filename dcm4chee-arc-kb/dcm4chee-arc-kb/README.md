---
id: index
title: dcm4che Archive 5 DICOM Conformance Statement - Knowledge Base (agent entrypoint)
source: https://dcm4chee-arc-cs.readthedocs.io/en/latest/
compiled: 2026-12-19
upstream_version: "5.36"
upstream_date: "Nov 06, 2026"
---

# dcm4che Archive 5: DICOM Conformance Statement Knowledge Base

Condensed, agent-oriented rewrite of the *DICOM Conformance Statement, dcm4che DICOM Archive 5*
(https://dcm4chee-arc-cs.readthedocs.io/en/latest/), by dcm4che.org (author: Gunter Zeilinger).
Use it to answer "can this archive do X over DICOM/HL7/HTTP, with which SOP Classes, transfer syntaxes,
status codes and URLs" and to write integration code or interoperability checks.

**This is a conformance statement, not an admin or install guide.** It says what the product conforms to.
Deployment, LDAP schema, REST admin API and tuning live elsewhere (dcm4che wiki / `dcm4chee-arc-light` repo).

## Snapshot and coverage warnings

- Compiled 2026-12-19 from the "latest" build: header says **version 5.36, date Nov 06, 2026**. A few pages
  (e.g. 4.1.2.4, 7.1) still show a **5.35** banner, so the site is not rebuilt uniformly. The revision table's last
  row is only **5.29.2 (Jan 2, 2023)**.
- **Not ingested** (blocked by the fetch tool): the ~65 configuration-parameter pages under 4.4.2 (Device, Network
  Connection, Network AE, Transfer Capability, Archive Network AE + rules, Archive Device, Storage, Queue, Exporter,
  HL7 application and rules, UI configuration, ...), the 13 audit-message pages under 7.1.5.1.1, and the four
  one-line functional definitions for QIDO-RS, WADO-URI, WADO-RS, WADO-WS (covered by `01`). `07-network-and-config.md`
  lists every one of those URLs so an agent can fetch them.
- **Partially ingested**: the Query/Retrieve page (4.2.2) was truncated in the middle of the Unified Worklist
  table (Table 4.34); Tables 4.35 to 4.38 and section 4.2.2.4.1.4 (retrieval SOP Class conformance, C-MOVE/C-GET
  behaviour) were not captured.
- The full per-SOP-Class tables (several hundred rows) are summarized, not copied. The authoritative list is at the
  URLs in `02-sop-classes-and-transfer-syntaxes.md`.
- Several sections are literally `<TODO>` upstream (see `99-gotchas.md`). Do not invent their content.

## How an agent should use this KB

1. Read the routing table, then load only the file(s) needed.
2. Read `99-gotchas.md` before asserting anything about status codes, retention, or storage commitment: the
   source contradicts itself in places.
3. Quote exact UIDs, status codes and URL patterns from these files; they are copied from the source.
4. When something is "configurable" and the default is not stated here, say it is configurable and point to the
   config page URL; never guess a default.

## Routing table

| If the task is about... | Load |
| --- | --- |
| What the product is, components, deployment, IHE, service summary (SCU/SCP) | `00-overview.md` |
| Which AEs exist, what each does, storage/retention/rejection/coercion behaviour | `01-architecture-and-ae-model.md` |
| SOP Class UIDs, transfer syntaxes by object family, compression targets | `02-sop-classes-and-transfer-syntaxes.md` |
| C-STORE / Storage Commitment behaviour, overwrite + attribute-update policies, status codes | `03-storage-ae.md` |
| C-FIND / C-MOVE / C-GET, MWL, UWL, presentation contexts, matching keys, export (C-STORE SCU) handling | `04-query-retrieve-ae.md` |
| MPPS forwarding, Instance Availability Notification, UPS SCP | `05-workflow-ae.md` |
| STOW-RS, QIDO-RS, WADO-URI, WADO-RS, WADO-WS URLs, media types, HTTP codes | `06-web-services.md` |
| Network interfaces, default AE titles, where configuration lives, URL map of unread config pages | `07-network-and-config.md` |
| TLS, LDAP config, audit trail, de-identification profile, AET/IP checks, Access Control IDs, Keycloak | `08-security.md` |
| Character sets, media interchange | `09-charsets-and-media.md` |
| DICOM terms used in the statement | `10-glossary.md` |
| Contradictions, typos, TODOs, "why does this not match" | `99-gotchas.md` |
| Machine-readable index | `manifest.json` |

## The facts that matter most

1. **Product**: Java EE application on **WildFly**; DICOM over the Upper Layer protocol (DUL), HL7 v2 over MLLP, HTTP
   RESTful services, HTML5 Web UI. **LDAP v3** is the configuration backend, a **relational DB** holds query/management
   attributes, DICOM objects live on a **separate storage backend** (file system or cloud via Apache jclouds).
   Elastic Stack optional (system log/audit). **Keycloak/OpenID Connect** optional for REST + UI. Docker images exist.
2. Conceptual AEs: **Storage, Query/Retrieve, Workflow**, plus web services **STOW-RS, QIDO-RS, WADO-URI, WADO-RS,
   WADO-WS**. They may share one AE Title, or one AE may have several titles with different configuration.
3. **Implementation Class UID `1.2.40.0.13.1.3`**, Implementation Version Name `dcm4che-5.xx.yy` for all AEs.
4. Web endpoints: `http[s]://<host>:<port>/dcm4chee-arc/aets/{AETitle}/rs` (STOW/QIDO/WADO-RS),
   `.../aets/{AETitle}/wado` (WADO-URI), `.../dcm4chee-arc/xdsi/ImagingDocumentSource` (WADO-WS SOAP).
5. Stored compressed images and non-image objects are kept **as received**; uncompressed images may be compressed per
   rules (default: **no compression**). Original DICOM Part 10 files retained, all private elements kept.
6. Duplicate SOP Instance UID handling = **Overwrite Policy**, default **`SAME_SOURCE`**. Patient/Study/Series attribute
   updates = **Attribute Update Policy**, default **`SUPPLEMENT`**.
7. Query/Retrieve answers come **from the database only** (storage not touched), so only the configured attribute subset
   is returned. Exports always use the latest DB values merged in.
8. Storage Commitment: request must come from a **configured AE title**; archive reads objects from storage and
   re-checks the checksum (per 4.1.2.1 / 4.2.1.3.1.3); reply goes over a **new association** (up to 5 initiated at once).
9. Rejection Notes (IOCM): KOS titles `113001`, `113037`, `113038`, `113039` are configured by default.
10. QIDO-RS returns HTTP **413** for queries that don't specify a Patient ID; media types are JSON or
    `multipart/related; type=application/dicom+xml`.
11. WADO-URI rendered output: JPEG, GIF, PDF (images), PDF (non-image); Window Width must be > 4. WADO-URI metadata
    retrieval is **not supported**.
12. **Media Storage is not supported.** Both **IPv4 and IPv6** supported. All DICOM 2017 extended character sets supported.
13. TLS: Basic TLS + AES TLS profiles; by default **TLS 1.0, 1.1, 1.2 enabled** (1.2 preferred); keystore PKCS12 or JKS.
14. De-identification: Basic Application Level Confidentiality Profile with four retain options; **no encrypted
    re-identification data sets**.

## File map

```
README.md                            this entrypoint
00-overview.md                       product, components, deployment, service summary
01-architecture-and-ae-model.md      AEs, data flow, storage/retention/rejection/coercion model
02-sop-classes-and-transfer-syntaxes.md   SOP Class families + UIDs, transfer syntaxes
03-storage-ae.md                     Storage AE spec (4.2.1)
04-query-retrieve-ae.md              Query/Retrieve AE spec (4.2.2)
05-workflow-ae.md                    Workflow AE spec (4.2.3)
06-web-services.md                   STOW/QIDO/WADO specs (4.2.4-4.2.8)
07-network-and-config.md             4.3, 4.4 + URL map of un-ingested config pages
08-security.md                       chapter 7
09-charsets-and-media.md             chapters 5, 6
10-glossary.md                       terms (3.4)
99-gotchas.md                        contradictions, TODOs, traps
manifest.json                        index
CLAUDE.snippet.md                    paste into CLAUDE.md / AGENTS.md
```
