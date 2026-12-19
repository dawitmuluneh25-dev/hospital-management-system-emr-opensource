---
id: web-services
title: STOW-RS, QIDO-RS, WADO-URI, WADO-RS, WADO-WS specifications
source: https://dcm4chee-arc-cs.readthedocs.io/en/latest/networking/specs/qido-rs/qido-rs.html
section: "4.2.4 - 4.2.8"
tags: [stow-rs, qido-rs, wado-uri, wado-rs, wado-ws, dicomweb, http, rest, soap, xds-i, media-types, status-codes]
use_when: Building DICOMweb/WADO clients against the archive, choosing media types, interpreting HTTP status codes, or finding the right URL.
---

# Web services

## Endpoint URLs

| Service | URL pattern |
| --- | --- |
| STOW-RS, QIDO-RS, WADO-RS | `http[s]://<host>:<port>/dcm4chee-arc/aets/{AETitle}/rs` (QIDO example in source: `http://localhost:8080/dcm4chee-arc/aets/{AETitle}/rs`) |
| WADO-URI | `http[s]://<host>:<port>/dcm4chee-arc/aets/{AETitle}/wado` |
| WADO-WS (both operations) | `http[s]://<host>:<port>/dcm4chee-arc/xdsi/ImagingDocumentSource` |

Replace `{AETitle}` with the configured AE title. All RS services: "all standard RS connection policies apply, no extensions for RS options".
Max simultaneous HTTP requests: unlimited by default, configurable (every service).

## STOW-RS (4.2.4)

- Accept header restricted to `application/dicom` or `application/dicom+xml`. Transfer syntaxes and SOP Classes as the Storage AE (`02-...`).
- **HTTP status**: 200 all stored; **202** some stored, warnings/failures for others (see XML response body); 400 bad syntax; 401 not
  authenticated; 403 forbidden (e.g. insufficient privileges); **409** conflict (e.g. unsupported SOP Class or Study Instance UID mismatch,
  or mixed reasons); **503** busy / out of resources.
- **Failure Reason (0008,1197)** codes (Table 4.49): A700, A770-A779, C409, C499, 0124, A900, C000, B000 (warning, disabled by default) as in
  `03-storage-ae.md`, **plus `A922` (43298) Missing Bulkdata: no bulkdata file in the request body**. The C-STORE codes A77A (study deletion in
  progress), A77B (relational mismatch) and 0110 (processing failure) are **not listed** for STOW-RS in the source.

## QIDO-RS (4.2.5)

- Media types: `multipart/related; type=application/dicom+xml` or `application/json`. **Limit and offset supported.** Relational queries:
  supported for Series and Instances, **not** for Patients. Search levels: Patients, Studies, Series, Instances.
- Matching letters: `S` single value, `L` UID list, `U` universal (if only U is supported the attribute can only be an `includefield`),
  `*` wildcard, `R` range, `SEQUENCE`, `NONE` (no matching but returned on every request), `UNIQUE` (unique key of the level).
- **Person Name (PN) matching**: "fuzzy" only for PN VR; if all characters of the name are upper case, matching is **case-insensitive**,
  otherwise **case-sensitive**; literal and wildcard supported, no other fuzzy forms. Applies to Referring Physician's Name (0008,0090),
  Patient's Name (0010,0010), Physicians of Record (0008,1048), Performing Physician's Name (0008,1050), Verifying Observer Name (0040,A075).
- HTTP: 200 OK; 400 cannot understand query; 401 not authorized; 403 forbidden (e.g. no single patient specified, insufficient privileges);
  **413 query too broad, narrower query or paging requested; returned for queries that do not specify Patient ID**; 503 service unavailable.

