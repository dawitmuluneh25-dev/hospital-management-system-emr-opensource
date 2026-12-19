---
id: overview
title: Product overview, components and service summary
source: https://dcm4chee-arc-cs.readthedocs.io/en/latest/overview.html
section: Chapters 1-3
tags: [overview, dcm4che, wildfly, ldap, ihe, scu, scp, services, revision-history]
use_when: Need a one-screen picture of what the archive is, what it deploys on, and which services it provides vs consumes.
---

# Overview

*dcm4che DICOM Archive 5* (company: dcm4che.org; document version 5.36, Nov 06, 2026) is a networked system for archiving
DICOM objects: external systems send objects for permanent storage, query information about them, and retrieve the objects.
It supports various IHE Integration Profiles, specified in its IHE Integration Statement:
https://github.com/dcm4che/dcm4chee-arc-light/wiki/IHE-Integration-Statement

## Components and deployment (from 4.1.1)

- Core = a Java Enterprise Application in **WildFly AS** providing DICOM services (DUL), HTTP services, HL7 v2 over MLLP,
  proprietary RESTful services and an HTML5 Web UI.
- **Configuration backend**: any LDAP v3 server. **Database**: relational, for query and data management.
- **Object storage**: not in the DB. A separate storage backend: typically any file system, or cloud storage via Apache jclouds.
- **Logging/audit**: may go to the Elastic Stack.
- **Security of REST + UI**: OpenID Connect with Keycloak as Authentication Server.
- **Scale-out**: multiple instances of the Archive Application may share one LDAP server and one database; components may
  be spread over hosts. Components also ship as **Docker images**.
- Figures (system components, multi-host, Docker, data-flow diagrams) are SVG on the source site; not reproduced here.

## Service summary (Table 1.1, "User" = SCU/client role, "Provider" = SCP/server role)

| Family | User | Provider | Notes |
| --- | --- | --- | --- |
| Storage (all supported SOP Classes: image, video, SR, waveform, presentation state, RT, segmentation, encapsulated, private) | Yes | Yes | User = export/retrieve side (Q/R AE as C-STORE SCU); Provider = Storage AE (C-STORE SCP) |
| Patient Root Q/R - FIND, MOVE | Yes | Yes | **Conflicts with 4.2.2 table** (SCU "No"); see gotchas |
| Patient Root Q/R - GET | No | Yes | |
| Study Root Q/R - FIND, MOVE | Yes | Yes | |
| Study Root Q/R - GET | No | Yes | |
| Storage Commitment Push Model | Yes | Yes | Per 4.2.1 table: SCU No, SCP Yes |
| Modality Worklist - FIND | No | Yes | |
| Modality Performed Procedure Step | Yes | Yes | forwards MPPS (SCU) and receives (SCP) |
| UPS Push / Pull / Watch / Event SOP Class SCP | No | Yes | |
| Instance Availability Notification | Yes | No | |
| QIDO-RS (Patients, Studies, Series, Instances) | Yes | Yes | |
| STOW-RS Store Instances | Yes | Yes | |
| WADO-URI Retrieve (and Rendered) | Yes | Yes | |
| WADO-RS Study, Series, Instance, Frames, Bulkdata | No | Yes | |
| WADO-RS Metadata | Yes | Yes | |
| WADO-WS Retrieve (Rendered) Imaging Document Set | No | Yes | SOAP, XDS-I |
| UPS-RS: Create, Retrieve, Update, Change State, Request Cancellation, Subscribe/Unsubscribe Workitem, Worklist, Filtered Worklist, Suspend Subscription (Worklist, Filtered Worklist) | No | Yes | all 13 operations provider-only |

The "Transfer" block of Table 1.1 lists, by name, every supported storage SOP Class with User=Yes, Provider=Yes. It
includes retired and vendor-private classes. See `02-sop-classes-and-transfer-syntaxes.md`.

## Purpose and reading guidance (chapter 3)

- Audience: people who need to understand how the archive integrates into a healthcare facility (network policy owners and
  integrators). Integrators are expected to know DICOM.
- A conformance statement is only a *first-level* interoperability comparison. It does not replace validation tests with the
  actual peer equipment. The product took part in IHE testing; the IHE Integration Statement (above) helps validation.

## Revision history (Table 3.1)

| Document version | Date | Author | Description |
| --- | --- | --- | --- |
| 5.0.0 | Dec 06, 2015 | gz | Initial Draft |
| 5.10.5 | Aug 11, 2017 | gz | Correct Asynchronous Nature |
| 5.29.2 | Jan 2, 2023 | gz | Update Supported Storage SOP Classes and Transfer Syntaxes |

The site banner says 5.36 / Nov 06, 2026 and copyright 2015-2026; the table has not been extended past 5.29.2.
