---
id: ae-model
title: Implementation model - AEs and their functional behaviour
source: https://dcm4chee-arc-cs.readthedocs.io/en/latest/networking/model/dataflow.html
section: "4.1"
tags: [ae, storage, query-retrieve, workflow, retention, rejection-note, iocm, access-control-id, coercion, fallback-archive, cache-archive]
use_when: Need to know what each Application Entity does and how storage, retention, rejection, export and forwarding behave.
---

# 4.1 Implementation Model

Network services are modelled as separate AEs, though they may share one AE Title, or one AE may have several instances
identified by different AE Titles with different configuration.

| AE / service | Role in one line |
| --- | --- |
| **Storage AE** | Receives images and other composite instances; accepts Storage Commitment requests |
| **Query/Retrieve AE** | Answers Patient/Study/Series/Instance queries; retrieves (C-MOVE/C-GET), exports, forwards retrieves |
| **Workflow AE** | Answers Scheduled Procedure Step queries (MWL/UPS), receives MPPS (optionally forwards to any remote AE), sends Instance Availability Notifications |
| **STOW-RS** | Receives DICOM objects or metadata + bulkdata via HTTP POST |
| **QIDO-RS** | Patient/Study/Series/Instance data of received objects via HTTP GET |
| **WADO-URI** | Individual DICOM objects as DICOM file or rendered to non-DICOM media, via HTTP GET |
| **WADO-RS** | Metadata, bulk data, or whole objects of a Study/Series/Instance via HTTP GET |
| **WADO-WS** | DICOM objects as file or rendered, via SOAP over HTTP |

Section **4.1.3 "Sequencing of Real-World Activities" is an empty `<TODO>` upstream.**

## Storage AE behaviour (4.1.2.1)

- **Storage form**: compressed images and non-image objects stored as received on the storage backend configured for the AE.
  Uncompressed images may be compressed per **configurable compression rules** before storing (with all attributes).
- **Database subset**: a configurable subset of attributes is extracted into the DB. These may be coerced by **coercion rules**
  on receive, or by data-management functions later.
- **Store permission**: if configured, on the first object of a study the AE asks an external RESTful service for permission;
  if denied, that object and all following objects of the study are refused.
- **Duplicates** (same SOP Instance UID): overwrite, store additionally, or ignore, depending on whether same source and/or same
  series. This lets sources without IOCM correct objects by re-sending the same UID. See `03-storage-ae.md` for the 5 policies.
- **Differing Patient/Study/Series attributes** in later objects: not updated at all, supplemented, supplemented+overwritten,
  or fully replaced (4 policies, per level).
- **Access Control ID**: AE can attach a configured ID to a received study. Q/R AEs can be limited to studies whose ID matches
  one of their configured IDs.
- **Retention**: if configured, sets the study's *Retention Period* from a *Study Retention Policy* (series may differ). If
  activated, expired studies/series are deleted automatically; manual deletion of not-yet-expired studies can be blocked.
- **Cache archive mode**: AE can delete least-recently-accessed studies when storage thresholds are hit.
- **Export**: received objects may be exported by configurable **export rules** (triggers: sending/receiving AE Titles and/or
  attribute values). Objects of a series/study can be accumulated and exported in one task. Export by DICOM storage is invoked
  by the Query/Retrieve AE.
- **Fallback retrieve**: objects may arrive at the Storage AE as the result of a forwarded retrieve (see Q/R); they are forwarded
  immediately to the final destination by the Q/R AE.
- **Notification**: receiving objects may trigger Instance Available Notifications via the Workflow AE.
- **Rejection Notes**: a received Key Object Selection (KOS) whose Document Title matches a configured Rejection Note code is
  treated as a Rejection Note; the referenced instances are marked rejected. The KOS itself is stored like any other object.

Default IOCM Rejection Note handling:

| Code | Meaning | Rejected instances | KOS | Subsequent occurrence of rejected instances |
| --- | --- | --- | --- | --- |
| `(113001, DCM, "Rejected for Quality Reasons")` | quality | Hide/Show depending on Q/R AE | shown | ignored |
| `(113037, DCM, "Rejected for Patient Safety Reasons")` | patient safety | hidden | shown | rejected |
| `(113038, DCM, "Incorrect Modality Worklist Entry")` | wrong MWL entry | hidden | shown | rejected |
| `(113039, DCM, "Data Retention Rejected for Quality Reasons")` | retention | hidden, KOS also hidden | hidden | reverts the rejection; rejected instances and KOS are deleted after a delay |

- **Storage Commitment**: for each object the AE does not only check the DB record; it **reads the object from storage,
  recalculates the checksum and compares with the DB checksum**. Commitment accepted only if they match. How long the archive
  is responsible is independent of commitment and depends on config, notably the Study Retention Policy. Commitment can even be
  accepted when acting as a cache archive.

## Query/Retrieve AE behaviour (4.1.2.2)

- Queries on Patient/Study/Series/Instance answered **from the database; storage backend is not accessed**. Only the configured
  attribute subset stored in the DB can be returned.
- Retrieve/transfer to remote AEs can originate from: a retrieve request (same or another AE), a configured **Export Rule**, or
  the **Web UI** (which uses a RESTful service that other web clients may use too).
- **Forwarding of retrieves** for which nothing is found locally to a configured other DICOM archive. Two modes:
  1. Preserve the original Move Destination AE Title: the other archive sends directly to the destination.
  2. Replace it with the AE Title of a Storage AE: the other archive sends to this archive, which forwards to the original
     destination. If the other archive reports incomplete transfer, the Study and Series are marked **incomplete** in the DB,
     and the next retrieve of that Study/Series retries from the other archive.

## Workflow AE (4.1.2.3)

One sentence upstream: processes Scheduled Procedure Step queries, receives MPPS and optionally forwards to any remote AE,
notifies remote AEs about availability of received instances.

## Web-service AEs (4.1.2.4 to 4.1.2.8)

One sentence each (see table above). Detailed specs in `06-web-services.md`.
