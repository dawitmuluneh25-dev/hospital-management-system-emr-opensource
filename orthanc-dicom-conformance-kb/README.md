# Orthanc DICOM Conformance Knowledge Base

A topic-organised copy of the official Orthanc DICOM documentation, compiled
from official sources only.

| | |
| --- | --- |
| **Retrieved on** | 2026-12-19 15:10 (Africa/Addis_Ababa, UTC+03:00) |
| **Orthanc version documented** | 1.13.1 (released 2026-11-17), REST API version 32 |
| **Entry point used** | <https://www.orthanc-server.com/static.php?page=documentation> |
| **Primary conformance document** | `DicomConformance.txt` at tag `Orthanc-1.13.1` |
| **Archive contents** | 19 files in 9 folders |

## What this archive is, and what it is not

The primary source is the **DICOM Conformance Summary of Orthanc**, not a formal
DICOM Conformance Statement. The source states this itself, and it is repeated
here because it governs how the document may be used:

> It is *not* a formal DICOM Conformance Statement (DCS) in the sense of the
> DICOM standard, i.e., as defined by DICOM PS3.2 (either the pre-2023 Annex A
> format, such as in DICOM PS3.2-2022d, or the current Annex N format). It does
> not follow the structure, and it does not contain all of the information,
> required of a formal DCS. Vendors and integrators who need a full DCS for a
> specific Orthanc-based product should refer to that product's own
> documentation.

Scope of this archive: the Orthanc core (version 1.13.1) and the Orthanc Book.
Orthanc plugins, viewers, the plugin SDK and third-party integrations are
outside the scope and are not described here — see
[`09-sources/source-manifest.md`](09-sources/source-manifest.md) for the list of
official pages that were deliberately left out.

## Folder structure

```
orthanc-dicom-conformance-kb/
├── README.md                       this index
├── 01-conformance-statement/
│   └── README.md                   document identity, PS3.2 disclaimer, naming change, section map
├── 02-sop-classes/
│   ├── supported-sop-classes.md    all SOP Classes per service, SCP and SCU in one table
│   └── sop-classes.csv             same data, one row per (service, role, SOP Class)
├── 03-services/
│   └── dicom-services.md           C-Echo / C-Store / C-Find / C-Move / C-Get role matrix
├── 04-transfer-syntaxes/
│   └── transfer-syntaxes.md        accepted transfer syntaxes, selection policy, related options
├── 05-networking/
│   └── dicom-network-protocol.md   associations, presentation contexts, ports, AETs, per-service usage
├── 06-configuration/
│   ├── configuration-overview.md   how Orthanc is configured (official page)
│   ├── dicom-configuration-reference.md   DICOM server, DICOM TLS, network topology sections, verbatim
│   ├── orthanc-configuration-1.13.1.json          complete default configuration file
│   └── orthanc-advanced-configuration-1.13.1.json complete advanced configuration file
├── 07-rest-api/
│   ├── 01-overview-and-resources.md      introduction, upload, browsing, downloads
│   ├── 02-find-changes-deletion.md       /tools/find, /changes, /exports, deletion
│   ├── 03-dicom-scu-operations.md        peering, C-Store, C-Echo, C-Move, C-Get, DIMSE status, C-Find
│   ├── 04-anonymization-and-modification.md
│   ├── rest-api-cheatsheet.md            every route with its OpenAPI link
│   └── advanced-rest-api.md              jobs, DICOM-ization, PDF/JPEG encapsulation, private tags, Prometheus
├── 08-version-information/
│   └── version-information.md      version, release date, API version, naming change, release notes
└── 09-sources/
    └── source-manifest.md          URLs, retrieval timestamp, byte sizes, SHA-256 of every source
```

## Where to look for what