| Level | Matchable (S,*,U unless noted) | Return-only (NONE) |
| --- | --- | --- |
| Study | Study Instance UID (UNIQUE); Study ID (0020,0010); Study Date/Time (R); Study Description; Accession Number; Referring Physician's Name; Institution Name; Station Name; Body Part Examined; SOP Classes in Study (0008,0062); Institutional Department Name; Series Description; Sending AE Title of Series; Patient Name; Patient ID; Issuer of Patient ID (UNIQUE); Modality (0008,0061); Failed SOP Instance UID List (L) | Procedure Code Sequence, Patient Age/Size/Weight, Occupation, Additional Patient History, Physicians of Record, Retrieve URL (0008,1190), Retrieve AE Title, Instance Availability, Number of Study Related Series (0020,1206), Number of Study Related Instances (0020,1208) |
| Series | Series Instance UID (UNIQUE); Series Number; Modality (0008,0060); Body Part Examined; PPS Start Date/Time (R); Performing Physician Name; Station Name; Series Description; Institutional Dept Name; Institution Name; Request Attributes Sequence (Accession Number, Requesting Service/Physician, Requested Procedure ID, Study Instance UID, Scheduled Procedure ID); Institution Code Sequence; Sending AE Title of Series; Failed SOP Instance UID List (L) | Laterality, Manufacturer, Manufacturer Model Name, Referenced PPS Sequence, Retrieve URL/AE Title, Instance Availability, Number of Series Related Instances (0020,1209) |
| Instance | SOP Class UID (L); SOP Instance UID (UNIQUE); Content Date/Time (R); Instance Number; Concept Name Code Sequence; Verifying Observer Sequence (name, date-time R); Completion Flag; Verification Flag; Content Sequence (Value Type, Concept Name, Relationship Type, Concept Code, Text Value) | Image Type, Observation DateTime, Referenced Series Sequence, Number of Frames, Rows, Columns, Bits Allocated, Referenced Request Sequence, Document Title, MIME Type, Content Label/Description, Presentation Creation Date/Time, Content Creator's Name, Retrieve URL/AE Title, Instance Availability |
| Patient | Patient Name, Patient ID, Birth Date (R), Sex, Issuer of Patient ID | long patient/clinical-trial/species list incl. Retrieve URL/AE Title, Instance Availability |

## WADO-URI (4.2.6)

- HTTP **GET only**; unknown HTTP header parameters ignored. If no supported transfer syntax requested, instance returned in **Implicit VR LE**.
- **Retrieve Imaging Document Set**: SOP Classes as Q/R AE.
- **Retrieve Rendered**: formats **JPEG, GIF, PDF for image IODs; PDF for non-image IODs**. Rows > 0; Columns > 0; Region: none;
  Window Center: whole window within pixel value range; **Window Width > 4** and whole window within range; Image Quality, Annotation: no
  restrictions; compression available: JPEG.
- **Retrieve Imaging Document Set Metadata: Not Supported.**

## WADO-RS (4.2.7)

| Operation | Accept types (multipart/related;type=...) | SOP Class restriction |
| --- | --- | --- |
| Retrieve Study / Series / Instance | `application/dicom`, `application/octet-stream`, `application/pdf`, `image/jpeg`, `image/jp2`, `image/jpx`, `image/x-dicom+rle`, `image/x-jls`, `text/xml`, `video/mpeg`, `video/mp4`; plus plain `application/zip` | Storage AE SOP Classes |
| Retrieve Frames | same list **without** `application/dicom` | **Multi-frame image objects only** |
| Retrieve Bulk Data | same as frames | Storage AE SOP Classes |
| Retrieve Metadata (Study/Series/Instance) | `multipart/related;type=application/dicom+xml`, `application/dicom+json`, `application/json`; `Accept-Encoding`: gzip, deflate or identity | Storage AE SOP Classes |

`transfer-syntax` Accept parameter: any in the Q/R transfer-syntax tables (`02-...`).

## WADO-WS (4.2.8), SOAP / XDS-I

Operations: **RetrieveImagingDocumentSet** (action `urn:ihe:rad:2009:RetrieveImagingDocumentSet`) and **RetrieveRenderedImagingDocumentSet**
(action `urn:dicom:wado:ws:2011:RetrieveRenderedImagingDocumentSet`). Request = MTOM/XOP multipart; request carries `StudyRequest` >
`SeriesRequest` > `DocumentRequest`/`RenderedDocumentRequest` (RepositoryUniqueId, DocumentUniqueId, optional Rows, Columns, WindowWidth,
WindowCenter, ImageQuality, FrameNumber, ContentTypeList) and `TransferSyntaxUIDList`.

| Rendered request parameter | Supported |
| --- | --- |
| SOP Class (image SOP Classes), Rows, Columns, Window Center, Window Width, Image Quality | Yes |
| Content Type | Yes, **`image/jpeg` only** |
| Region, Annotation, Presentation UID, Presentation Series UID, Anonymize | **No** |

| Error code | Situation |
| --- | --- |
| `urn:dicom:wado:0002` | Web server does not support anonymization |
| `urn:dicom:wado:0006` | Does not support requested format or transfer syntax |
| `urn:dicom:wado:0007` | Requested instance(s) cannot be provided in requested format/TS |
| `urn:dicom:wado:0008` | Single image format not available for multi-frame images |
| `urn:dicom:wado:0012` | Invalid parameter value |
| `urn:dicom:wado:0013` | Unsupported parameter |
| `urn:dicom:wado:0014` | Processing failure |
| `urn:dicom:wado:0018` | Out of range frame number |

Success response status: `urn:oasis:names:tc:ebxml-regrep:ResponseStatusType:Success`; payload is an XOP-included part (`application/dicom` or `image/jpeg`).
