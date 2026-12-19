# DICOM Conformance Statement

**Product / Commercial Name(s):** Orthanc (core server, without plugins)

**Version(s) & Optional Features:** Orthanc 1.13.1 core (released 2026-11-17), REST API version 32. Features described: DICOM server (SCP), DICOM client (SCU), REST API. Orthanc plugins, the plugin SDK and bundled viewers are outside the scope of this statement.

**Document Date:** 2026-12-20

**Document Revision:** 1.0

**Manufacturer / Vendor:** Orthanc open-source project. Per the official download page, Orthanc is jointly copyrighted by the University Hospital of Liège (CHU Liège), Osimis S.A. and UCLouvain, and distributed under the GPLv3+ licence.

> **Basis of this document.** It was compiled exclusively from the official Orthanc documentation for version 1.13.1: the file `OrthancServer/Resources/DicomConformance.txt` at tag `Orthanc-1.13.1`, the Orthanc Book (DICOM networking, configuration and REST API chapters), and the two reference configuration files shipped with that tag. Facts that the official material does not state are marked **"not specified"** rather than filled in. The vendor's own document is a *DICOM conformance summary*, which it explicitly states is **not** a formal DICOM Conformance Statement in the sense of DICOM PS3.2 — see §1.3.

## 1. Overview

### 1.1 Intended Use & Summary

Orthanc is a DICOM server (PACS / DICOM archive) that also acts as a DICOM client. The official documentation states, verbatim:

> Orthanc can act both as a DICOM client and as a DICOM server, depending on the parameters in its configuration file.

Its DICOM capabilities are: testing connectivity (C-ECHO), receiving images (C-Store SCP), sending images (C-Store SCU), searching the content of a remote device (C-Find), and retrieving images (C-Move / C-Get), each available in both roles except where noted in §3. All DICOM configuration is file-based; no graphical DICOM configuration is part of the core conformance scope.

### 1.2 Supported Roles

| Role class | Support | Detail |
| --- | --- | --- |
| Network SCP (provider) | Yes | Verification, Storage, Query/Retrieve (C-FIND, C-MOVE, C-GET) |
| Network SCU (user) | Yes | Verification, Storage, Query/Retrieve (C-FIND, C-MOVE, C-GET) |
| Media services (FSC / FSU / FSR) | Not supported | The official documentation defines no DICOM media (removable-media) services for the core |
| Web services | Yes (non-DICOM) | REST API over HTTP; see §4.6. DICOMweb is provided by a separate plugin and is out of scope |

### 1.3 Conformance Claim

Orthanc implements the DICOM network protocol for the services and SOP Classes listed in §3 and Annex A. The vendor document carries an explicit limitation that governs how this statement may be used, quoted verbatim:

> This document is a summary of the SOP Classes and transfer syntaxes supported by Orthanc. It is not a formal DICOM Conformance Statement (DCS) in the sense of the DICOM standard, i.e., as defined by DICOM PS3.2 (either the pre-2023 Annex A format, such as in DICOM PS3.2-2022d, or the current Annex N format). It does not follow the structure, and it does not contain all of the information, required of a formal DCS. Vendors and integrators who need a full DCS for a specific Orthanc-based product should refer to that product's own documentation.

