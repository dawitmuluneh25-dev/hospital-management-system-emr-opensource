# DICOM conformance statement (scope and disclaimer)

> **Source:** <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/OrthancServer/Resources/DicomConformance.txt>  
> **Retrieved:** 2026-12-19 15:10 (Africa/Addis_Ababa, UTC+03:00)  
> **Content:** reproduced from the official Orthanc documentation; wording is not paraphrased.

## Document identity

The primary conformance document shipped with Orthanc is
`OrthancServer/Resources/DicomConformance.txt`.

| Item | Value |
| --- | --- |
| Title used inside the file | DICOM Conformance Summary of Orthanc |
| Repository location | `OrthancServer/Resources/DicomConformance.txt` |
| Version tag used for this knowledge base | `Orthanc-1.13.1` |
| File as browsed (HTML) | <https://orthanc.uclouvain.be/hg/orthanc/file/Orthanc-1.13.1/OrthancServer/Resources/DicomConformance.txt> |
| File as downloaded (raw text) | <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/OrthancServer/Resources/DicomConformance.txt> |
| Retrieval date | 2026-12-19 |

## Statement about the status of this document (verbatim)

This document is a summary of the SOP Classes and transfer syntaxes
supported by Orthanc, together with a short description of the
transfer syntax selection policy implemented by Orthanc.

It is *not* a formal DICOM Conformance Statement (DCS) in the sense of
the DICOM standard, i.e., as defined by DICOM PS3.2 (either the
pre-2023 Annex A format, such as in DICOM PS3.2-2022d, or the current
Annex N format). It does not follow the structure, and it does not
contain all of the information, required of a formal DCS. Vendors and
integrators who need a full DCS for a specific Orthanc-based product
should refer to that product's own documentation.

## Naming note for version 1.13.1

The official release notes for core version 1.13.1 (2026-11-17) record that the
document was renamed, which is why the file and page titles now say
"summary" and not "statement":

> Renamed the "DICOM conformance statement" of Orthanc as "DICOM conformance
> summary", as it is not a formal DICOM Conformance Statement in the sense of
> DICOM PS3.2, but only a summary of supported SOP Classes and Transfer
> Syntaxes (thanks Jörg Riesmeier).

Source: <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/NEWS>, section "Version 1.13.1 (2026-11-17)".

## How this file is split across the knowledge base

Each banner section of `DicomConformance.txt` appears exactly once in this
knowledge base; per-service C-Echo / C-Store / C-Find / C-Move / C-Get
sections that were duplicated between the SCP and SCU listings are merged
into a single table with an SCP role column and an SCU role column.

| Section in the source file | Reproduced in |
| --- | --- |
| Echo SCP Conformance | [`02-sop-classes/supported-sop-classes.md`](../02-sop-classes/supported-sop-classes.md) |
| Store SCP Conformance | [`02-sop-classes/supported-sop-classes.md`](../02-sop-classes/supported-sop-classes.md) |
| Find SCP Conformance | [`02-sop-classes/supported-sop-classes.md`](../02-sop-classes/supported-sop-classes.md) |
| Move SCP Conformance | [`02-sop-classes/supported-sop-classes.md`](../02-sop-classes/supported-sop-classes.md) |
| Get SCP Conformance | [`02-sop-classes/supported-sop-classes.md`](../02-sop-classes/supported-sop-classes.md) |
| Echo SCU Conformance | [`02-sop-classes/supported-sop-classes.md`](../02-sop-classes/supported-sop-classes.md) |
| Store SCU Conformance | [`02-sop-classes/supported-sop-classes.md`](../02-sop-classes/supported-sop-classes.md) |
| Find SCU Conformance | [`02-sop-classes/supported-sop-classes.md`](../02-sop-classes/supported-sop-classes.md) |
| Move SCU Conformance | [`02-sop-classes/supported-sop-classes.md`](../02-sop-classes/supported-sop-classes.md) |
| Get SCU Conformance | [`02-sop-classes/supported-sop-classes.md`](../02-sop-classes/supported-sop-classes.md) |
| Transfer Syntaxes | [`04-transfer-syntaxes/transfer-syntaxes.md`](../04-transfer-syntaxes/transfer-syntaxes.md) |
| Implementation notes | [`01-conformance-statement/README.md`](../01-conformance-statement/README.md) |

## Implementation notes (verbatim)

The information above about the SCP support is readily extracted from
the function "Orthanc::Internals::AcceptAssociation()" from file
"OrthancFramework/Sources/DicomNetworking/Internals/CommandDispatcher.cpp".

The information above about the SCU support is derived from the
classes "Orthanc::DicomControlUserConnection" and
"Orthanc::DicomStoreUserConnection" from file
"OrthancFramework/Sources/DicomNetworking/DicomControlUserConnection.cpp" and
"OrthancFramework/Sources/DicomNetworking/DicomStoreUserConnection.cpp".