| Question | File |
| --- | --- |
| Is Orthanc a conformant DICOM implementation, and what does the vendor claim? | [`01-conformance-statement/README.md`](01-conformance-statement/README.md) |
| Does Orthanc accept my SOP Class? | [`02-sop-classes/supported-sop-classes.md`](02-sop-classes/supported-sop-classes.md) (C-Store list, 200 entries) |
| Is Orthanc an SCP or an SCU for a given service? | [`03-services/dicom-services.md`](03-services/dicom-services.md) |
| Which transfer syntaxes are negotiated, and how is one chosen? | [`04-transfer-syntaxes/transfer-syntaxes.md`](04-transfer-syntaxes/transfer-syntaxes.md) (48 entries) |
| How do AETs, ports, associations and presentation contexts work? | [`05-networking/dicom-network-protocol.md`](05-networking/dicom-network-protocol.md) |
| Which option enables DICOM TLS, or accepts a modality without declaring it? | [`06-configuration/dicom-configuration-reference.md`](06-configuration/dicom-configuration-reference.md) |
| What is the exact HTTP route for C-Echo, C-Find or a download? | [`07-rest-api/`](07-rest-api/) |
| Which release introduced a given route or option? | [`08-version-information/version-information.md`](08-version-information/version-information.md) |
| Which URL did a statement come from? | [`09-sources/source-manifest.md`](09-sources/source-manifest.md) |

## Editorial rules applied

1. **Official sources only.** Every file is derived from the URLs listed in
   [`09-sources/source-manifest.md`](09-sources/source-manifest.md). Nothing was
   taken from third-party pages, blogs or forums, and no statement was inferred.
2. **Wording preserved.** Text, tables, code samples, option names, DICOM UIDs
   and URLs are reproduced as published. The only edits are structural:
   Markdown formatting, absolute URLs where the original used relative links,
   and headings re-levelled so each file reads on its own.
3. **Duplicates removed.** The source repeats each Query/Retrieve information
   model in both its SCP and SCU sections, and C-Store's SCU support is defined
   by reference to its SCP list. Those repetitions are merged into single
   tables with explicit `SCP` and `SCU` columns instead of being printed twice.
   The REST API chapter, published as one long page, is split once into four
   topical files; the split introduces no repeated text.
4. **Retrieval date recorded.** The date and the exact files retrieved, with
   SHA-256 hashes, are in the manifest, so a later reader can tell which state
   of the documentation this archive reflects.
5. **Boundaries stated.** Where the official material does not cover something,
   this archive does not fill the gap. The list of omitted official pages in the
   manifest makes the boundary explicit.

## Coverage of the primary source

Every banner section of `DicomConformance.txt` is present exactly once:

| Source section | Content | Reproduced in |
| --- | --- | --- |
| Echo SCP / Echo SCU | 1 SOP Class | `02-sop-classes` (C-Echo table, SCP and SCU) |
| Store SCP / Store SCU | 200 SOP Classes (180 current, 14 `RETIRED_`, 6 `DRAFT_`) | `02-sop-classes` (C-Store table) |
| Find SCP / Find SCU | 3 / 2 SOP Classes | `02-sop-classes` (C-Find table) |
| Move SCP / Move SCU | 2 SOP Classes | `02-sop-classes` (C-Move table) |
| Get SCP / Get SCU | 2 SOP Classes | `02-sop-classes` (C-Get table) |
| Transfer Syntaxes | 48 transfer syntaxes plus selection policy | `04-transfer-syntaxes` |
| Implementation notes | provenance of the lists inside the Orthanc source tree | `01-conformance-statement` |

## Note on the folder dates and versions

The documentation page points at tag `Orthanc-1.13.1`, which is the version this
archive reproduces. If the official documentation has moved on since
2026-12-19, treat every statement here as version-specific and re-check against the
current tag.

## Licensing and attribution

Orthanc is free and open-source software. Its source code is jointly
copyrighted by the University Hospital of Liège, Osimis S.A. and UCLouvain
under the GPLv3+ license, as stated on the official download page
(<https://www.orthanc-server.com/download.php>). The texts reproduced here remain the property of their authors and are
included for reference purposes with their source URLs.
