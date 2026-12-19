# DICOM Conformance Statement

**Product / Commercial Name(s):** Sante PACS Server (Sante PACS Server PG is the PostgreSQL/MySQL variant of the same product)

**Version(s) & Optional Features:** 4.6.4, 64-bit (release dated 17 December 2026). Modules covered: Database, DICOM Server, Worklist Server, Web Server. Optional features referenced: DICOM TLS, automatic CD/DVD burning and label printing (EPSON / Primera), encrypted media, HL7 worklist input, PDF report attachment.

**Document Date:** 2026-12-20

**Document Revision:** 1.0

**Manufacturer / Vendor:** Santesoft LTD, 79 G. Kranidioti Ave, office/flat 204, CY2231 Latsia Nicosia, Cyprus (contact details as published in the vendor's conformance statement for Sante Worklist Server)

> **Evidence boundary — read this first.** Santesoft does **not** publish a DICOM Conformance Statement for Sante PACS Server. The only official material for this product is the product page, the *What's new* page, the download page and the *Network Configuration Guide*; the vendor's only published conformance statement covers the separate **Sante Worklist Server** product. Consequently, several sections below that a formal DCS normally fills with tables (enumerated SOP Classes, enumerated transfer syntaxes, PDU size, association counts, character sets, coding schemes) cannot be sourced. They are marked **"Not published"** and are *not* estimated, inferred or copied from another product. See §10.3 for the consolidated list of gaps.

## 1. Overview

### 1.1 Intended Use & Summary

Verbatim from the vendor's product page:

> **Sante PACS Server** is a DICOM 3.0-compliant **PACS server**, a **Modality Worklist server**, an **HTTP (web) server** for DICOM files and a **CD/DVD burning and printing server** that offers high performance and reliability at an affordable price. It provides connectivity to all DICOM modalities (CT, MR, US, CR, NM, XA, MG, DX, etc.).

It stores and archives studies received from modalities, answers query/retrieve requests from viewers and workstations, provides a Modality Worklist fed by HL7 messages from HIS/RIS, serves studies to browsers, and can burn studies to CD/DVD. The vendor states that it supports an unlimited number of patients, studies, series, connected scanners and users, limited only by storage.

### 1.2 Supported Roles

Verbatim from the product page, DICOM Server module:

> The built-in DICOM server supports all the DICOM network services (C-FIND SCU/SCP, C-MOVE SCU/SCP, C-STORE SCU/SCP, C-GET SCU/SCP, C-ECHO SCU/SCP), and is compatible with all modalities (CT, MR, NM, US, XA, MG, CR, DX etc.), all manufacturers and DICOM 3.0 and NEMA 2 file types. It also supports an unlimited number of connections to DICOM nodes and clients.

| Role class | Support | Detail |
| --- | --- | --- |
| Network SCP (provider) | Yes | C-ECHO, C-STORE, C-FIND, C-MOVE, C-GET; Modality Worklist C-FIND |
| Network SCU (user) | Yes | C-ECHO, C-STORE, C-FIND, C-MOVE, C-GET (used by the Forwarder, Receiver and Routing Rules modules and by manual send) |
| Media services | Yes, product feature | CD/DVD burning with automatic label printing and a bundled viewer; the DICOM Media Storage Application Profile is **not published** (§5) |
| Print services | Referenced, not specified | Vendor release notes cite "improved compatibility with DICOM printers" and "improved printing to DICOM printers"; the print SOP Classes and roles are **not published** |
| Web services | Yes (non-DICOM) | HTTP/HTTPS portal, ZIP download, DICOMweb viewers (OHIF, Sante DICOM Web Viewer) — DICOMweb transaction conformance is **not published** |

### 1.3 Conformance Claim

The vendor claims **DICOM 3.0 compliance** for the product as a whole. No edition of the DICOM standard is cited in the product documentation, no IHE Integration Profile is claimed on the product page, and no per-SOP-Class conformance level (Standard / Standard Extended / Specialized / Private) is published. A unit claiming a specific conformance level for procurement purposes must obtain it from Santesoft in writing; this document does not supply one.

## 2. Table of Contents

1. [Overview](#1-overview)
2. Table of Contents
3. [Conformance Statement Summary](#3-conformance-statement-summary)
4. [Networking](#4-networking)
5. [Media Storage](#5-media-storage)
6. [Security Profiles](#6-security-profiles)
7. [Extensions, Specializations and Privatizations](#7-extensions-specializations-and-privatizations)
8. [Support of Extended Character Sets](#8-support-of-extended-character-sets)
9. [Codes and Controlled Terminology](#9-codes-and-controlled-terminology)
10. [Annexes](#10-annexes) — A. Network parameter reference · B. Related vendor statement · C. Evidence gaps · D. Sources

## 3. Conformance Statement Summary

| Service / Function | SCU (User) | SCP (Provider) | Notes / Profiles |
| --- | :-: | :-: | --- |
| Verification | Yes | Yes | C-ECHO, SCU and SCP per the vendor's product page; also offered as an "Echo" action in the peer configuration dialog |
| Storage | Yes | Yes | C-STORE, SCU and SCP. The enumerated SOP Classes are **not published** |
| Query/Retrieve | Yes | Yes | C-FIND, C-MOVE and C-GET, all in both roles per the product page. The supported Query/Retrieve information models are **not published** |
| Modality Worklist | No | Yes | C-FIND provider; entries are fed from HIS/RIS HL7 messages. The SOP Class is not named for this product, but the vendor's Worklist Server statement names `Modality Worklist Information Model - FIND` (`1.2.840.10008.5.1.4.31`) |
| MPPS | Not published | Not published | Neither the product page nor the configuration guide mentions Modality Performed Procedure Step |
| Storage Commitment | Not published | Not published | Not mentioned in any Sante document reviewed |
| Print Management | Referenced | Not published | Release notes mention compatibility with DICOM printers; no print SOP Class, role or film session behaviour is published |
| DICOM TLS | Yes | Yes | Separate TLS port; enabled per peer and for the server port 2 (§6) |

**What the vendor does state, and what it does not.** The service *verbs* and their roles are published; the *object* side — which SOP Classes are accepted, which transfer syntaxes are negotiated, which information models are queried — is not. A DCS is normally read for exactly that object-level detail, so this document's practical value lies in §4 (network parameters) and §6 (TLS), which are documented, plus the explicit gap list in §10.3.

## 4. Networking

### 4.1 Application Entities (AEs)

The program is configured from **Network → Network Server Setup**, which sets the AE Title and two ports. The vendor's configuration guide shows this example configuration:

| Parameter | Value in the vendor's example | Behaviour |
| --- | --- | --- |
| AE Title | `SANTESRV1` | Up to 16 characters, no white space; configurable |
| Port 1 | `11121` | Plain (non-TLS) DICOM port. Reserved for peers that are not TLS-enabled |
| Port 2 (TLS) | `11123` | TLS DICOM port. Reserved for peers that support TLS — the guide states a mixed-up use "is not possible" |
| Port value `0` | — | The port is not opened; setting port 1 to 0 effectively disables the DICOM server module |

In addition to the configured AE Title, the program derives four more AE Titles from it, used to trigger automatic media production on receipt:

| Derived AE Title | Suffix | Purpose |
| --- | --- | --- |
| `SANTESRV1_E` | `_E` | Store, then send for burning/printing to an **EPSON** robotic publisher (single connection per CD/DVD) |
| `SANTESRV1_P` | `_P` | Store, then send for burning/printing to a **PRIMERA** robotic publisher (single connection per CD/DVD) |
| `SANTESRV1_TE` | `_TE` | Delayed variant for EPSON, for scanners that send each series over a separate connection |
| `SANTESRV1_TP` | `_TP` | Delayed variant for PRIMERA, same use |

The delayed variants wait for a configurable **Delay Time** before dispatching the study; the guide's dialog shows 30 s while its text states a default of 120 s, and grouping is by Patient ID or Study Instance UID according to a combo-box setting.

### 4.2 Association Establishment Policies

| Parameter | Value | Source |
| --- | --- | --- |
| Maximum simultaneous associations accepted (SCP) | **Unlimited** — "When the program acts as a server the number of incoming connections is unlimited. That means, any number of remote clients can connect with the program and transfer files, without any limitation." | Configuration guide, *Maximum Connections* |
| Maximum outgoing associations (SCU) | Configurable — the *Maximum Outgoing Network Connections* option; the rest of the transfers are queued. Example value in the guide: 2 | Configuration guide |
| Service time-out | Configurable — "determines how long the program waits for a response from the peer. If this time passes the program interrupts the connection." Example value in the guide: 60 s | Configuration guide |
| Maximum PDU size | **Not published** for this product | — |
| Asynchronous operations (multiple outstanding transactions) | **Not published** | — |
| Implementation Class UID / Version Name | **Not published** | — |
| Application Context Name | **Not published** | — |

### 4.3 Network Services & Real-World Activities

| Real-world activity | Service | Role | Notes |
| --- | --- | --- | --- |
| Modality or workstation sends images to the archive | C-STORE | SCP | Storage; may trigger automatic burning/printing when a `_E`, `_P`, `_TE` or `_TP` AE Title is called |
| Workstation queries the archive | C-FIND | SCP | The query information models are not published |
| Workstation retrieves to itself | C-GET | SCP | Per the product page |
| Workstation retrieves to a third party | C-MOVE | SCP | Destination AE must be known to the archive |
| Archive sends images to another node | C-STORE | SCU | Used by Forwarder, Receiver and Routing Rules, and by manual send |
| Archive queries/retrieves from another node | C-FIND / C-MOVE | SCU | Peer must be entered under *Network → Network Peer Setup* |
| Connectivity check | C-ECHO | SCP and SCU | Also exposed as the *Echo* button on a configured peer |
| Modality fetches its worklist | C-FIND (MWL) | SCP | Worklist entries originate from HL7 messages received on the HL7 port |
| Peer discovery requirement | — | — | Both nodes must know each other's AE Title, IP/hostname and port, otherwise transfers fail even when C-ECHO succeeds (stated in the guide's troubleshooting section) |

### 4.4 Presentation Contexts

**Not published.** No presentation-context table, abstract-syntax list or transfer-syntax list is published for this product. The product page asserts support for "all DICOM network services" and the feature list asserts "full-featured PACS server supporting all modalities and transfer syntaxes"; that assertion is the vendor's claim and is not itemised anywhere. No inference from the claim is made here.

### 4.5 Transfer Syntax Selection

**Not published.** The release notes record two transfer-syntax-related fixes — version 4.0.4 fixed "file transfer issues affecting some files using transfer syntaxes `1.2.840.10008.1.2` and `1.2.840.10008.1.2.2`" (Implicit VR Little Endian and Explicit VR Big Endian), and version 3.1.5 "expanded the use of compression for network file transfers" — which shows those syntaxes are handled in practice. No preference order is published.

### 4.6 Configuration and Network Interfaces

| Item | Detail |
| --- | --- |
| DICOM server | *Network → Network Server Setup*: AE Title, Port 1, Port 2 (TLS), IP address (from Windows), debug mode |
| Known peers | *Network → Network Peer Setup*: AE Title, IP/hostname, port, TLS flag, plus the outgoing-connection and timeout options |
| Worklist (HL7) | *Network → Worklist Server Setup*: HL7 port (example `3001`; `0` disables), Sending Application/Facility, Send Acknowledgement, default charset, message logging |
| HTTP server | *Network → HTTP Server Setup*: web IP port (example `3000`; `0` disables), SSL certificate/key, token lifetime, ZIP content format |
| IPv4 / IPv6 | The guide documents IPv4 addressing only (IP address obtained from Windows, hostnames resolvable via hosts file or DNS) and makes no IPv6 statement |
| Firewall / NAT | The program requests a Windows firewall exception at start-up; ports must be forwarded if peers are on another subnet |
| Multi-homed hosts | The program displays only the first IP address but listens on all interfaces — stated explicitly in the guide |

## 5. Media Storage

The product is described as a "CD/DVD burning and printing server". Published behaviour:

- Studies received (or selected) can be written to CD/DVD, with automatic label printing on EPSON and PRIMERA robotic disc publishers, or on standard writers with manual burning and printing.
- The created media include **Sante DICOM Viewer Lite** for Windows and macOS.
- Since version 4.5.0 the program can create **encrypted (SHA-256) CD/DVD media**; a separate *creating encrypted media* guide is published.
- Delayed burning groups series of the same study by Patient ID or Study Instance UID.
- PDF reports can be attached to studies (since 3.1.0), and stored reports can be included with the study.

**Not published:** the DICOM Media Storage Application Profile (for example General Purpose CD-R, STD-GEN-CD, or a private profile), the File-set Creator/Updater/Reader roles, the media transfer syntaxes used when writing, and the DICOMDIR structure. Because the media are created by a burning server, an FSC role exists in practice; the profile claiming it does not.

## 6. Security Profiles

| Mechanism | Support | Detail |
| --- | --- | --- |
| DICOM TLS | Yes, since version 4.0.0 | A dedicated TLS port (Port 2) is offered separately from the plain port; TLS is also a per-peer flag |
| Certificate material | Local PEM files | `cert.pem` and `key.pem` in `C:\Sante Server DB\.Configuration Files\TLS`; the guide recommends replacing the shipped files with self-generated ones |
| Key generation guidance | OpenSSL | `openssl req -x509 -newkey rsa:4096 -keyout key.pem -out cert.pem -sha256 -days 36500 -nodes` |
| TLS protocol versions / cipher suites | **Not published** | The guide specifies RSA 4096 + SHA-256 for self-generated keys only |
| Peer certificate validation | **Not published** | No trust-store or mutual-authentication behaviour is described |
| HTTP SSL/TLS | Yes | The web server can be switched to HTTPS with a `.crt` + `.key` pair; the guide recommends HTTPS and VPN use |
| Audit trail / ATNA | **Not published** | No audit logging profile is claimed |
| De-identification | Not a PACS Server feature | Anonymization is a viewer function; the product page notes that the bundled free viewers exclude post-processing such as anonymization |
| Access control | Application-level | Web users, tokens (64-character) for patients, restrictions by Referring Physician or Institution name (since 4.3.0); this is portal access control, not a DICOM security profile |

No DICOM Security Profile (Basic/AES TLS Secure Transport, Audit Trail) is claimed by name in the vendor material, so none is claimed here.

## 7. Extensions, Specializations and Privatizations

- **Private SOP Classes:** **not published.** No private SOP Class list is available for this product.
- **Private attributes:** **not published.** No private tag block, creator ID or VR is documented.
- **Report encapsulation:** the program supports attaching PDF reports to studies and, since 4.0.2, encapsulates RTF, TXT, MP3 and M4A files in addition to PDF. The SOP Class used for this encapsulation is not named in the vendor material, although "Encapsulated PDF" support is recorded in the 3.1.0 release notes.
- **HL7-driven behaviour:** worklist content, and per the release notes "improved interoperability with HIS/RIS software", come from HL7 v2 messages; the HL7 side of the Worklist Server product is documented in the vendor's separate HL7/DICOM conformance statement.
- **Impact on interoperability:** unknown, because neither private attributes nor specialization rules are published.

## 8. Support of Extended Character Sets

**Not published for DICOM.** The only character-set statement in the Sante documentation concerns the Worklist Server's HL7 input: "The default charset of the program is UTF-8, and it can be configured by the program's administrator", and the PACS Server configuration guide shows a **Default Charset** setting of *Unicode (UTF-8)* in the Worklist HL7 setup dialog. That setting governs HL7 message decoding when a message carries no charset information.

Which DICOM Specific Character Set (0008,0005) defined terms the PACS Server accepts, stores and returns is not documented. No claim is made.

## 9. Codes and Controlled Terminology

**Not published.** The vendor documents no coding scheme, template, context group or terminology mapping for this product. Worklist attributes arrive from HL7 fields through a configurable field mapping (documented for the Worklist Server product), not through a DICOM coding scheme. Any coded content in stored objects is therefore a property of the sending modality, and storage of it is unverified by any published statement.

## 10. Annexes

### Annex A — Network Parameter Quick Reference

Values below are the vendor's dialog examples, not fixed defaults. Only the AE Title rules and the port-2-is-TLS rule are normative in the vendor text.

| Parameter | Example in vendor guide | Configurable | Notes |
| --- | --- | --- | --- |
| DICOM AE Title | `SANTESRV1` | Yes | ≤ 16 characters, case-sensitive, no spaces |
| Derived AE Titles | `SANTESRV1_E`, `_P`, `_TE`, `_TP` | Automatic | Trigger EPSON/PRIMERA burning on receipt; delayed variants wait for a timeout |
| Plain DICOM port | `11121` | Yes | Port 1; `0` disables |
| TLS DICOM port | `11123` | Yes | Port 2; TLS peers only |
| Peer entry | `SANTE1`, `127.0.0.1`, `11113`, TLS Yes | Yes | Stored in the peer list with the `_P`/`_E`/`_TE`/`_TP` names in the same list |
| Max outgoing connections | `2` | Yes | Queue for the remainder |
| Service timeout | `60` s | Yes | Connection interrupted on expiry |
| HL7 port (worklist) | `3001` | Yes | `0` disables the worklist module |
| HTTP port (web) | `3000` | Yes | Must be forwarded by the router; `0` disables |
| TLS files | `cert.pem`, `key.pem` | Yes | `C:\Sante Server DB\.Configuration Files\TLS` |
| Delayed-burn timeout | 30 s shown; 120 s stated as default | Yes | Grouping by Patient ID or Study UID |

### Annex B — Related Vendor Document (different product)

Santesoft publishes a conformance statement for **Sante Worklist Server** (HL7 And DICOM Conformance Statement, dated 27 September 2024). It is **not** a statement for Sante PACS Server, and its values must not be read as PACS Server values. It is summarised here only because the PACS Server's Worklist module has the same vendor and the same C-FIND provider role:

| Item | Value in the Worklist Server statement |
| --- | --- |
| DICOM service | Modality Worklist Information Model - FIND |
| SOP Class UID | `1.2.840.10008.5.1.4.31` |
| Transfer syntax | Implicit VR Little Endian (`1.2.840.10008.1.2`) |
| Max PDU size | 16384 bytes |
| AE Title | `SANTEWL1` (configurable) |
| Port | 787 (default, configurable) |
| Status codes returned | `0x0000`, `0xA700`, `0xA900`, `0xC000` |
| HL7 input | ORM^O01 (NW / XO / SC / CA), MLLP over TCP, default charset UTF-8 |

Whether the PACS Server's embedded Worklist module uses the same transfer syntax, PDU size, port or status codes is not stated anywhere and is not asserted here.

### Annex C — Consolidated Evidence Gaps

The following items, all normally present in a DCS, are not available from any official Sante document for this product:

1. Enumerated Storage SOP Classes (accepted and sent) and their conformance levels.
2. Enumerated Query/Retrieve information models (Patient Root, Study Root, patient/study only) and the query keys supported.
3. Enumerated transfer syntaxes, and the selection/preference order.
4. Maximum PDU size, asynchronous-operation support, Implementation Class UID and Version Name, Application Context.
5. MPPS and Storage Commitment support, in either role.
6. Print Management SOP Classes and film session behaviour, despite printer compatibility being mentioned in release notes.
7. DICOM Media Storage Application Profile for the CD/DVD output.
8. DICOM Specific Character Set support.
9. Private SOP Classes and private attributes.
10. Storage Commitment, audit trail and any DICOM Security Profile claim.

Obtaining items 1–9 requires a written statement from Santesoft, or field verification against an installed 4.6.4 system (for example a DICOM association log from a test node, or a `storescu`/`findscu` sweep against Port 1).

### Annex D — Sources

| Content | Source URL | Retrieved |
| --- | --- | --- |
| Product description, modules, supported services, features | <https://www.santesoft.com/win/sante-pacs-server/sante-pacs-server.html> | 2026-12-20 |
| Version 4.6.4 and release date 17 December 2026 | <https://www.santesoft.com/win/sante-pacs-server/download.html> | 2026-12-20 |
| Feature history (TLS in 4.0.0, encrypted media in 4.5.0, transfer-syntax fixes in 4.0.4, report encapsulation, printer support) | <https://www.santesoft.com/win/sante-pacs-server/whats_new.html> | 2026-12-20 |
| AE Title rules, two-port model, `_E`/`_P`/`_TE`/`_TP` AE Titles, peer setup, connection limits, timeout, TLS files, HL7 and HTTP configuration, troubleshooting | <https://www.santesoft.com/win/sante-pacs-server/user_guides/configuration.pdf> (Sante PACS Server — Network Configuration Guide, © 2023) | 2026-12-20 |
| Related product conformance statement (Worklist Server, not this product) | <https://www.santesoft.com/win/sante-worklist-server/swls_conformance_statement.pdf> | 2026-12-20 |

Document generated on 2026-12-20. Revision history: 1.0 — initial issue for Sante PACS Server 4.6.4, limited to what the vendor publishes.
