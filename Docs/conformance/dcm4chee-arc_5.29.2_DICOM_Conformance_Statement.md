# DICOM Conformance Statement

**Product / Commercial Name(s):** dcm4che DICOM Archive 5 (dcm4chee-arc-light), with the dcm4che DICOM toolkit

**Version(s) & Optional Features:** 5.29.2. Optional features described here: DIMSE storage, query/retrieve, workflow (MPPS, Storage Commitment, UPS), DICOMweb (STOW-RS, QIDO-RS, WADO-RS, WADO-URI, WADO-WS), UPS-RS, IAN, TLS. Deployment platform: WildFly with a relational database and an LDAP configuration backend.

**Document Date:** 2026-12-20

**Document Revision:** 1.0

**Manufacturer / Vendor:** dcm4che.org

> **Basis of this document.** Content is taken from the official *DICOM Conformance Statement — dcm4che DICOM Archive 5* published by dcm4che.org (<https://dcm4chee-arc-cs.readthedocs.io/>), retrieved 2026-12-20. The published document is versioned 5.36 (dated Nov 06, 2026); its revision history records **5.29.2 (Jan 2, 2023)** as the last revision that updated the supported storage SOP Classes and transfer syntaxes, which is the revision this statement is issued for. Where the official statement is silent, this document says so instead of filling the gap.

## 1. Overview

### 1.1 Intended Use & Summary

Verbatim from the official statement:

> dcm4che DICOM Archive 5 is a networked computer system used for archiving DICOM objects. It allows external systems to send DICOM objects to it for permanent storage, retrieve information about such objects, and retrieve the DICOM objects themselves.

It is a PACS/archive: a storage provider for modalities and workstations, a query/retrieve provider for viewers, a workflow provider (Modality Worklist, MPPS, UPS) and a DICOMweb server. It also acts as a client — sending images on C-MOVE/C-GET, forwarding MPPS, sending Storage Commitment notifications and Instance Availability Notifications.

### 1.2 Supported Roles

| Role class | Support | Detail |
| --- | --- | --- |
| Network SCP (provider) | Yes | Verification, Storage, Storage Commitment (push), Query/Retrieve (FIND, MOVE, GET), Modality Worklist, MPPS, UPS (push/pull/watch/event) |
| Network SCU (user) | Yes | Verification, Storage (for C-MOVE/C-GET fulfilment and notifications), Query/Retrieve (FIND, MOVE), MPPS forwarding, Storage Commitment notifications, IAN |
| Media services (FSC / FSU / FSR) | **No** | "dcm4che DICOM Archive 5 does not support Media Storage" (§5) |
| Web services | Yes | STOW-RS, QIDO-RS, WADO-RS, WADO-URI, WADO-WS, UPS-RS |

### 1.3 Conformance Claim

The product provides **Standard Conformance** to the SOP Classes listed in Annex A, using the network services summarised in §3. The official statement follows the structure of DICOM PS3.2 and states the standard caveats for integrators, including that the statement "should be read and understood in conjunction with the DICOM Standard", that DICOM conformance "does not guarantee interoperability", and that test procedures must validate interoperability for the specific facility. IHE Integration Profile support is declared separately in the product's IHE Integration Statement.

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
10. [Annexes](#10-annexes) — A. SOP Classes · B. Transfer Syntaxes · C. Service inventory · D. Sources

## 3. Conformance Statement Summary

| Service / Function | SCU (User) | SCP (Provider) | Notes / Profiles |
| --- | :-: | :-: | --- |
| Verification | Yes | Yes | C-ECHO, `1.2.840.10008.1.1`, in the Storage and Query/Retrieve AEs |
| Storage | Yes | Yes | C-STORE, 193 standard storage SOP Classes with published UIDs plus 58 private ones; Annex A |
| Query/Retrieve | Yes | Yes | FIND and MOVE both roles; GET **provider only** (SCU = No); Patient Root and Study Root |
| Modality Worklist | No | Yes | C-FIND on `1.2.840.10008.5.1.4.31`, provider only |
| MPPS | Yes | Yes | N-CREATE / N-SET, provider; MPPS forwarding as SCU |
| Storage Commitment | Yes | Yes | Push Model `1.2.840.10008.1.20.1`; notifications sent over a **new** association |
| Instance Availability Notification | Yes | No | IAN as SCU only |
| UPS (DIMSE) | No | Yes | Push, Pull, Watch and Event SOP Classes, provider only |
| DICOMweb | No (except WADO-RS metadata) | Yes | STOW-RS, QIDO-RS (patients/studies/series/instances), WADO-RS, WADO-URI, WADO-WS; Annex C |
| UPS-RS | No | Yes | 13 RESTful transactions, provider only; Annex C |

**Scope note.** Storage SCU is used when the archive fulfils C-MOVE/C-GET requests to a peer and when it sends Storage Commitment notifications; it is not a general-purpose image sender for arbitrary destinations.

## 4. Networking

### 4.1 Application Entities (AEs)

The archive ships a set of Application Entities on its default device (`dcm4chee-arc`). Per the official documentation, version 5.29.1 and higher provides: `AS_RECEIVED`, `DCM4CHEE`, `IOCM_REGULAR_USE`, `IOCM_EXPIRED`, `IOCM_QUALITY`, `IOCM_PAT_SAFETY`, `IOCM_WRONG_MWL`, `WORKLIST`. AEs may be cloned, renamed or added; each AE is bound to a network connection and carries its own transfer capabilities and archive extension.

| Parameter | Value | Source |
| --- | --- | --- |
| AE Titles | `DCM4CHEE` (general archive AE) plus the IOCM, `AS_RECEIVED` and `WORKLIST` AEs; configurable, cloneable | Wiki: AE Title(s) of the Archive |
| DICOM listening port | `11112` — the archive's DIMSE listener started on deployment | Installation guide (start-up log: `Start TCP Listener on /0.0.0.0:11112`) |
| Other TCP listeners | `2575`, `12575` and `2762` are started by the deployed archive | Installation guide (start-up log) |
| HTTP endpoint | `8080` — web UI (`/dcm4chee-arc/ui2`) and RESTful/DICOMweb services | Installation guide |
| Maximum simultaneous associations (SCP) | **No maximum limit**, configurable | §4.2.1.2.2 |
| Maximum simultaneous associations initiated | 5 for Storage Commitment notifications; unlimited for Query/Retrieve | §4.2.1.2.2, §4.2.2.2.2 |
| Device name | `dcm4chee-arc` by default, overridable with the system property `dcm4chee-arc.DeviceName` | Installation guide |

### 4.2 Association Establishment Policies

| Parameter | Value | Source |
| --- | --- | --- |
| Application Context Name | `1.2.840.10008.3.1.1.1` (DICOM 3.0), always accepted and proposed | §4.2.1.2.1 |
| Implementation Class UID | `1.2.40.0.13.1.3` — identical for all AEs | §4.2.1.2.4 |
| Implementation Version Name | `dcm4che-5.xx.yy`, updated with each release, identical for all AEs | §4.2.1.2.4 |
| Asynchronous nature | Multiple outstanding transactions per association; maximum configurable, unlimited by default | §4.2.1.2.3 |
| Maximum PDU size | **Not specified** by the conformance statement | — |
| Access control at association level | Associations can be restricted to certain hosts (TCP/IP address) and/or AE Titles | §4.2.1.4.1.1 |
| Storage Commitment N-ACTION caching | Requests referencing instances not yet received are **not** cached and not committed | §4.2.1.3.1.3 |

### 4.3 Network Services & Real-World Activities

| Real-world activity | AE | Service | Role |
| --- | --- | --- | --- |
| Receive images and Storage Commitment requests | Storage AE | C-STORE, N-ACTION, C-ECHO | SCP |
| Send Storage Commitment notification | Storage AE | N-EVENT-REPORT over a **new** association | SCU |
| Handle query and retrieval requests | Query/Retrieve AE | C-FIND, C-MOVE, C-GET | SCP |
| Send images requested by an external peer | Query/Retrieve AE | C-STORE (to the C-MOVE destination or the C-GET requester) | SCU |
| Forward Modality Performed Procedure | Workflow AE | MPPS N-CREATE/N-SET | SCU |
| Send Instance Available Notification | Workflow AE | N-CREATE on IAN | SCU |
| Modality Worklist / MPPS / UPS provision | Workflow AE | C-FIND, N-CREATE/N-SET, UPS | SCP |
| Store / search / retrieve over HTTP | DICOMweb | STOW-RS, QIDO-RS, WADO-RS/URI/WS, UPS-RS | SCP |

**Storage behaviour (SCP).** Level 2 (Full) conformance: the original DICOM data is retained in DICOM Part 10 compliant files, and all private and SOP Class Extended Elements are maintained in those files. A subset of elements is copied to the database to serve queries. Duplicate SOP Instances are handled by a configurable **Overwrite Policy** (`NEVER`, `ALWAYS`, `SAME_SOURCE` — default, `SAME_SERIES`, `SAME_SOURCE_AND_SERIES`), and attribute conflicts by a per-entity **Attribute Update Policy** (`NONE`, `SUPPLEMENT` — default, `MERGE`, …). Failure to store returns a failure status; there is no limit on the number of instances or data volume per association.

**Storage Commitment (SCP).** Only accepts N-ACTION from configured AE Titles; verifies each SOP Instance exists and that a recomputed checksum matches the value stored on receipt; commits only to instances that pass; sends the N-EVENT-REPORT over a new association, with a configurable number of retries and retry interval.

### 4.4 Presentation Contexts

Presentation contexts are per AE and per SOP Class. Defaults published in the statement:

- **Proposed (SCU), Storage AE:** Storage Commitment Push Model, with **Implicit VR Little Endian only** by default; the proposed transfer syntax list is configurable.
- **Accepted (SCP), Storage AE:** Verification and Storage Commitment with Implicit VR LE; image, video, SR and other storage SOP Classes with the transfer syntax groups of Annex B.
- **Proposed (SCU), Query/Retrieve AE:** Verification, Study Root FIND, Study Root MOVE and the supported storage SOP Classes.

When several transfer syntaxes are proposed per presentation context, the preference order is the order in the proposed presentation context.

### 4.5 Transfer Syntaxes

See Annex B: 14 for image storage, 18 for video storage, 3 for SR storage and 2 for other storage SOP Classes. The accepted abstract syntax list and the accepted transfer syntax list are both configurable.

### 4.6 Configuration

DICOM configuration (device, connections, AEs, transfer capabilities, archive extensions) is held in an LDAP backend or a local configuration source, and is normally edited through the archive UI under *Menu → Configuration*. AE Titles, ports, TLS ports, keystores and per-AE transfer capabilities are therefore deployment data, not fixed product constants. HTTP POST size limits are a WildFly (Undertow) setting and must be raised for large STOW-RS uploads.

## 5. Media Storage

**Not supported.** Verbatim: "dcm4che DICOM Archive 5 does not support Media Storage". No DICOM Media Storage application profile, and no FSC/FSU/FSR service, is claimed.

## 6. Security Profiles

| Profile | Support | Detail |
| --- | --- | --- |
| Basic TLS Secure Transport Connection Profile (PS3.15 B.1) | Yes | DIMSE, HL7 v2 and HTTP connections can be secured by TLS |
| AES TLS Secure Transport Connection Profile (PS3.15 B.3) | Yes | In addition to the two profile cipher suites (`TLS_RSA_WITH_AES_128_CBC_SHA`, `TLS_RSA_WITH_3DES_EDE_CBC_SHA`), other cipher suites may be configured |
| TLS versions | Configurable | TLS 1.0, 1.1 and 1.2 enabled by default, TLS 1.2 preferred |
| Key material | Local keystore | Private key + certificate in PKCS12 or JKS; trusted CA certificates in a JKS keystore or in the LDAP configuration server |
| Basic Network Address Management Profile (PS3.15 F.1) | Yes | DHCP client and DNS client actors |
| Basic Time Synchronization Profile (PS3.15 G.1) | Yes | NTP client actor |
| Application Configuration Management Profile (PS3.15 H.1) | Yes | LDAP client actor |
| Audit Trail Message Format Profile (PS3.15 A.5) | Yes | Audit messages for Begin Transferring DICOM Instances, DICOM Instances Transferred, DICOM Instances Accessed, DICOM Study Deleted and Patient Record |

No user-identity or attribute-confidentiality profile is declared in the official statement.

## 7. Extensions, Specializations and Privatizations

- **Private SOP Classes:** 58 are declared for storage, all in both roles — vendor-specific storage classes such as the Fuji CR, GE, Philips, Siemens, Agfa, ERAD, PMOD, TomTec and PixelMed objects. The complete list is in Annex A.2.
- **Private attributes:** the statement declares no private data elements created by the archive itself. Private elements received from modalities are preserved unchanged in the stored DICOM Part 10 files (Level 2 full conformance).
- **Specializations:** vendor-specific attribute coercion and HL7 field mapping are performed by configurable XSLT stylesheets shipped as vendor data (`vendor-data.zip`); they transform content but add no private SOP Class.
- **Impact on interoperability:** private SOP Classes can only be exchanged with peers that declare the same classes; the archive treats them as opaque storage objects.

## 8. Support of Extended Character Sets

"dcm4che DICOM Archive 5 supports all extended character sets defined in the DICOM 2017 standard, including single-byte and multi-byte character sets as well as code extension techniques using ISO 2022 escapes in DICOM messages." Support covers decoding and displaying names and strings from received instances and from the local database. HL7 v2 escape sequences supporting multiple character sets are **not** supported.

Supported Specific Character Set (0008,0005) defined terms include `ISO_IR 100`, `ISO_IR 101`, `ISO_IR 109`, `ISO_IR 110`, `ISO_IR 144`, `ISO_IR 127`, `ISO_IR 126`, `ISO_IR 138`, `ISO_IR 148`, `ISO_IR 13`, `ISO_IR 166`, `ISO 2022 IR 6/100/101/109/110/144/127/126/138/148/13/166/87/159/149/58`, `ISO_IR 192` (UTF-8), `GB18030` and `GBK`.

## 9. Codes and Controlled Terminology

**Not specified.** The official conformance statement defines no coding scheme, template, context group or terminology mapping, and makes no claim about creating coded content. Coded sequences present in received objects are stored and returned as received (Level 2 full conformance); any terminology consistency is therefore a property of the sending system, not of the archive.

## 10. Annexes

### Annex A — Supported SOP Classes

**A.1 Storage SOP Classes with published UIDs (193)** — from the Storage AE specification table; "These are the default SOP Classes supported. By altering the configuration it is possible to support additional or fewer SOP Classes."

| SOP Class Name | SOP Class UID | SCU | SCP |
| --- | --- | :-: | :-: |
| Verification SOP Class | `1.2.840.10008.1.1` | Yes | Yes |
| Storage Commitment Push Model SOP Class | `1.2.840.10008.1.20.1` | No | Yes |
| Computed Radiography Image Storage | `1.2.840.10008.5.1.4.1.1.1` | No | Yes |
| Confocal Microscopy Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.8` | No | Yes |
| Confocal Microscopy Tiled Pyramidal Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.9` | No | Yes |
| CT Image Storage | `1.2.840.10008.5.1.4.1.1.2` | No | Yes |
| CT Image Storage - For Processing SCP | `1.2.840.10008.5.1.4.1.1.2.3` | No | Yes |
| Digital X-Ray Image Storage - For Presentation | `1.2.840.10008.5.1.4.1.1.1.1` | No | Yes |
| Digital X-Ray Image Storage - For Processing | `1.2.840.10008.5.1.4.1.1.1.1.1` | No | Yes |
| Digital Mammography X-Ray Image Storage - For Presentation | `1.2.840.10008.5.1.4.1.1.1.2` | No | Yes |
| Digital Mammography X-Ray Image Storage - For Processing | `1.2.840.10008.5.1.4.1.1.1.2.1` | No | Yes |
| Digital Intra-Oral X-Ray Image Storage - For Presentation | `1.2.840.10008.5.1.4.1.1.1.3` | No | Yes |
| Digital Intra-Oral X-Ray Image Storage - For Processing | `1.2.840.10008.5.1.4.1.1.1.3.1` | No | Yes |
| Enhanced CT Image Storage | `1.2.840.10008.5.1.4.1.1.2.1` | No | Yes |
| Enhanced CT Image Storage - For Processing SCP | `1.2.840.10008.5.1.4.1.1.2.4` | No | Yes |
| Enhanced MR Image Storage | `1.2.840.10008.5.1.4.1.1.4.1` | No | Yes |
| Enhanced MR Color Image Storage | `1.2.840.10008.5.1.4.1.1.4.3` | No | Yes |
| Enhanced US Volume Storage | `1.2.840.10008.5.1.4.1.1.6.2` | No | Yes |
| Enhanced XA Image Storage | `1.2.840.10008.5.1.4.1.1.12.1.1` | No | Yes |
| Enhanced XRF Image Storage | `1.2.840.10008.5.1.4.1.1.12.2.1` | No | Yes |
| Breast Projection X-Ray Image Storage - For Presentation | `1.2.840.10008.5.1.4.1.1.13.1.4` | No | Yes |
| Breast Projection X-Ray Image Storage - For Processing | `1.2.840.10008.5.1.4.1.1.13.1.5` | No | Yes |
| Breast Tomosynthesis Image Storage | `1.2.840.10008.5.1.4.1.1.13.1.3` | No | Yes |
| Corneal Topography Map Storage | `1.2.840.10008.5.1.4.1.1.82.1` | No | Yes |
| Dermoscopic Photography Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.7` | No | Yes |
| Enhanced Continuous RT Image Storage | `1.2.840.10008.5.1.4.1.1.481.24` | No | Yes |
| Enhanced PET Image Storage | `1.2.840.10008.5.1.4.1.1.130` | No | Yes |
| Enhanced RT Image Storage | `1.2.840.10008.5.1.4.1.1.481.23` | No | Yes |
| Intravascular Optical Coherence Tomography Image Storage - For Presentation | `1.2.840.10008.5.1.4.1.1.14.1` | No | Yes |
| Intravascular Optical Coherence Tomography Image Storage - For Processing | `1.2.840.10008.5.1.4.1.1.14.2` | No | Yes |
| Legacy Converted Enhanced CT Image Storage | `1.2.840.10008.5.1.4.1.1.2.2` | No | Yes |
| Legacy Converted Enhanced CT Image Storage - For Processing SCP | `1.2.840.10008.5.1.4.1.1.2.5` | No | Yes |
| Legacy Converted Enhanced MR Image Storage | `1.2.840.10008.5.1.4.1.1.4.4` | No | Yes |
| Legacy Converted Enhanced PET Image Storage | `1.2.840.10008.5.1.4.1.1.128.1` | No | Yes |
| MR Image Storage | `1.2.840.10008.5.1.4.1.1.4` | No | Yes |
| Multi-frame Grayscale Byte Secondary Capture Image Storage | `1.2.840.10008.5.1.4.1.1.7.2` | No | Yes |
| Multi-frame Grayscale Word Secondary Capture Image Storage | `1.2.840.10008.5.1.4.1.1.7.3` | No | Yes |
| Multi-frame True Color Secondary Capture Image Storage | `1.2.840.10008.5.1.4.1.1.7.4` | No | Yes |
| Nuclear Medicine Image Storage | `1.2.840.10008.5.1.4.1.1.20` | No | Yes |
| Nuclear Medicine Image Storage (Retired) | `1.2.840.10008.5.1.4.1.1.5` | No | Yes |
| Ophthalmic Optical Coherence Tomography En Face Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.5.7` | No | Yes |
| Ophthalmic Optical Coherence Tomography B-scan Volume Analysis Storage | `1.2.840.10008.5.1.4.1.1.77.1.5.8` | No | Yes |
| Ophthalmic Photography 8 Bit Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.5.1` | No | Yes |
| Ophthalmic Photography 16 Bit Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.5.2` | No | Yes |
| Ophthalmic Thickness Map Storage | `1.2.840.10008.5.1.4.1.1.81.1` | No | Yes |
| Ophthalmic Tomography Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.5.4` | No | Yes |
| Photoacoustic Image Storage | `1.2.840.10008.5.1.4.1.1.6.3` | No | Yes |
| Positron Emission Tomography Image Storage | `1.2.840.10008.5.1.4.1.1.128` | No | Yes |
| RT Image Storage | `1.2.840.10008.5.1.4.1.1.481.1` | No | Yes |
| Secondary Capture Image Storage | `1.2.840.10008.5.1.4.1.1.7` | No | Yes |
| Ultrasound Image Storage (Retired) | `1.2.840.10008.5.1.4.1.1.6` | No | Yes |
| Ultrasound Image Storage | `1.2.840.10008.5.1.4.1.1.6.1` | No | Yes |
| Ultrasound Multi-frame Image Storage (Retired) | `1.2.840.10008.5.1.4.1.1.3` | No | Yes |
| Ultrasound Multi-frame Image Storage | `1.2.840.10008.5.1.4.1.1.3.1` | No | Yes |
| VL Endoscopic Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.1` | No | Yes |
| VL Image Storage - Trial (Retired) | `1.2.840.10008.5.1.4.1.1.77.1` | No | Yes |
| VL Microscopic Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.2` | No | Yes |
| VL Multi-frame Image Storage - Trial (Retired) | `1.2.840.10008.5.1.4.1.1.77.2` | No | Yes |
| VL Photographic Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.4` | No | Yes |
| VL Slide-Coordinates Microscopic Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.3` | No | Yes |
| VL Whole Slide Microscopy Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.6` | No | Yes |
| Wide Field Ophthalmic Photography Stereographic Projection Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.5.5` | No | Yes |
| Wide Field Ophthalmic Photography 3D Coordinates Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.5.6` | No | Yes |
| X-Ray 3D Angiographic Image Storage | `1.2.840.10008.5.1.4.1.1.13.1.1` | No | Yes |
| X-Ray 3D Craniofacial Image Storage | `1.2.840.10008.5.1.4.1.1.13.1.2` | No | Yes |
| X-Ray Angiographic Bi-Plane Image Storage (Retired) | `1.2.840.10008.5.1.4.1.1.12.3` | No | Yes |
| X-Ray Angiographic Image Storage | `1.2.840.10008.5.1.4.1.1.12.1` | No | Yes |
| X-Ray Radiofluoroscopic Image Storage | `1.2.840.10008.5.1.4.1.1.12.2` | No | Yes |
| Video Endoscopic Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.1.1` | No | Yes |
| Video Microscopic Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.2.1` | No | Yes |
| Video Photographic Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.4.1` | No | Yes |
| Acquisition Context SR Storage | `1.2.840.10008.5.1.4.1.1.88.71` | No | Yes |
| Basic Text SR Storage | `1.2.840.10008.5.1.4.1.1.88.11` | No | Yes |
| Chest CAD SR Storage | `1.2.840.10008.5.1.4.1.1.88.65` | No | Yes |
| Colon CAD SR Storage | `1.2.840.10008.5.1.4.1.1.88.69` | No | Yes |
| Comprehensive 3D SR Storage | `1.2.840.10008.5.1.4.1.1.88.34` | No | Yes |
| Comprehensive SR Storage | `1.2.840.10008.5.1.4.1.1.88.33` | No | Yes |
| Enhanced SR Storage | `1.2.840.10008.5.1.4.1.1.88.22` | No | Yes |
| Enhanced X-Ray Radiation Dose SR Storage | `1.2.840.10008.5.1.4.1.1.88.76` | No | Yes |
| Extensible SR Storage | `1.2.840.10008.5.1.4.1.1.88.35` | No | Yes |
| Implantation Plan SR Storage | `1.2.840.10008.5.1.4.1.1.88.70` | No | Yes |
| Key Object Selection Document Storage | `1.2.840.10008.5.1.4.1.1.88.59` | No | Yes |
| Macular Grid Thickness and Volume Report Storage | `1.2.840.10008.5.1.4.1.1.79.1` | No | Yes |
| Mammography CAD SR Storage | `1.2.840.10008.5.1.4.1.1.88.50` | No | Yes |
| Patient Radiation Dose SR Storage | `1.2.840.10008.5.1.4.1.1.88.73` | No | Yes |
| Performed Imaging Agent Administration SR Storage | `1.2.840.10008.5.1.4.1.1.88.75` | No | Yes |
| Planned Imaging Agent Administration SR Storage | `1.2.840.10008.5.1.4.1.1.88.74` | No | Yes |
| Procedure Log Storage | `1.2.840.10008.5.1.4.1.1.88.40` | No | Yes |
| Radiopharmaceutical Radiation Dose SR Storage | `1.2.840.10008.5.1.4.1.1.88.68` | No | Yes |
| Simplified Adult Echo SR Storage | `1.2.840.10008.5.1.4.1.1.88.72` | No | Yes |
| Spectacle Prescription Report Storage | `1.2.840.10008.5.1.4.1.1.78.6` | No | Yes |
| X-Ray Radiation Dose SR Storage | `1.2.840.10008.5.1.4.1.1.88.67` | No | Yes |
| 12-lead ECG Waveform Storage | `1.2.840.10008.5.1.4.1.1.9.1.1` | No | Yes |
| Advanced Blending Presentation State Storage | `1.2.840.10008.5.1.4.1.1.11.8` | No | Yes |
| Ambulatory ECG Waveform Storage | `1.2.840.10008.5.1.4.1.1.9.1.3` | No | Yes |
| Arterial Pulse Waveform Storage | `1.2.840.10008.5.1.4.1.1.9.5.1` | No | Yes |
| Audio SR Storage Trial (Retired) | `1.2.840.10008.5.1.4.1.1.88.2` | No | Yes |
| Autorefraction Measurements Storage | `1.2.840.10008.5.1.4.1.1.78.2` | No | Yes |
| Basic Voice Audio Waveform Storage | `1.2.840.10008.5.1.4.1.1.9.4.1` | No | Yes |
| Basic Structured Display Storage | `1.2.840.10008.5.1.4.1.1.131` | No | Yes |
| Body Position Waveform Storage | `1.2.840.10008.5.1.4.1.1.9.8.1` | No | Yes |
| Blending Softcopy Presentation State Storage SOP Class | `1.2.840.10008.5.1.4.1.1.11.4` | No | Yes |
| C-Arm Photon-Electron Radiation Record Storage | `1.2.840.10008.5.1.4.1.1.481.19` | No | Yes |
| C-Arm Photon-Electron Radiation Storage | `1.2.840.10008.5.1.4.1.1.481.13` | No | Yes |
| Cardiac Electrophysiology Waveform Storage | `1.2.840.10008.5.1.4.1.1.9.3.1` | No | Yes |
| Color Softcopy Presentation State Storage SOP Class | `1.2.840.10008.5.1.4.1.1.11.2` | No | Yes |
| Compositing Planar MPR Volumetric Presentation State Storage | `1.2.840.10008.5.1.4.1.1.11.7` | No | Yes |
| Comprehensive SR Storage Trial (Retired) | `1.2.840.10008.5.1.4.1.1.88.4` | No | Yes |
| Content Assessment Results Storage | `1.2.840.10008.5.1.4.1.1.90.1` | No | Yes |
| CT Performed Procedure Protocol Storage | `1.2.840.10008.5.1.4.1.1.200.2` | No | Yes |
| Deformable Spatial Registration Storage | `1.2.840.10008.5.1.4.1.1.66.3` | No | Yes |
| Detail SR Storage Trial (Retired) | `1.2.840.10008.5.1.4.1.1.88.3` | No | Yes |
| Electromyogram Waveform Storage | `1.2.840.10008.5.1.4.1.1.9.7.2` | No | Yes |
| Electrooculogram Waveform Storage | `1.2.840.10008.5.1.4.1.1.9.7.3` | No | Yes |
| Encapsulated CDA Storage | `1.2.840.10008.5.1.4.1.1.104.2` | No | Yes |
| Encapsulated MTL Storage | `1.2.840.10008.5.1.4.1.1.104.5` | No | Yes |
| Encapsulated OBJ Storage | `1.2.840.10008.5.1.4.1.1.104.4` | No | Yes |
| Encapsulated PDF Storage | `1.2.840.10008.5.1.4.1.1.104.1` | No | Yes |
| Encapsulated STL Storage | `1.2.840.10008.5.1.4.1.1.104.3` | No | Yes |
| General 32-bit ECG Waveform Storage | `1.2.840.10008.5.1.4.1.1.9.1.4` | No | Yes |
| General Audio Waveform Storage | `1.2.840.10008.5.1.4.1.1.9.4.2` | No | Yes |
| General ECG Waveform Storage | `1.2.840.10008.5.1.4.1.1.9.1.2` | No | Yes |
| Grayscale Planar MPR Volumetric Presentation State Storage | `1.2.840.10008.5.1.4.1.1.11.6` | No | Yes |
| Grayscale Softcopy Presentation State Storage SOP Class | `1.2.840.10008.5.1.4.1.1.11.1` | No | Yes |
| Hardcopy Color Image Storage SOP Class (Retired) | `1.2.840.10008.5.1.1.30` | No | Yes |
| Hardcopy Grayscale Image Storage SOP Class (Retired) | `1.2.840.10008.5.1.1.29` | No | Yes |
| Height Map Segmentation Storage | `1.2.840.10008.5.1.4.1.1.66.8` | No | Yes |
| Hemodynamic Waveform Storage | `1.2.840.10008.5.1.4.1.1.9.2.1` | No | Yes |
| Intraocular Lens Calculations Storage | `1.2.840.10008.5.1.4.1.1.78.8` | No | Yes |
| Keratometry Measurements Storage | `1.2.840.10008.5.1.4.1.1.78.3` | No | Yes |
| Label Map Segmentation Storage | `1.2.840.10008.5.1.4.1.1.66.7` | No | Yes |
| Lensometry Measurements Storage | `1.2.840.10008.5.1.4.1.1.78.1` | No | Yes |
| MR Spectroscopy Storage | `1.2.840.10008.5.1.4.1.1.4.2` | No | Yes |
| Microscopy Bulk Simple Annotations Storage | `1.2.840.10008.5.1.4.1.1.91.1` | No | Yes |
| Multi-channel Respiratory Waveform Storage | `1.2.840.10008.5.1.4.1.1.9.6.2` | No | Yes |
| Multi-frame Single Bit Secondary Capture Image Storage | `1.2.840.10008.5.1.4.1.1.7.1` | No | Yes |
| Multiple Volume Rendering Volumetric Presentation State Storage | `1.2.840.10008.5.1.4.1.1.11.11` | No | Yes |
| Ophthalmic Axial Measurements Storage | `1.2.840.10008.5.1.4.1.1.78.7` | No | Yes |
| Ophthalmic Visual Field Static Perimetry Measurements Storage | `1.2.840.10008.5.1.4.1.1.80.1` | No | Yes |
| Parametric Map Storage | `1.2.840.10008.5.1.4.1.1.30` | No | Yes |
| Pseudo-Color Softcopy Presentation State Storage SOP Class | `1.2.840.10008.5.1.4.1.1.11.3` | No | Yes |
| Raw Data Storage | `1.2.840.10008.5.1.4.1.1.66` | No | Yes |
| Real World Value Mapping Storage | `1.2.840.10008.5.1.4.1.1.67` | No | Yes |
| Respiratory Waveform Storage | `1.2.840.10008.5.1.4.1.1.9.6.1` | No | Yes |
| Robotic-Arm Radiation Storage | `1.2.840.10008.5.1.4.1.1.481.15` | No | Yes |
| Robotic Radiation Record Storage | `1.2.840.10008.5.1.4.1.1.481.20` | No | Yes |
| Routine Scalp Electroencephalogram Waveform Storage | `1.2.840.10008.5.1.4.1.1.9.7.1` | No | Yes |
| RT Beams Delivery Instruction Storage | `1.2.840.10008.5.1.4.34.7` | No | Yes |
| RT Beams Treatment Record Storage | `1.2.840.10008.5.1.4.1.1.481.4` | No | Yes |
| RT Brachy Application Setup Delivery Instruction Storage | `1.2.840.10008.5.1.4.34.10` | No | Yes |
| RT Brachy Treatment Record Storage | `1.2.840.10008.5.1.4.1.1.481.6` | No | Yes |
| RT Dose Storage | `1.2.840.10008.5.1.4.1.1.481.2` | No | Yes |
| RT Ion Beams Treatment Record Storage | `1.2.840.10008.5.1.4.1.1.481.9` | No | Yes |
| RT Ion Plan Storage | `1.2.840.10008.5.1.4.1.1.481.8` | No | Yes |
| RT Patient Position Acquisition Instruction Storage | `1.2.840.10008.5.1.4.1.1.481.25` | No | Yes |
| RT Physician Intent Storage | `1.2.840.10008.5.1.4.1.1.481.10` | No | Yes |
| RT Plan Storage | `1.2.840.10008.5.1.4.1.1.481.5` | No | Yes |
| RT Radiation Record Set Storage | `1.2.840.10008.5.1.4.1.1.481.16` | No | Yes |
| RT Radiation Salvage Record Storage | `1.2.840.10008.5.1.4.1.1.481.17` | No | Yes |
| RT Radiation Set Delivery Instruction Storage | `1.2.840.10008.5.1.4.1.1.481.21` | No | Yes |
| RT Radiation Set Storage | `1.2.840.10008.5.1.4.1.1.481.12` | No | Yes |
| RT Segment Annotation Storage | `1.2.840.10008.5.1.4.1.1.481.11` | No | Yes |
| RT Structure Set Storage | `1.2.840.10008.5.1.4.1.1.481.3` | No | Yes |
| RT Treatment Preparation Storage | `1.2.840.10008.5.1.4.1.1.481.22` | No | Yes |
| RT Treatment Summary Record Storage | `1.2.840.10008.5.1.4.1.1.481.7` | No | Yes |
| Segmentation Storage | `1.2.840.10008.5.1.4.1.1.66.4` | No | Yes |
| Segmented Volume Rendering Volumetric Presentation State Storage | `1.2.840.10008.5.1.4.1.1.11.10` | No | Yes |
| Surface Segmentation Storage | `1.2.840.10008.5.1.4.1.1.66.5` | No | Yes |
| Sleep Electroencephalogram Waveform Storage | `1.2.840.10008.5.1.4.1.1.9.7.4` | No | Yes |
| Spatial Fiducials Storage | `1.2.840.10008.5.1.4.1.1.66.2` | No | Yes |
| Spatial Registration Storage | `1.2.840.10008.5.1.4.1.1.66.1` | No | Yes |
| Standalone Curve Storage (Retired) | `1.2.840.10008.5.1.4.1.1.9` | No | Yes |
| Standalone Overlay Storage (Retired) | `1.2.840.10008.5.1.4.1.1.8` | No | Yes |
| Standalone Modality LUT Storage (Retired) | `1.2.840.10008.5.1.4.1.1.10` | No | Yes |
| Standalone PET Curve Storage (Retired) | `1.2.840.10008.5.1.4.1.1.129` | No | Yes |
| Standalone VOI LUT Storage (Retired) | `1.2.840.10008.5.1.4.1.1.11` | No | Yes |
| Stereometric Relationship Storage | `1.2.840.10008.5.1.4.1.1.77.1.5.3` | No | Yes |
| Stored Print Storage SOP Class (Retired) | `1.2.840.10008.5.1.1.27` | No | Yes |
| Subjective Refraction Measurements Storage | `1.2.840.10008.5.1.4.1.1.78.4` | No | Yes |
| Surface Scan Mesh Storage | `1.2.840.10008.5.1.4.1.1.68.1` | No | Yes |
| Surface Scan Point Cloud Storage | `1.2.840.10008.5.1.4.1.1.68.2` | No | Yes |
| Text SR Storage Trial (Retired) | `1.2.840.10008.5.1.4.1.1.88.1` | No | Yes |
| Tomotherapeutic Radiation Record Storage | `1.2.840.10008.5.1.4.1.1.481.18` | No | Yes |
| Tomotherapeutic Radiation Storage | `1.2.840.10008.5.1.4.1.1.481.14` | No | Yes |
| Tractography Results Storage | `1.2.840.10008.5.1.4.1.1.66.6` | No | Yes |
| Variable Modality LUT Softcopy Presentation State Storage | `1.2.840.10008.5.1.4.1.1.11.12` | No | Yes |
| Visual Acuity Measurements Storage | `1.2.840.10008.5.1.4.1.1.78.5` | No | Yes |
| Volume Rendering Volumetric Presentation State Storage | `1.2.840.10008.5.1.4.1.1.11.9` | No | Yes |
| Waveform Acquisition State Storage | `1.2.840.10008.5.1.4.1.1.9.100.2` | No | Yes |
| Waveform Annotation SR Storage | `1.2.840.10008.5.1.4.1.1.88.77` | No | Yes |
| Waveform Presentation State Storage | `1.2.840.10008.5.1.4.1.1.9.100.1` | No | Yes |
| XA Performed Procedure Protocol Storage | `1.2.840.10008.5.1.4.1.1.200.8` | No | Yes |
| XA/XRF Grayscale Softcopy Presentation State Storage | `1.2.840.10008.5.1.4.1.1.11.5` | No | Yes |

**A.2 Additional private storage SOP Classes declared without published UIDs (58)**

| Private Fuji CR Image Storage | Yes | Yes |
| Private GE Dicom CT Image Info Object | Yes | Yes |
| Private GE Dicom Display Image Info Object | Yes | Yes |
| Private GE Dicom MR Image Info Object | Yes | Yes |
| Private Philips CT Synthetic Image Storage | Yes | Yes |
| Private Philips CX Image Storage | Yes | Yes |
| Private Philips CX Synthetic Image Storage | Yes | Yes |
| Private Philips MR Color Image Storage | Yes | Yes |
| Private Philips MR Synthetic Image Storage | Yes | Yes |
| Private Philips Perfusion Image Storage | Yes | Yes |
| Private PixelMed Floating Point Image Storage | Yes | Yes |
| Private PixelMed Legacy Converted Enhanced CT Image Storage | Yes | Yes |
| Private PixelMed Legacy Converted Enhanced MR Image Storage | Yes | Yes |
| Private PixelMed Legacy Converted Enhanced PET Image Storage | Yes | Yes |
| Private PMOD Multi-frame Image Storage | Yes | Yes |
| Private Toshiba US Image Storage | Yes | Yes |
| Private Agfa Arrival Transaction | Yes | Yes |
| Private Agfa Basic Attribute Presentation State | Yes | Yes |
| Private Agfa Dictation Transaction | Yes | Yes |
| Private Agfa Report Transcription Transaction | Yes | Yes |
| Private Agfa Report Approval Transaction | Yes | Yes |
| Private ERAD Practice Builder Report Text Storage | Yes | Yes |
| Private ERAD Practice Builder Report Dictation Storage | Yes | Yes |
| Private GE 3D Model Storage | Yes | Yes |
| Private GE Collage Storage | Yes | Yes |
| Private GE eNTEGRA Protocol or NM Genie Storage | Yes | Yes |
| Private GE PET Raw Data Storage | Yes | Yes |
| Private GE RT Plan Storage | Yes | Yes |
| Private Philips 3D Object Storage | Yes | Yes |
| Private Philips 3D Object Storage (Retired) | Yes | Yes |
| Private Philips 3D Presentation State Storage | Yes | Yes |
| Private Philips Composite Object Storage | Yes | Yes |
| Private Philips HP Live 3D 01 Storage | Yes | Yes |
| Private Philips HP Live 3D 02 Storage | Yes | Yes |
| Private Philips Live Run Storage | Yes | Yes |
| Private Philips MR Cardio Analysis Storage | Yes | Yes |
| Private Philips MR Cardio Analysis Storage (Retired) | Yes | Yes |
| Private Philips MR Cardio Profile Storage | Yes | Yes |
| Private Philips MR Cardio Storage | Yes | Yes |
| Private Philips MR Cardio Storage (Retired) | Yes | Yes |
| Private Philips MR Examcard Storage | Yes | Yes |
| Private Philips MR Series Data Storage | Yes | Yes |
| Private Philips MR Spectrum Storage | Yes | Yes |
| Private Philips Perfusion Storage | Yes | Yes |
| Private Philips Reconstruction Storage | Yes | Yes |
| Private Philips Run Storage | Yes | Yes |
| Private Philips Specialised XA Storage | Yes | Yes |
| Private Philips Surface Storage | Yes | Yes |
| Private Philips Surface Storage (Retired) | Yes | Yes |
| Private Philips Volume Set Storage | Yes | Yes |
| Private Philips Volume Storage | Yes | Yes |
| Private Philips Volume Storage (Retired) | Yes | Yes |
| Private Philips VRML Storage | Yes | Yes |
| Private Philips X-Ray MF Storage | Yes | Yes |
| Private Siemens AX Frame Sets Storage | Yes | Yes |
| Private Siemens CSA Non Image Storage | Yes | Yes |
| Private Siemens CT MR Volume Storage | Yes | Yes |
| Private TomTec Annotation Storage | Yes | Yes |

### Annex B — Transfer Syntaxes

**B.1 Image Storage SOP Classes (14)**

| Transfer Syntax Name | UID |
| --- | --- |
| Implicit VR Little Endian | `1.2.840.10008.1.2` |
| Explicit VR Little Endian | `1.2.840.10008.1.2.1` |
| JPEG Baseline (Process 1) | `1.2.840.10008.1.2.4.50` |
| JPEG Extended (Process 2 & 4) | `1.2.840.10008.1.2.4.51` |
| JPEG Lossless, Non-Hierarchical (Process 14) | `1.2.840.10008.1.2.4.57` |
| JPEG Lossless, Non-Hierarchical, First-Order Prediction (Process 14 \[Selection Value 1\]) | `1.2.840.10008.1.2.4.70` |
| JPEG-LS Lossless | `1.2.840.10008.1.2.4.80` |
| JPEG-LS Lossy (Near-Lossless) | `1.2.840.10008.1.2.4.81` |
| JPEG 2000 (Lossless Only) | `1.2.840.10008.1.2.4.90` |
| JPEG 2000 | `1.2.840.10008.1.2.4.91` |
| High-Throughput JPEG 2000 (Lossless Only) | `1.2.840.10008.1.2.4.201` |
| High-Throughput JPEG 2000 with RPCL (Lossless Only) | `1.2.840.10008.1.2.4.202` |
| High-Throughput JPEG 2000 | `1.2.840.10008.1.2.4.203` |
| RLE Lossless | `1.2.840.10008.1.2.5` |

**B.2 Video Storage SOP Classes (18)**

| Transfer Syntax Name | UID |
| --- | --- |
| JPEG Baseline (Process 1) | `1.2.840.10008.1.2.4.50` |
| MPEG2 Main Profile @ Main Level | `1.2.840.10008.1.2.4.100` |
| Fragmentable MPEG2 Main Profile @ Main Level | `1.2.840.10008.1.2.4.100.1` |
| MPEG2 Main Profile @ High Level | `1.2.840.10008.1.2.4.101` |
| Fragmentable MPEG2 Main Profile @ High Level | `1.2.840.10008.1.2.4.101.1` |
| MPEG-4 AVC/H.264 High Profile / Level 4.1 | `1.2.840.10008.1.2.4.102` |
| Fragmentable MPEG-4 AVC/H.264 High Profile / Level 4.1 | `1.2.840.10008.1.2.4.102.1` |
| MPEG-4 AVC/H.264 BD-compatible High Profile / Level 4.1 | `1.2.840.10008.1.2.4.103` |
| Fragmentable MPEG-4 AVC/H.264 BD-compatible High Profile / Level 4.1 | `1.2.840.10008.1.2.4.103.1` |
| MPEG-4 AVC/H.264 High Profile / Level 4.2 For 2D Video | `1.2.840.10008.1.2.4.104` |
| Fragmentable MPEG-4 AVC/H.264 High Profile / Level 4.2 For 2D Video | `1.2.840.10008.1.2.4.104.1` |
| MPEG-4 AVC/H.264 High Profile / Level 4.2 For 3D Video | `1.2.840.10008.1.2.4.105` |
| Fragmentable MPEG-4 AVC/H.264 High Profile / Level 4.2 For 3D Video | `1.2.840.10008.1.2.4.105.1` |
| MPEG-4 AVC/H.264 Stereo High Profile / Level 4.2 | `1.2.840.10008.1.2.4.106` |
| Fragmentable MPEG-4 AVC/H.264 Stereo High Profile / Level 4.2 | `1.2.840.10008.1.2.4.106.1` |
| HEVC/H.265 Main Profile / Level 5.1 | `1.2.840.10008.1.2.4.107` |
| Fragmentable MPEG-4 AVC/H.264 Stereo High Profile / Level 4.2 | `1.2.840.10008.1.2.4.106.1` |
| HEVC/H.265 Main 10 Profile / Level 5.1 | `1.2.840.10008.1.2.4.108` |

**B.3 SR Storage SOP Classes (3)**

| Transfer Syntax Name | UID |
| --- | --- |
| Implicit VR Little Endian | `1.2.840.10008.1.2` |
| Explicit VR Little Endian | `1.2.840.10008.1.2.1` |
| Deflated Explicit VR Little Endian | `1.2.840.10008.1.2.1.99` |

**B.4 Other Storage SOP Classes (2)**

| Transfer Syntax Name | UID |
| --- | --- |
| Implicit VR Little Endian | `1.2.840.10008.1.2` |
| Explicit VR Little Endian | `1.2.840.10008.1.2.1` |

### Annex C — Query/Retrieve, Workflow and Web Service Inventory

| Service / SOP Class | Group | User (SCU) | Provider (SCP) |
| --- | --- | :-: | :-: |
| Patient Root Query/Retrieve Information Model - FIND | Query/Retrieve | Yes | Yes |
| Patient Root Query/Retrieve Information Model - MOVE | Query/Retrieve | Yes | Yes |
| Patient Root Query/Retrieve Information Model - GET | Query/Retrieve | No | Yes |
| Study Root Query/Retrieve Information Model - FIND | Query/Retrieve | Yes | Yes |
| Study Root Query/Retrieve Information Model - MOVE | Query/Retrieve | Yes | Yes |
| Study Root Query/Retrieve Information Model - GET | Query/Retrieve | No | Yes |
| Storage Commitment Push Model SOP Class | Workflow Management | Yes | Yes |
| Modality Worklist Information Model - FIND | Workflow Management | No | Yes |
| Modality Performed Procedure Step | Workflow Management | Yes | Yes |
| Unified Procedure Step - Push SOP Class SCP | Workflow Management | No | Yes |
| Unified Procedure Step - Pull SOP Class SCP | Workflow Management | No | Yes |
| Unified Procedure Step - Watch SOP Class SCP | Workflow Management | No | Yes |
| Unified Procedure Step - Event SOP Class SCP | Workflow Management | No | Yes |
| Instance Availability Notification SOP Class | Workflow Management | Yes | No |
| QIDO-RS - Search for Patients | QIDO | Yes | Yes |
| QIDO-RS - Search for Studies | QIDO | Yes | Yes |
| QIDO-RS - Search for Series | QIDO | Yes | Yes |
| QIDO-RS - Search for Instances | QIDO | Yes | Yes |
| STOW-RS - Store Instances | STOW | Yes | Yes |
| WADO-URI - Retrieve DICOM Persistent Object | WADO | Yes | Yes |
| WADO-URI - Retrieve Rendered DICOM Persistent Object | WADO | Yes | Yes |
| WADO-RS - Retrieve Study | WADO | No | Yes |
| WADO-RS - Retrieve Series | WADO | No | Yes |
| WADO-RS - Retrieve Instance | WADO | No | Yes |
| WADO-RS - Retrieve Frames | WADO | No | Yes |
| WADO-RS - Retrieve Bulkdata | WADO | No | Yes |
| WADO-RS - Retrieve Metadata | WADO | Yes | Yes |
| WADO-WS - Retrieve Imaging Document Set | WADO | No | Yes |
| WADO-WS - Retrieve Rendered Imaging Document Set | WADO | No | Yes |
| UPS-RS - Create Workitem | UPS | No | Yes |
| UPS-RS - Retrieve Workitem | UPS | No | Yes |
| UPS-RS - Update Workitem | UPS | No | Yes |
| UPS-RS - Change State of Workitem | UPS | No | Yes |
| UPS-RS - Request Cancellation of Workitem | UPS | No | Yes |
| UPS-RS - Subscribe Workitem | UPS | No | Yes |
| UPS-RS - Subscribe Worklist | UPS | No | Yes |
| UPS-RS - Subscribe Filtered Worklist | UPS | No | Yes |
| UPS-RS - Unsubscribe Workitem | UPS | No | Yes |
| UPS-RS - Unsubscribe Worklist | UPS | No | Yes |
| UPS-RS - Unsubscribe Filtered Worklist | UPS | No | Yes |
| UPS-RS - Suspend Subscription of Worklist | UPS | No | Yes |
| UPS-RS - Suspend Subscription of Filtered Worklist | UPS | No | Yes |

### Annex D — Sources

| Content | Source URL | Retrieved |
| --- | --- | --- |
| Conformance overview, Table 1.1 network services, revision history | <https://dcm4chee-arc-cs.readthedocs.io/en/latest/overview.html> and `.../introduction.html` | 2026-12-20 |
| Storage AE: SOP Classes, association policies, transfer syntaxes, storage behaviour | <https://dcm4chee-arc-cs.readthedocs.io/en/latest/networking/specs/storage/storage.html> | 2026-12-20 |
| Query/Retrieve AE | <https://dcm4chee-arc-cs.readthedocs.io/en/latest/networking/specs/query-retrieve/query-retrieve.html> | 2026-12-20 |
| Security profiles, TLS, audit trail | <https://dcm4chee-arc-cs.readthedocs.io/en/latest/security/profiles.html> | 2026-12-20 |
| Media interchange | <https://dcm4chee-arc-cs.readthedocs.io/en/latest/media.html> | 2026-12-20 |
| Character sets | <https://dcm4chee-arc-cs.readthedocs.io/en/latest/charsets.html> | 2026-12-20 |
| Network interfaces | <https://dcm4chee-arc-cs.readthedocs.io/en/latest/networking/interfaces.html> | 2026-12-20 |
| AE Titles, device name, ports, deployment | <https://github.com/dcm4che/dcm4chee-arc-light/wiki/AE-Title%28s%29-of-the-Archive>, `.../wiki/Installation` | 2026-12-20 |

Document generated on 2026-12-20. Revision history: 1.0 — initial issue for product version 5.29.2.
