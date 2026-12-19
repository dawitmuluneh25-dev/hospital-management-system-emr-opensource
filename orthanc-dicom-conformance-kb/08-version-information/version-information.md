# Version information

> **Source:** <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/NEWS>  
> **Retrieved:** 2026-12-19 15:10 (Africa/Addis_Ababa, UTC+03:00)  
> **Content:** reproduced from the official Orthanc documentation; wording is not paraphrased.  
> **Note:** Every statement below is taken from the official download page, the release notes, or the documentation files that were retrieved.

## Version covered by this knowledge base

| Item | Value | Where it was observed |
| --- | --- | --- |
| Core version | Orthanc 1.13.1 | Official download page: "Latest core — Sources of Orthanc 1.13.1" (<https://www.orthanc-server.com/download.php>) |
| Release date of this version | 2026-11-17 | Release notes, heading "Version 1.13.1 (2026-11-17)" (<https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/NEWS>) |
| REST API version | 32 | Release notes, section "REST API": "API version upgraded to 32." |
| Conformance document | `OrthancServer/Resources/DicomConformance.txt` at tag `Orthanc-1.13.1` | Documentation page links the file at that exact tag (<https://www.orthanc-server.com/static.php?page=documentation>) |
| Documentation book | Orthanc Book (<https://orthanc.uclouvain.be/book/index.html>) | Linked from the documentation page |

## Why the version tag matters

The documentation page does not point at a "latest" branch of the conformance
file; it points at the tag `Orthanc-1.13.1`. The SOP Class list, the transfer
syntax list and the REST routes in this knowledge base are therefore the 1.13.1
state of the documentation, not a snapshot of an arbitrary development branch.

## Naming change introduced in 1.13.1

1.13.1 renamed the document from "DICOM conformance statement" to "DICOM
conformance summary", and the release notes state the reason explicitly:

> Renamed the "DICOM conformance statement" of Orthanc as "DICOM conformance
> summary", as it is not a formal DICOM Conformance Statement in the sense of
> DICOM PS3.2, but only a summary of supported SOP Classes and Transfer
> Syntaxes (thanks Jörg Riesmeier).

## Version markers in the documentation

The REST API chapter marks features that appeared in a specific release, for
example "Performing C-Get (new in Orthanc 1.12.6)", "DIMSE Error status (new
in Orthanc 1.12.10)", "Additional `/tools/find` options (new in Orthanc
1.12.5)" and "Additional `/changes` options (new in Orthanc 1.12.5)". Those
markers are preserved verbatim in
[`07-rest-api/`](../07-rest-api/), so a route or option can be tied back to the
release that introduced it.

## Release notes for 1.13.1 (verbatim)

Source: <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/NEWS>

```
General
-------

* In the default SQLite database:
  - Optimized some queries if accessing single resources.
  - Added/updated 2 indexes. The first startup with this version may take longer while
    these indexes are being rebuilt.

REST API
--------

* API version upgraded to 32.
* In the "/system" route, "ThirdPartyVersions" now includes the version of minizip,
  if known. The minizip version must be at least 1.3.2 to guarantee that UTF-8 filenames
  are correctly stored in ZIP archives (check out explanations in "ZipWriter.h").
* It is now possible to change the character encoding of all text elements in a
  DICOM file by modifying its "SpecificCharacterSet" tag when calling "/modify".
  (https://github.com/orthanc-server/orthanc-explorer-2/issues/123)

Plugin SDK
----------

* Added OrthancPluginGetInstanceCalledAet()
* Added OrthancPluginGetInstanceRemoteIp()

Maintenance
-----------

* Fixed a memory management issue related to the transcoder cache. The memory consumption of
  each transcoded file was significantly underestimated, which could lead to out-of-memory
  errors when transcoding was used during file/archive downloads or C-STORE operations.
  Transcoding performed at ingest time was not affected by this issue.
* Renamed the "DICOM conformance statement" of Orthanc as "DICOM conformance summary",
  as it is not a formal DICOM Conformance Statement in the sense of DICOM PS3.2, but only
  a summary of supported SOP Classes and Transfer Syntaxes (thanks Jörg Riesmeier).
* Fixed a TCP socket leak when a DICOM association is received with an invalid calling AET.
* Now rejecting Storage Commitment Report (N-EVENT-REPORT) if they do not perfectly match the
  request initiated by Orthanc (N-ACTION).
* Added more tolerance on invalid OW value representations.
* Fixed handling of "DicomModalities.LocalAet" handling in "/modalities/../find-worklists".
  (https://discourse.orthanc-server.org/t/find-worklist-with-localaet-from-modality-configuration/6482)
* Added new warnings, which are documented in the advanced configuration file:
  - W101_TruncatingDicomTagTo256Values
  - W102_KeepSOPInstanceUIDInModification
  - W103_KeepSeriesInstanceUIDInModification
  - W104_KeepStudyInstanceUIDInModification
* Fixed a deadlock in Anonymization/Modification jobs: Some instances that failed to be
  processed could cause the job to remain in the "processing" state indefinitely.
* Fixed preview of YBR_FULL images encoded in JPEG-LS.
  (https://discourse.orthanc-server.org/t/orthanc-preview-does-not-show-correctly/6488)
* Reduced the number of SQL queries when accessing "/instances/../tags".
* Fixed performance regression when a plugin is accessing only the DICOM tags of a file.
  (https://discourse.orthanc-server.org/t/1-13-0-orthancpluginloaddicominstance-reads-the-whole-dicom-file-in-emptypixeldata-and-untilpixeldata-modes/6489)
* Fix uncompressed size in Prometheus metrics.
  (https://discourse.orthanc-server.org/t/fixing-prometheus-metrics-contribution/6490)
* Made Orthanc more resilient to some typos in the "SpecificCharacterSet" attribute
  ("ISO-IR" vs. "ISO IR" vs. "ISO_IR", the latter being the correct prefix).
* Fix use of the static runtime under Visual Studio (/MT), which broke in 1.12.10.
* Setting DCMTK_MAX_SEQUENCE_NESTING to 32.
* New CMake options: 
  - "THIRD_PARTY_DOWNLOADS_ROOT_URL" to specify an alternative Web server for downloading third-party dependencies
  - "ORTHANC_SOURCES_DOWNLOADS_ROOT_URL" to specify an alternative Web server for downloading the Orthanc sources
* Upgraded dependencies for static builds:
  - dcmtk 3.7.1
  - openssl 3.5.9 (LTS branch)
  - boost 1.92.0
```
