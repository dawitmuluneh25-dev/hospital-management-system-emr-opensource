---
id: glossary
title: Glossary (Terms and Definitions, section 3.4)
source: https://dcm4chee-arc-cs.readthedocs.io/en/latest/introduction.html
section: "3.4"
tags: [glossary, dicom-terms]
use_when: Defining a DICOM term used in this KB.
---

# Glossary

| Term | Informal meaning (DICOM Standard is authoritative) |
| --- | --- |
| Abstract Syntax | Information agreed to be exchanged; generally a SOP Class |
| Application Entity (AE) | Endpoint of a DICOM exchange (network or media software); a device may have several |
| AE Title (AET) | Externally known name of an AE |
| Application Context | Type of communication between AEs (e.g. DICOM network protocol) |
| Association | Network channel between AEs |
| Attribute | Data element identified by a tag; may be a Sequence |
| IOD | Set of attributes comprising a type of object; attribute types 1, 2, 3, 1C, 2C |
| JPEG | Family of image compression techniques usable in DICOM |
| Media Application Profile | Specification of objects/encoding exchanged on removable media |
| Module | Logically related attribute group inside an IOD |
| Negotiation | First phase of association establishment: agree on data types and encoding |
| Presentation Context | Services used over an association: abstract syntaxes + transfer syntaxes |
| PDU | Packet of a DICOM message; devices declare max receivable size |
| Security Profile | Mechanisms (encryption, authentication, signatures) for confidentiality/integrity/availability |
| SCP / SCU | Service Class Provider (server) / User (client) |
| SOP Class | Service/Object Pair: the fundamental unit of DICOM interoperability |
| SOP Instance | A specific occurrence of an information object |
| Tag | 32-bit identifier (group, element); odd group = private |
| Transfer Syntax | Encoding for objects and messages |
| UID | Globally unique dotted-decimal identifier (ISO-8824 OID) |
| VR | Value Representation; Explicit vs Implicit VR |

Terms used in this KB but not defined upstream: **IOCM** (Imaging Object Change Management, IHE), **KOS** (Key Object Selection),
**MPPS**, **IAN**, **UPS**, **MWL**, **UWL**, **STOW/QIDO/WADO** (DICOMweb services), **XDS-I** (cross-enterprise document sharing for imaging),
**PDQ/PAM** (patient demographics query / patient administration management), **Access Control ID**, **Retention Period**.
