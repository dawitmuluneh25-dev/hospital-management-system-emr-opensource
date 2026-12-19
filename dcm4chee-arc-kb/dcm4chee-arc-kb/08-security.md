---
id: security
title: Security - profiles, association-level, application-level, de-identification, audit
source: https://dcm4chee-arc-cs.readthedocs.io/en/latest/security.html
section: "7"
tags: [tls, ldap, audit, syslog, hl7, keycloak, oidc, access-control-id, deidentification, confidentiality-profile, ntp, dhcp]
use_when: Security reviews, TLS setup questions, audit trail integration (syslog), de-identification expectations, access restrictions.
---

# 7 Security

## 7.1 Security profiles (DICOM PS3.15)

| Profile | Support |
| --- | --- |
| Secure Transport Connection | **Basic TLS** (Annex B.1) and **AES TLS** (Annex B.3). **TLS 1.0, 1.1, 1.2 enabled by default**, 1.2 preferred. Other cipher suites than the two AES-profile ones may be configured, e.g. `TLS_RSA_WITH_AES_128_CBC_SHA`, `TLS_RSA_WITH_3DES_EDE_CBC_SHA`. TLS can secure **DIMSE, HL7 v2 and HTTP**. TLS ports are configurable. Private key + certificate come from a local **PKCS12 or JKS** keystore; CA certs for validating peers from a local **JKS** keystore **or the central LDAP server** |
| Network Address Management | Basic: DHCP client and DNS client, via the OS |
| Time Synchronization | Basic: DHCP client and **NTP client**, via the OS |
| Application Configuration Management | **LDAP client**; any LDAP v3 server; shared by multiple archive instances and optionally external DICOM apps |
| Audit Trail Message Format | PS3.15 Annex A.5 |
| Audit Trail Transmission | **SYSLOG-TLS** (Annex A.6) and **SYSLOG-UDP** (Annex A.7) |
| Attribute Confidentiality | **Basic Application Level Confidentiality Profile** (Annex E.2) |

### Audit message catalogue (7.1.5.1.1, sample messages not ingested)

Pages under `https://dcm4chee-arc-cs.readthedocs.io/en/latest/security/audit/`: `general-message`, `begin-transferring-dicom-instances`,
`dicom-instances-transferred`, `dicom-instances-accessed`, `dicom-study-deleted`, `patient-record`, `procedure-record`, `security-alert`,
`query`, `application-activity`, `data-export`, `user-authentication`, `audit-log-used` (each `.html`).
Coverage visible from the index: retrieve via C-GET/C-MOVE/REST export/scheduler export/WADO-RS/multi-study; store via C-STORE, HL7 ORU,
STOW; study reimport; storage commitment (REST, scheduler, SCU triggered, multi-study, failure); storage verification; update study/series;
expiration-date and access-control-ID updates; retrieve from external archive; HL7 prefetch; study size calculation; partial/complete
rejection (REST, rejection note over C-STORE/STOW-RS, expired-study scheduler, same-SOP-UID-different-study), retention-policy application;
fallback C-MOVE SCP; study deletion (REST, patient delete, purge scheduler); patient/procedure record events (DICOM, HL7, REST,
scheduler, PDQ DICOM/FHIR/HL7, HL7 forwarding, PAM-RS, MWL create/update/delete/SPS state); **security alerts** (connection/association
failed or rejected, software configuration changes, task delete/cancel/reschedule, Keycloak events: password update, super-user login,
admin events); queries (QIDO-RS, C-FIND, HL7/FHIR PDQ); application start/stop; data export; user authentication; audit log used.
Special integrations named: AGFA IMPAX report import, QStar, XDS-I RAD-69.

### Basic Application Level Confidentiality (de-identification), 7.1.6

- Supported **options**: *Retain Longitudinal Temporal Information Full Dates* (E.3.6), *Retain Device Identity* (E.3.8),
  *Retain UIDs* (E.3.9), *Retain Institution Identity* (E.3.11).
- **Removed** in addition to the Part 15 table: dcm4che private attributes in group **7777** (patient/study/series/instance create, update,
  receive, access, expiration, rejection state, completeness, failed retrieves, access control ID, storage IDs, sizes, sending AE title of series,
  metadata storage fields, storage id/path/transfer syntax/size/digest, other storage sequence, X Road person/data status), and these standard
  attributes (X action): Human Performer Code Sequence (0040,4009), Issuer of Accession Number Sequence (0008,0051), Issuer of Admission ID
  Sequence (0038,0014), Issuer of Patient ID Qualifiers Sequence (0010,0024), Patient's Size Code Sequence (0010,1021), Requesting Physician
  Identification Sequence (0032,1031), Requesting Service Code Sequence (0032,1034), Series Description Code Sequence (0008,103F); and,
  unless the Full Dates option is configured, Instance Creation Date (0008,0012) and Time (0008,0013).
- **Dummy values** (Table 7.82): dates (Series, Content, Birth, Acquisition, Admitting, Study date) `19991111`; DateTimes `19991111111111`; times
  `111111`; the LO attributes (Patient ID, Institution Name, Protocol Name, Device Serial Number, order numbers, ...) get `REMOVED`. For the CS, SH,
  UI and PN rows (Patient's Name, Patient's Sex, Station Name, Accession Number, Study ID, Dose Reference UID, Operators' Name, Referring Physician's
  Name, ...) the source leaves the value cell blank, which most likely means the same `REMOVED` (not stated explicitly).
- **Encrypted attribute data sets for re-identification: NOT supported.**
- **UID replacement**: derived from the original UID via RFC 4122 name-based UUID, encoded under OID 2.25, so equal original UIDs map to equal
  new UIDs **across objects, studies and patients** (referential integrity across the whole archive).

## 7.2 Association-level security

- Checks the **Called AE Title**. Each AE can accept only a list of **Calling AE Titles**, and optionally the requester **IP address** is checked.
- Each AE can allow only a list of **Move Destinations** in C-MOVE.
- **Access Control ID**: an AE can assign a particular ID to received studies, optionally depending on the Sending AE Title or **any attribute of
  the first received object**. An AE can hide studies from Q/R whose ID does not match its list.
- AE can hide objects rejected by IOCM Rejection Notes from Q/R, depending on the Rejection Note's KOS Document Title.
- **HL7 v2**: can check Receiving Application/Facility; each HL7 Application can accept messages only from listed Sending Application/Facility.

## 7.3 Application-level security

RESTful services and the Web UI can be secured with **OpenID Connect using Keycloak** as the Authentication Server. (Nothing else is specified.)