Version 1.13.1 renamed the document from "DICOM conformance statement" to "DICOM conformance summary" for exactly this reason, as recorded in the release notes. This generated statement places the vendor's facts into the DCS section structure, but it does not upgrade the vendor's claim: **where this document is silent, the official summary is silent too.**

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
10. [Annexes](#10-annexes) — A. SOP Classes · B. Transfer Syntaxes · C. Configuration options · D. Sources

## 3. Conformance Statement Summary

| Service / Function | SCU (User) | SCP (Provider) | Notes / Profiles |
| --- | :-: | :-: | --- |
| Verification | Yes | Yes | C-ECHO, `1.2.840.10008.1.1`, single SOP Class |
| Storage | Yes | Yes | C-STORE, 200 SOP Classes (180 current, 14 `RETIRED_`, 6 `DRAFT_`); Annex A |
| Query/Retrieve | Yes | Yes | C-FIND, C-MOVE, C-GET; Patient Root and Study Root information models only; Annex A |
| Modality Worklist | No | Yes | C-FIND against `FINDModalityWorklistInformationModel` (`1.2.840.10008.5.1.4.31`). Orthanc is a Worklist SCP only, never an SCU |
| MPPS | No | No | Not listed as a supported service in the vendor conformance summary |
| Storage Commitment | Not listed | Not listed | The conformance summary declares no Storage Commitment service. The configuration file does define the per-modality option `AllowStorageCommitment` (new in 1.6.0) and the global option `StorageCommitmentReportsSize`; see §4.7 |

**Counts as declared by the vendor document:** 1 Verification SOP Class, 200 Storage SOP Classes, 3 Query/Retrieve information models as SCP (2 of them also as SCU) plus the Modality Worklist model as SCP only, and 48 transfer syntaxes.

## 4. Networking

### 4.1 Application Entities (AEs)

| Parameter | Value | Source |
| --- | --- | --- |
| AE Title | `DicomAet`, default `ORTHANC` (maximum 16 characters) | `Configuration.json` |
| Listening port | `DicomPort`, default `4242` (the standard DICOM port 104 is not the default) | `Configuration.json` |
| DICOM server enabled | `DicomServerEnabled`, default `true`. When `false`, Orthanc behaves as a pure REST server and cannot receive files or perform query/retrieve over DICOM | `Configuration.json` |
| Called AE Title check | `DicomCheckCalledAet`, default `false`. When `true`, associations whose called AE Title differs from `DicomAet` are rejected | `Configuration.json` |
| Maximum simultaneous associations | **Not specified** in the official documentation | — |
| Worker threads | `DicomThreadsCount`, default `4` | `Configuration.json` |

Remote AEs are declared in `DicomModalities`, each entry giving a symbolic name, the remote AET, host and port, and optionally a manufacturer and per-modality overrides. Declaring a modality is the normal mechanism for outbound (SCU) operations; C-Store is the documented exception (see §4.3).

### 4.2 Association Establishment Policies

| Parameter | Value | Source |
| --- | --- | --- |
| Maximum PDU length | `MaximumPduLength`, default `16384` bytes | `AdvancedConfiguration.json` |
| SCP timeout | `DicomScpTimeout`, default `30` seconds | `AdvancedConfiguration.json` |
| SCU timeout | `DicomScuTimeout`, default `10` seconds (also settable per modality) | `AdvancedConfiguration.json` |
| Association close delay | `DicomAssociationCloseDelay`, default `5` seconds | `AdvancedConfiguration.json` |
| Maximum outstanding asynchronous transactions | **Not specified** in the official documentation | — |
| Application Context Name | **Not specified** in the official documentation (DICOM 3.0 Application Context is implied by the protocol implementation) | — |

### 4.3 Network Services & Real-World Activities

**Accepting associations (SCP).** Orthanc accepts associations for Verification, Storage, Query/Retrieve and Modality Worklist. Two configuration switches govern who may use them:

- `DicomCheckCalledAet` (default `false`) — whether the called AE Title must equal `DicomAet`.
- The `DicomAlwaysAllow*` switches decide whether a remote AE that is **not** listed in `DicomModalities` may use a service at all. In 1.13.1 the defaults are: `DicomAlwaysAllowEcho` = `true`, `DicomAlwaysAllowStore` = `true`, `DicomAlwaysAllowFind` = `false`, `DicomAlwaysAllowFindWorklist` = `false`, `DicomAlwaysAllowGet` = `false`, `DicomAlwaysAllowMove` = `false`. An undeclared modality can therefore C-Echo and C-Store out of the box, but cannot C-Find, C-Get or C-Move.

**Initiating associations (SCU).** Orthanc initiates associations for C-Store, C-Find, C-Move, C-Get and C-Echo towards a modality declared in `DicomModalities`. With `DicomCheckModalityHost` set to `true`, the IP address configured for the modality must match the actual peer address; because of this, a hostname rather than an IP address may only be used when Orthanc is the SCU.

Per-activity detail, quoting the service list of the vendor summary:

| Real-world activity | Service | Role | SOP Classes |
| --- | --- | --- | --- |
| Receive images from a modality or PACS | C-STORE | SCP | All 200 Storage SOP Classes, Annex A |
| Send images to a modality or PACS | C-STORE | SCU | All 200 Storage SOP Classes, Annex A |
| Test connectivity | C-ECHO | SCP and SCU | Verification, `1.2.840.10008.1.1` |
| Query a remote device | C-FIND | SCU | Patient Root, Study Root |
| Serve queries from a remote device | C-FIND | SCP | Patient Root, Study Root, Modality Worklist |
| Retrieve to a third party | C-MOVE | SCP and SCU | Patient Root, Study Root |
| Retrieve to the requester | C-GET | SCP and SCU | Patient Root, Study Root |

### 4.4 Presentation Contexts

Presentation contexts are negotiated per association. Orthanc accepts presentation contexts for all supported SOP Classes using any of the 48 transfer syntaxes listed in Annex B, subject to the per-syntax acceptance switches (§4.5). No extended negotiation is declared by the vendor summary.

### 4.5 Transfer Syntax Selection

Verbatim from the vendor document:

> When possible, Orthanc will prefer the LittleEndianExplicitTransferSyntax transfer syntax (1.2.840.10008.1.2.1).

It is possible to disable a subset of these transfer syntaxes thanks to the "AcceptedTransferSyntaxes" and "\*TransferSyntaxAccepted" options in the Orthanc configuration file. The default configuration enables the individual `...TransferSyntaxAccepted` switches (Deflated, JPEG, JPEG 2000, JPEG-Lossless, JPIP, MPEG2, MPEG4, HEVC, RLE); see Annex C.

### 4.6 Configuration and Network Interfaces

All DICOM parameters are set in the configuration file, read at start-up; a restart is required after any change. The REST API listens on a separate HTTP port (outside DICOM conformance scope). IPv4/IPv6 and the physical medium are inherited from the operating system; the official documentation makes no further statement about them.

### 4.7 Services Not Declared

The vendor summary does not declare MPPS (N-CREATE/N-SET), Storage Commitment Push Model (N-ACTION/N-EVENT-REPORT), Instance Availability Notification, Unified Procedure Step, or any print management service. Their absence here reflects the source, not an inference about capability: the configuration options `AllowStorageCommitment` and `StorageCommitmentReportsSize` exist in 1.13.1, but no conformance claim for Storage Commitment is made in the summary, so none is made here.

## 5. Media Storage

**Not supported.** The official documentation defines no DICOM Media Storage application profiles, and no File-set Creator (FSC), Updater (FSU) or Reader (FSR) services, for the Orthanc core. No media interchange claim can be derived from the vendor material, therefore none is made.

## 6. Security Profiles

| Mechanism | Support | Detail |
| --- | --- | --- |
| DICOM TLS | Optional | `DicomTlsEnabled` (default `false`), `DicomTlsPort`, `DicomTlsCertificate`, `DicomTlsPrivateKey`, `DicomTlsTrustedCertificates` |
| Peer certificate required | Configurable | `DicomTlsRemoteCertificateRequired`, default `true` |
| Minimum TLS protocol version | Configurable | `DicomTlsMinimumProtocolVersion`, default `0`; when `0`, the documented default cipher set ("BCP195 ciphers") applies |
| Cipher suites | Configurable | `DicomTlsCiphersAccepted`, default `[]` |
| Audit logging | Not specified | The DICOM conformance summary defines no audit trail or syslog profile |
| De-identification | Available, not a DICOM security profile | Anonymization is performed through the REST API; it is not described as a DICOM Security Profile |

Orthanc then negotiates TLS on the DICOM port (or `DicomTlsPort`) according to these options. No DICOM Security Profile (Basic/AES TLS Secure Transport, Audit Trail) is claimed by name in the vendor material, so none is claimed here.

## 7. Extensions, Specializations and Privatizations

- **Private SOP Classes:** none declared.
- **Private attributes:** none declared. The vendor summary contains no private tag block, creator ID or VR definition.
- **Specialized information models:** none declared; only the standard Patient Root, Study Root and Modality Worklist models are used.
- **Impact on interoperability:** unknown private or standard-extended elements are not addressed by the vendor summary; no interoperability claim is made for them.

## 8. Support of Extended Character Sets

**Not specified.** The DICOM conformance summary of Orthanc 1.13.1 makes no statement about which Specific Character Set (0008,0005) defined terms are supported, and the Orthanc Book's DICOM chapter does not address character repertoires. Because the official material is silent, this statement claims nothing; integrators exchanging non-default character sets must validate against their own deployment.

## 9. Codes and Controlled Terminology

**Not applicable / not specified.** The vendor summary defines no coding scheme, no template or context group usage, and no controlled-terminology mapping. Orthanc stores and forwards objects; it does not create coded content of its own that would require a terminology claim.

## 10. Annexes

### Annex A — Supported SOP Classes

Verbatim from the vendor document: Orthanc supports the following SOP Classes as an SCP and as an SCU for C-Echo and C-Store, and as an SCP/SCU for C-Find, C-Move and C-Get as indicated. `RETIRED_` and `DRAFT_` prefixes are the vendor's own markers for retired and draft SOP Classes and are preserved.

**A.1 Verification (C-ECHO), SCP and SCU**

| SOP Class name | SOP Class UID | SCP | SCU |
| --- | --- | :-: | :-: |
| `VerificationSOPClass` | `1.2.840.10008.1.1` | Yes | Yes |

**A.2 Storage (C-STORE), SCP and SCU — 200 SOP Classes**

The SCU supports every SOP Class listed here (vendor statement: "All the SOP Classes that are listed in the "Store SCP Conformance" section are available as an SCU for C-Store.").

| SOP Class name | SOP Class UID | SCP | SCU |
| --- | --- | :-: | :-: |
| `MediaStorageDirectoryStorage` | `1.2.840.10008.1.3.10` | Yes | Yes |
| `RETIRED_StoredPrintStorage` | `1.2.840.10008.5.1.1.27` | Yes | Yes |
| `RETIRED_HardcopyGrayscaleImageStorage` | `1.2.840.10008.5.1.1.29` | Yes | Yes |
| `RETIRED_HardcopyColorImageStorage` | `1.2.840.10008.5.1.1.30` | Yes | Yes |
| `ComputedRadiographyImageStorage` | `1.2.840.10008.5.1.4.1.1.1` | Yes | Yes |
| `RETIRED_StandaloneModalityLUTStorage` | `1.2.840.10008.5.1.4.1.1.10` | Yes | Yes |
| `EncapsulatedPDFStorage` | `1.2.840.10008.5.1.4.1.1.104.1` | Yes | Yes |
| `EncapsulatedCDAStorage` | `1.2.840.10008.5.1.4.1.1.104.2` | Yes | Yes |
| `EncapsulatedSTLStorage` | `1.2.840.10008.5.1.4.1.1.104.3` | Yes | Yes |
| `EncapsulatedOBJStorage` | `1.2.840.10008.5.1.4.1.1.104.4` | Yes | Yes |
| `EncapsulatedMTLStorage` | `1.2.840.10008.5.1.4.1.1.104.5` | Yes | Yes |
| `RETIRED_StandaloneVOILUTStorage` | `1.2.840.10008.5.1.4.1.1.11` | Yes | Yes |
| `GrayscaleSoftcopyPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.1` | Yes | Yes |
| `SegmentedVolumeRenderingVolumetricPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.10` | Yes | Yes |
| `MultipleVolumeRenderingVolumetricPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.11` | Yes | Yes |
| `VariableModalityLUTSoftcopyPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.12` | Yes | Yes |
| `ColorSoftcopyPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.2` | Yes | Yes |
| `PseudoColorSoftcopyPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.3` | Yes | Yes |
| `BlendingSoftcopyPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.4` | Yes | Yes |
| `XAXRFGrayscaleSoftcopyPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.5` | Yes | Yes |
| `GrayscalePlanarMPRVolumetricPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.6` | Yes | Yes |
| `CompositingPlanarMPRVolumetricPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.7` | Yes | Yes |
| `AdvancedBlendingPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.8` | Yes | Yes |
| `VolumeRenderingVolumetricPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.11.9` | Yes | Yes |
| `XRayAngiographicImageStorage` | `1.2.840.10008.5.1.4.1.1.12.1` | Yes | Yes |
| `EnhancedXAImageStorage` | `1.2.840.10008.5.1.4.1.1.12.1.1` | Yes | Yes |
| `XRayRadiofluoroscopicImageStorage` | `1.2.840.10008.5.1.4.1.1.12.2` | Yes | Yes |
| `EnhancedXRFImageStorage` | `1.2.840.10008.5.1.4.1.1.12.2.1` | Yes | Yes |
| `RETIRED_XRayAngiographicBiPlaneImageStorage` | `1.2.840.10008.5.1.4.1.1.12.3` | Yes | Yes |
| `PositronEmissionTomographyImageStorage` | `1.2.840.10008.5.1.4.1.1.128` | Yes | Yes |
| `LegacyConvertedEnhancedPETImageStorage` | `1.2.840.10008.5.1.4.1.1.128.1` | Yes | Yes |
| `RETIRED_StandalonePETCurveStorage` | `1.2.840.10008.5.1.4.1.1.129` | Yes | Yes |
| `XRay3DAngiographicImageStorage` | `1.2.840.10008.5.1.4.1.1.13.1.1` | Yes | Yes |
| `XRay3DCraniofacialImageStorage` | `1.2.840.10008.5.1.4.1.1.13.1.2` | Yes | Yes |
| `BreastTomosynthesisImageStorage` | `1.2.840.10008.5.1.4.1.1.13.1.3` | Yes | Yes |
| `EnhancedPETImageStorage` | `1.2.840.10008.5.1.4.1.1.130` | Yes | Yes |
| `BasicStructuredDisplayStorage` | `1.2.840.10008.5.1.4.1.1.131` | Yes | Yes |
| `CTImageStorage` | `1.2.840.10008.5.1.4.1.1.2` | Yes | Yes |
| `EnhancedCTImageStorage` | `1.2.840.10008.5.1.4.1.1.2.1` | Yes | Yes |
| `LegacyConvertedEnhancedCTImageStorage` | `1.2.840.10008.5.1.4.1.1.2.2` | Yes | Yes |
| `NuclearMedicineImageStorage` | `1.2.840.10008.5.1.4.1.1.20` | Yes | Yes |
| `CTDefinedProcedureProtocolStorage` | `1.2.840.10008.5.1.4.1.1.200.1` | Yes | Yes |
| `CTPerformedProcedureProtocolStorage` | `1.2.840.10008.5.1.4.1.1.200.2` | Yes | Yes |
| `ProtocolApprovalStorage` | `1.2.840.10008.5.1.4.1.1.200.3` | Yes | Yes |
| `XADefinedProcedureProtocolStorage` | `1.2.840.10008.5.1.4.1.1.200.7` | Yes | Yes |
| `XAPerformedProcedureProtocolStorage` | `1.2.840.10008.5.1.4.1.1.200.8` | Yes | Yes |
| `InventoryStorage` | `1.2.840.10008.5.1.4.1.1.201.1` | Yes | Yes |
| `RETIRED_UltrasoundMultiframeImageStorage` | `1.2.840.10008.5.1.4.1.1.3` | Yes | Yes |
| `UltrasoundMultiframeImageStorage` | `1.2.840.10008.5.1.4.1.1.3.1` | Yes | Yes |
| `ParametricMapStorage` | `1.2.840.10008.5.1.4.1.1.30` | Yes | Yes |
| `MRImageStorage` | `1.2.840.10008.5.1.4.1.1.4` | Yes | Yes |
| `EnhancedMRImageStorage` | `1.2.840.10008.5.1.4.1.1.4.1` | Yes | Yes |
| `MRSpectroscopyStorage` | `1.2.840.10008.5.1.4.1.1.4.2` | Yes | Yes |
| `EnhancedMRColorImageStorage` | `1.2.840.10008.5.1.4.1.1.4.3` | Yes | Yes |
| `LegacyConvertedEnhancedMRImageStorage` | `1.2.840.10008.5.1.4.1.1.4.4` | Yes | Yes |
| `RTImageStorage` | `1.2.840.10008.5.1.4.1.1.481.1` | Yes | Yes |
| `RTPhysicianIntentStorage` | `1.2.840.10008.5.1.4.1.1.481.10` | Yes | Yes |
| `RTSegmentAnnotationStorage` | `1.2.840.10008.5.1.4.1.1.481.11` | Yes | Yes |
| `RTRadiationSetStorage` | `1.2.840.10008.5.1.4.1.1.481.12` | Yes | Yes |
| `CArmPhotonElectronRadiationStorage` | `1.2.840.10008.5.1.4.1.1.481.13` | Yes | Yes |
| `TomotherapeuticRadiationStorage` | `1.2.840.10008.5.1.4.1.1.481.14` | Yes | Yes |
| `RoboticArmRadiationStorage` | `1.2.840.10008.5.1.4.1.1.481.15` | Yes | Yes |
| `RTRadiationRecordSetStorage` | `1.2.840.10008.5.1.4.1.1.481.16` | Yes | Yes |
| `RTRadiationSalvageRecordStorage` | `1.2.840.10008.5.1.4.1.1.481.17` | Yes | Yes |
| `TomotherapeuticRadiationRecordStorage` | `1.2.840.10008.5.1.4.1.1.481.18` | Yes | Yes |
| `CArmPhotonElectronRadiationRecordStorage` | `1.2.840.10008.5.1.4.1.1.481.19` | Yes | Yes |
| `RTDoseStorage` | `1.2.840.10008.5.1.4.1.1.481.2` | Yes | Yes |
| `RoboticRadiationRecordStorage` | `1.2.840.10008.5.1.4.1.1.481.20` | Yes | Yes |
| `RTRadiationSetDeliveryInstructionStorage` | `1.2.840.10008.5.1.4.1.1.481.21` | Yes | Yes |
| `RTTreatmentPreparationStorage` | `1.2.840.10008.5.1.4.1.1.481.22` | Yes | Yes |
| `EnhancedRTImageStorage` | `1.2.840.10008.5.1.4.1.1.481.23` | Yes | Yes |
| `EnhancedContinuousRTImageStorage` | `1.2.840.10008.5.1.4.1.1.481.24` | Yes | Yes |
| `RTPatientPositionAcquisitionInstructionStorage` | `1.2.840.10008.5.1.4.1.1.481.25` | Yes | Yes |
| `RTStructureSetStorage` | `1.2.840.10008.5.1.4.1.1.481.3` | Yes | Yes |
| `RTBeamsTreatmentRecordStorage` | `1.2.840.10008.5.1.4.1.1.481.4` | Yes | Yes |
| `RTPlanStorage` | `1.2.840.10008.5.1.4.1.1.481.5` | Yes | Yes |
| `RTBrachyTreatmentRecordStorage` | `1.2.840.10008.5.1.4.1.1.481.6` | Yes | Yes |
| `RTTreatmentSummaryRecordStorage` | `1.2.840.10008.5.1.4.1.1.481.7` | Yes | Yes |
| `RTIonPlanStorage` | `1.2.840.10008.5.1.4.1.1.481.8` | Yes | Yes |
| `RTIonBeamsTreatmentRecordStorage` | `1.2.840.10008.5.1.4.1.1.481.9` | Yes | Yes |
| `RETIRED_NuclearMedicineImageStorage` | `1.2.840.10008.5.1.4.1.1.5` | Yes | Yes |
| `DICOS_CTImageStorage` | `1.2.840.10008.5.1.4.1.1.501.1` | Yes | Yes |
| `DICOS_ThreatDetectionReportStorage` | `1.2.840.10008.5.1.4.1.1.501.3` | Yes | Yes |
| `DICOS_2DAITStorage` | `1.2.840.10008.5.1.4.1.1.501.4` | Yes | Yes |
| `DICOS_3DAITStorage` | `1.2.840.10008.5.1.4.1.1.501.5` | Yes | Yes |
| `DICOS_QuadrupoleResonanceStorage` | `1.2.840.10008.5.1.4.1.1.501.6` | Yes | Yes |
| `RETIRED_UltrasoundImageStorage` | `1.2.840.10008.5.1.4.1.1.6` | Yes | Yes |
| `UltrasoundImageStorage` | `1.2.840.10008.5.1.4.1.1.6.1` | Yes | Yes |
| `EnhancedUSVolumeStorage` | `1.2.840.10008.5.1.4.1.1.6.2` | Yes | Yes |
| `PhotoacousticImageStorage` | `1.2.840.10008.5.1.4.1.1.6.3` | Yes | Yes |
| `DICONDE_EddyCurrentImageStorage` | `1.2.840.10008.5.1.4.1.1.601.1` | Yes | Yes |
| `DICONDE_EddyCurrentMultiframeImageStorage` | `1.2.840.10008.5.1.4.1.1.601.2` | Yes | Yes |
| `DICONDE_ThermographyImageStorage` | `1.2.840.10008.5.1.4.1.1.601.3` | Yes | Yes |
| `DICONDE_ThermographyMultiFrameImageStorage` | `1.2.840.10008.5.1.4.1.1.601.4` | Yes | Yes |
| `DICONDE_UltrasoundWaveformStorage` | `1.2.840.10008.5.1.4.1.1.601.5` | Yes | Yes |
| `RawDataStorage` | `1.2.840.10008.5.1.4.1.1.66` | Yes | Yes |
| `SpatialRegistrationStorage` | `1.2.840.10008.5.1.4.1.1.66.1` | Yes | Yes |
| `SpatialFiducialsStorage` | `1.2.840.10008.5.1.4.1.1.66.2` | Yes | Yes |
| `DeformableSpatialRegistrationStorage` | `1.2.840.10008.5.1.4.1.1.66.3` | Yes | Yes |
| `SegmentationStorage` | `1.2.840.10008.5.1.4.1.1.66.4` | Yes | Yes |
| `SurfaceSegmentationStorage` | `1.2.840.10008.5.1.4.1.1.66.5` | Yes | Yes |
| `TractographyResultsStorage` | `1.2.840.10008.5.1.4.1.1.66.6` | Yes | Yes |
| `LabelMapSegmentationStorage` | `1.2.840.10008.5.1.4.1.1.66.7` | Yes | Yes |
| `HeightMapSegmentationStorage` | `1.2.840.10008.5.1.4.1.1.66.8` | Yes | Yes |
| `RealWorldValueMappingStorage` | `1.2.840.10008.5.1.4.1.1.67` | Yes | Yes |
| `SurfaceScanMeshStorage` | `1.2.840.10008.5.1.4.1.1.68.1` | Yes | Yes |
| `SurfaceScanPointCloudStorage` | `1.2.840.10008.5.1.4.1.1.68.2` | Yes | Yes |
| `SecondaryCaptureImageStorage` | `1.2.840.10008.5.1.4.1.1.7` | Yes | Yes |
| `MultiframeSingleBitSecondaryCaptureImageStorage` | `1.2.840.10008.5.1.4.1.1.7.1` | Yes | Yes |
| `MultiframeGrayscaleByteSecondaryCaptureImageStorage` | `1.2.840.10008.5.1.4.1.1.7.2` | Yes | Yes |
| `MultiframeGrayscaleWordSecondaryCaptureImageStorage` | `1.2.840.10008.5.1.4.1.1.7.3` | Yes | Yes |
| `MultiframeTrueColorSecondaryCaptureImageStorage` | `1.2.840.10008.5.1.4.1.1.7.4` | Yes | Yes |
| `RETIRED_VLImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1` | Yes | Yes |
| `VLEndoscopicImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.1` | Yes | Yes |
| `VideoEndoscopicImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.1.1` | Yes | Yes |
| `VLMicroscopicImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.2` | Yes | Yes |
| `VideoMicroscopicImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.2.1` | Yes | Yes |
| `VLSlideCoordinatesMicroscopicImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.3` | Yes | Yes |
| `VLPhotographicImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.4` | Yes | Yes |
| `VideoPhotographicImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.4.1` | Yes | Yes |
| `OphthalmicPhotography8BitImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.5.1` | Yes | Yes |
| `OphthalmicPhotography16BitImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.5.2` | Yes | Yes |
| `StereometricRelationshipStorage` | `1.2.840.10008.5.1.4.1.1.77.1.5.3` | Yes | Yes |
| `OphthalmicTomographyImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.5.4` | Yes | Yes |
| `WideFieldOphthalmicPhotographyStereographicProjectionImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.5.5` | Yes | Yes |
| `WideFieldOphthalmicPhotography3DCoordinatesImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.5.6` | Yes | Yes |
| `OphthalmicOpticalCoherenceTomographyEnFaceImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.5.7` | Yes | Yes |
| `OphthalmicOpticalCoherenceTomographyBscanVolumeAnalysisStorage` | `1.2.840.10008.5.1.4.1.1.77.1.5.8` | Yes | Yes |
| `VLWholeSlideMicroscopyImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.6` | Yes | Yes |
| `DermoscopicPhotographyImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.7` | Yes | Yes |
| `ConfocalMicroscopyImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.8` | Yes | Yes |
| `ConfocalMicroscopyTiledPyramidalImageStorage` | `1.2.840.10008.5.1.4.1.1.77.1.9` | Yes | Yes |
| `RETIRED_VLMultiframeImageStorage` | `1.2.840.10008.5.1.4.1.1.77.2` | Yes | Yes |
| `LensometryMeasurementsStorage` | `1.2.840.10008.5.1.4.1.1.78.1` | Yes | Yes |
| `AutorefractionMeasurementsStorage` | `1.2.840.10008.5.1.4.1.1.78.2` | Yes | Yes |
| `KeratometryMeasurementsStorage` | `1.2.840.10008.5.1.4.1.1.78.3` | Yes | Yes |
| `SubjectiveRefractionMeasurementsStorage` | `1.2.840.10008.5.1.4.1.1.78.4` | Yes | Yes |
| `VisualAcuityMeasurementsStorage` | `1.2.840.10008.5.1.4.1.1.78.5` | Yes | Yes |
| `SpectaclePrescriptionReportStorage` | `1.2.840.10008.5.1.4.1.1.78.6` | Yes | Yes |
| `OphthalmicAxialMeasurementsStorage` | `1.2.840.10008.5.1.4.1.1.78.7` | Yes | Yes |
| `IntraocularLensCalculationsStorage` | `1.2.840.10008.5.1.4.1.1.78.8` | Yes | Yes |
| `MacularGridThicknessAndVolumeReportStorage` | `1.2.840.10008.5.1.4.1.1.79.1` | Yes | Yes |
| `RETIRED_StandaloneOverlayStorage` | `1.2.840.10008.5.1.4.1.1.8` | Yes | Yes |
| `OphthalmicVisualFieldStaticPerimetryMeasurementsStorage` | `1.2.840.10008.5.1.4.1.1.80.1` | Yes | Yes |
| `OphthalmicThicknessMapStorage` | `1.2.840.10008.5.1.4.1.1.81.1` | Yes | Yes |
| `CornealTopographyMapStorage` | `1.2.840.10008.5.1.4.1.1.82.1` | Yes | Yes |
| `DRAFT_SRTextStorage` | `1.2.840.10008.5.1.4.1.1.88.1` | Yes | Yes |
| `BasicTextSRStorage` | `1.2.840.10008.5.1.4.1.1.88.11` | Yes | Yes |
| `DRAFT_SRAudioStorage` | `1.2.840.10008.5.1.4.1.1.88.2` | Yes | Yes |
| `EnhancedSRStorage` | `1.2.840.10008.5.1.4.1.1.88.22` | Yes | Yes |
| `DRAFT_SRDetailStorage` | `1.2.840.10008.5.1.4.1.1.88.3` | Yes | Yes |
| `ComprehensiveSRStorage` | `1.2.840.10008.5.1.4.1.1.88.33` | Yes | Yes |
| `Comprehensive3DSRStorage` | `1.2.840.10008.5.1.4.1.1.88.34` | Yes | Yes |
| `ExtensibleSRStorage` | `1.2.840.10008.5.1.4.1.1.88.35` | Yes | Yes |
| `DRAFT_SRComprehensiveStorage` | `1.2.840.10008.5.1.4.1.1.88.4` | Yes | Yes |
| `ProcedureLogStorage` | `1.2.840.10008.5.1.4.1.1.88.40` | Yes | Yes |
| `MammographyCADSRStorage` | `1.2.840.10008.5.1.4.1.1.88.50` | Yes | Yes |
| `KeyObjectSelectionDocumentStorage` | `1.2.840.10008.5.1.4.1.1.88.59` | Yes | Yes |
| `ChestCADSRStorage` | `1.2.840.10008.5.1.4.1.1.88.65` | Yes | Yes |
| `XRayRadiationDoseSRStorage` | `1.2.840.10008.5.1.4.1.1.88.67` | Yes | Yes |
| `RadiopharmaceuticalRadiationDoseSRStorage` | `1.2.840.10008.5.1.4.1.1.88.68` | Yes | Yes |
| `ColonCADSRStorage` | `1.2.840.10008.5.1.4.1.1.88.69` | Yes | Yes |
| `ImplantationPlanSRStorage` | `1.2.840.10008.5.1.4.1.1.88.70` | Yes | Yes |
| `AcquisitionContextSRStorage` | `1.2.840.10008.5.1.4.1.1.88.71` | Yes | Yes |
| `SimplifiedAdultEchoSRStorage` | `1.2.840.10008.5.1.4.1.1.88.72` | Yes | Yes |
| `PatientRadiationDoseSRStorage` | `1.2.840.10008.5.1.4.1.1.88.73` | Yes | Yes |
| `PlannedImagingAgentAdministrationSRStorage` | `1.2.840.10008.5.1.4.1.1.88.74` | Yes | Yes |
| `PerformedImagingAgentAdministrationSRStorage` | `1.2.840.10008.5.1.4.1.1.88.75` | Yes | Yes |
| `EnhancedXRayRadiationDoseSRStorage` | `1.2.840.10008.5.1.4.1.1.88.76` | Yes | Yes |
| `WaveformAnnotationSRStorage` | `1.2.840.10008.5.1.4.1.1.88.77` | Yes | Yes |
| `RETIRED_StandaloneCurveStorage` | `1.2.840.10008.5.1.4.1.1.9` | Yes | Yes |
| `DRAFT_WaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.1` | Yes | Yes |
| `TwelveLeadECGWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.1.1` | Yes | Yes |
| `GeneralECGWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.1.2` | Yes | Yes |
| `AmbulatoryECGWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.1.3` | Yes | Yes |
| `General32BitECGWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.1.4` | Yes | Yes |
| `WaveformPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.9.100.1` | Yes | Yes |
| `WaveformAcquisitionPresentationStateStorage` | `1.2.840.10008.5.1.4.1.1.9.100.2` | Yes | Yes |
| `HemodynamicWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.2.1` | Yes | Yes |
| `CardiacElectrophysiologyWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.3.1` | Yes | Yes |
| `BasicVoiceAudioWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.4.1` | Yes | Yes |
| `GeneralAudioWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.4.2` | Yes | Yes |
| `ArterialPulseWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.5.1` | Yes | Yes |
| `RespiratoryWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.6.1` | Yes | Yes |
| `MultichannelRespiratoryWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.6.2` | Yes | Yes |
| `RoutineScalpElectroencephalogramWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.7.1` | Yes | Yes |
| `ElectromyogramWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.7.2` | Yes | Yes |
| `ElectrooculogramWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.7.3` | Yes | Yes |
| `SleepElectroencephalogramWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.7.4` | Yes | Yes |
| `BodyPositionWaveformStorage` | `1.2.840.10008.5.1.4.1.1.9.8.1` | Yes | Yes |
| `ContentAssessmentResultsStorage` | `1.2.840.10008.5.1.4.1.1.90.1` | Yes | Yes |
| `MicroscopyBulkSimpleAnnotationsStorage` | `1.2.840.10008.5.1.4.1.1.91.1` | Yes | Yes |
| `DRAFT_RTBeamsDeliveryInstructionStorage` | `1.2.840.10008.5.1.4.34.1` | Yes | Yes |
| `RTBrachyApplicationSetupDeliveryInstructionStorage` | `1.2.840.10008.5.1.4.34.10` | Yes | Yes |
| `RTBeamsDeliveryInstructionStorage` | `1.2.840.10008.5.1.4.34.7` | Yes | Yes |
| `HangingProtocolStorage` | `1.2.840.10008.5.1.4.38.1` | Yes | Yes |
| `ColorPaletteStorage` | `1.2.840.10008.5.1.4.39.1` | Yes | Yes |
| `GenericImplantTemplateStorage` | `1.2.840.10008.5.1.4.43.1` | Yes | Yes |
| `ImplantAssemblyTemplateStorage` | `1.2.840.10008.5.1.4.44.1` | Yes | Yes |
| `ImplantTemplateGroupStorage` | `1.2.840.10008.5.1.4.45.1` | Yes | Yes |

**A.3 Query/Retrieve (C-FIND, C-MOVE, C-GET) and Modality Worklist**

| SOP Class name | SOP Class UID | SCP | SCU |
| --- | --- | :-: | :-: |
| `PatientRootQueryRetrieveInformationModelFIND` | `1.2.840.10008.5.1.4.1.2.1.1` | Yes | Yes |
| `PatientRootQueryRetrieveInformationModelMOVE` | `1.2.840.10008.5.1.4.1.2.1.2` | Yes | Yes |
| `PatientRootQueryRetrieveInformationModelGET` | `1.2.840.10008.5.1.4.1.2.1.3` | Yes | Yes |
| `StudyRootQueryRetrieveInformationModelFIND` | `1.2.840.10008.5.1.4.1.2.2.1` | Yes | Yes |
| `StudyRootQueryRetrieveInformationModelMOVE` | `1.2.840.10008.5.1.4.1.2.2.2` | Yes | Yes |
| `StudyRootQueryRetrieveInformationModelGET` | `1.2.840.10008.5.1.4.1.2.2.3` | Yes | Yes |
| `FINDModalityWorklistInformationModel` | `1.2.840.10008.5.1.4.31` | Yes | No |

### Annex B — Accepted Transfer Syntaxes (48)

Verbatim from the vendor document: Orthanc will accept and negotiate presentation contexts for all supported SOP Classes using any of the following transfer syntaxes.

| Transfer syntax name (as in source) | Transfer syntax UID |
| --- | --- |
| `LittleEndianImplicitTransferSyntax` | `1.2.840.10008.1.2` |
| `LittleEndianExplicitTransferSyntax` | `1.2.840.10008.1.2.1` |
| `DeflatedLittleEndianExplicitTransferSyntax` | `1.2.840.10008.1.2.1.99` |
| `BigEndianExplicitTransferSyntax` | `1.2.840.10008.1.2.2` |
| `MPEG2MainProfileAtMainLevelTransferSyntax` | `1.2.840.10008.1.2.4.100` |
| `MPEG2MainProfileAtHighLevelTransferSyntax` | `1.2.840.10008.1.2.4.101` |
| `MPEG4HighProfileLevel4_1TransferSyntax` | `1.2.840.10008.1.2.4.102` |
| `MPEG4BDcompatibleHighProfileLevel4_1TransferSyntax` | `1.2.840.10008.1.2.4.103` |
| `MPEG4HighProfileLevel4_2_For2DVideoTransferSyntax` | `1.2.840.10008.1.2.4.104` |
| `MPEG4HighProfileLevel4_2_For3DVideoTransferSyntax` | `1.2.840.10008.1.2.4.105` |
| `MPEG4StereoHighProfileLevel4_2TransferSyntax` | `1.2.840.10008.1.2.4.106` |
| `HEVCMainProfileLevel5_1TransferSyntax` | `1.2.840.10008.1.2.4.107` |
| `HEVCMain10ProfileLevel5_1TransferSyntax` | `1.2.840.10008.1.2.4.108` |
| `JPEGXLLosslessTransferSyntax` | `1.2.840.10008.1.2.4.110` |
| `JPEGXLJPEGRecompressionTransferSyntax` | `1.2.840.10008.1.2.4.111` |
| `JPEGXLTransferSyntax` | `1.2.840.10008.1.2.4.112` |
| `HighThroughputJPEG2000LosslessOnlyTransferSyntax` | `1.2.840.10008.1.2.4.201` |
| `HighThroughputJPEG2000withRPCLOptionsLosslessOnlyTransferSyntax` | `1.2.840.10008.1.2.4.202` |
| `HighThroughputJPEG2000TransferSyntax` | `1.2.840.10008.1.2.4.203` |
| `JPEGProcess1TransferSyntax` | `1.2.840.10008.1.2.4.50` |
| `JPEGProcess2_4TransferSyntax` | `1.2.840.10008.1.2.4.51` |
| `JPEGProcess3_5TransferSyntax` | `1.2.840.10008.1.2.4.52` |
| `JPEGProcess6_8TransferSyntax` | `1.2.840.10008.1.2.4.53` |
| `JPEGProcess7_9TransferSyntax` | `1.2.840.10008.1.2.4.54` |
| `JPEGProcess10_12TransferSyntax` | `1.2.840.10008.1.2.4.55` |
| `JPEGProcess11_13TransferSyntax` | `1.2.840.10008.1.2.4.56` |
| `JPEGProcess14TransferSyntax` | `1.2.840.10008.1.2.4.57` |
| `JPEGProcess15TransferSyntax` | `1.2.840.10008.1.2.4.58` |
| `JPEGProcess16_18TransferSyntax` | `1.2.840.10008.1.2.4.59` |
| `JPEGProcess17_19TransferSyntax` | `1.2.840.10008.1.2.4.60` |
| `JPEGProcess20_22TransferSyntax` | `1.2.840.10008.1.2.4.61` |
| `JPEGProcess21_23TransferSyntax` | `1.2.840.10008.1.2.4.62` |
| `JPEGProcess24_26TransferSyntax` | `1.2.840.10008.1.2.4.63` |
| `JPEGProcess25_27TransferSyntax` | `1.2.840.10008.1.2.4.64` |
| `JPEGProcess28TransferSyntax` | `1.2.840.10008.1.2.4.65` |
| `JPEGProcess29TransferSyntax` | `1.2.840.10008.1.2.4.66` |
| `JPEGProcess14SV1TransferSyntax` | `1.2.840.10008.1.2.4.70` |
| `JPEGLSLosslessTransferSyntax` | `1.2.840.10008.1.2.4.80` |
| `JPEGLSLossyTransferSyntax` | `1.2.840.10008.1.2.4.81` |
| `JPEG2000LosslessOnlyTransferSyntax` | `1.2.840.10008.1.2.4.90` |
| `JPEG2000TransferSyntax` | `1.2.840.10008.1.2.4.91` |
| `JPEG2000MulticomponentLosslessOnlyTransferSyntax` | `1.2.840.10008.1.2.4.92` |
| `JPEG2000MulticomponentTransferSyntax` | `1.2.840.10008.1.2.4.93` |
| `JPIPReferencedTransferSyntax` | `1.2.840.10008.1.2.4.94` |
| `JPIPReferencedDeflateTransferSyntax` | `1.2.840.10008.1.2.4.95` |
| `RLELosslessTransferSyntax` | `1.2.840.10008.1.2.5` |
| `RFC2557MimeEncapsulationTransferSyntax` | `1.2.840.10008.1.2.6.1` |
| `XMLTransferSyntax` | `1.2.840.10008.1.2.6.2` |

### Annex C — Configuration Options Referenced

| Option | Default in 1.13.1 | File |
| --- | --- | --- |
| `DicomServerEnabled` | `true` | `Configuration.json` |
| `DicomAet` | `ORTHANC` | `Configuration.json` |
| `DicomCheckCalledAet` | `false` | `Configuration.json` |
| `DicomPort` | `4242` | `Configuration.json` |
| `DicomCheckModalityHost` | `false` | `Configuration.json` |
| `DicomAlwaysAllowEcho` | `true` | `Configuration.json` |
| `DicomAlwaysAllowStore` | `true` | `Configuration.json` |
| `DicomAlwaysAllowFind` | `false` | `Configuration.json` |
| `DicomAlwaysAllowFindWorklist` | `false` | `Configuration.json` |
| `DicomAlwaysAllowGet` | `false` | `Configuration.json` |
| `DicomAlwaysAllowMove` | `false` | `Configuration.json` |
| `DicomModalities` | example entry `sample` | `Configuration.json` |
| `DicomModalitiesInDatabase` | `false` | `Configuration.json` |
| `DicomThreadsCount` | `4` | `Configuration.json` |
| `DicomTlsEnabled` | `false` | `Configuration.json` |
| `DicomTlsRemoteCertificateRequired` | `true` | `Configuration.json` |
| `MaximumPduLength` | `16384` | `AdvancedConfiguration.json` |
| `DicomScpTimeout` | `30` | `AdvancedConfiguration.json` |
| `DicomScuTimeout` | `10` | `AdvancedConfiguration.json` |
| `DicomAssociationCloseDelay` | `5` | `AdvancedConfiguration.json` |
| `DicomTlsMinimumProtocolVersion` | `0` | `AdvancedConfiguration.json` |
| `DicomTlsCiphersAccepted` | `[]` | `AdvancedConfiguration.json` |

Option names, defaults and semantics are reproduced from the commented reference configuration files of version 1.13.1, which are the authoritative option documentation.

### Annex D — Sources

| Content | Source URL | Retrieved |
| --- | --- | --- |
| SOP Classes, transfer syntaxes, selection policy, implementation notes | <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/OrthancServer/Resources/DicomConformance.txt> | 2026-12-19 |
| DICOM network protocol, AETs, ports, associations | <https://orthanc.uclouvain.be/book/dicom-guide.html> | 2026-12-19 |
| Configuration behaviour | <https://orthanc.uclouvain.be/book/users/configuration.html> | 2026-12-19 |
| REST API (anonymization, DICOM SCU over REST) | <https://orthanc.uclouvain.be/book/users/rest.html> | 2026-12-19 |
| Option names and defaults | <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/OrthancServer/Resources/Configuration.json> and `.../AdvancedConfiguration.json` | 2026-12-19 |
| Version, release date, renaming of this document | <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/NEWS> | 2026-12-19 |
| Entry point to the official documentation | <https://www.orthanc-server.com/static.php?page=documentation> | 2026-12-19 |

Document generated on 2026-12-20. Revision history: 1.0 — initial issue, derived from Orthanc 1.13.1 documentation.
