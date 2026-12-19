# REST API of Orthanc — Anonymization, modification and further reading

> **Source:** <https://orthanc.uclouvain.be/book/users/rest.html>  
> **Retrieved:** 2026-12-19 15:10 (Africa/Addis_Ababa, UTC+03:00)  
> **Content:** reproduced from the official Orthanc documentation; wording is not paraphrased.  
> **Note:** Part of the chapter "REST API of Orthanc". Section order and wording are unchanged.

## REST API chapters in this folder

| File | Content |
| --- | --- |
| [`01-overview-and-resources.md`](01-overview-and-resources.md) | Introduction, Windows cURL warning, upload, browsing and downloading resources |
| [`02-find-changes-deletion.md`](02-find-changes-deletion.md) | `/tools/find`, `/changes`, `/exports`, deletion |
| [`03-dicom-scu-operations.md`](03-dicom-scu-operations.md) | Orthanc peering over HTTP/HTTPS, C-Store, C-Echo, C-Move, C-Get, DIMSE status, C-Find query/retrieve |
| [`04-anonymization-and-modification.md`](04-anonymization-and-modification.md) | Anonymization and modification, further reading |
| [`rest-api-cheatsheet.md`](rest-api-cheatsheet.md) | The official cheat sheet of the REST API |
| [`advanced-rest-api.md`](advanced-rest-api.md) | Jobs, DICOM-ization, PDF/JPEG encapsulation, private tags, Prometheus |

## Anonymization and modification

The process of anonymizing and modifying DICOM resources is
[documented in a separate page](https://orthanc.uclouvain.be/book/users/anonymization.html#anonymization).

## Further reading

The examples above have shown you the basic principles for driving an
instance of Orthanc through its REST API. All the possibilities of the
API have not been described:

- Advanced features of the REST API can be found on [another page](https://orthanc.uclouvain.be/book/users/advanced-rest.html#rest-advanced).
- A [FAQ entry](https://orthanc.uclouvain.be/book/faq/rest-samples.html#rest-samples) lists where you can find more
  advanced samples of the REST API of Orthanc.
- A [short reference of the REST API of Orthanc](https://orthanc.uclouvain.be/book/users/rest-cheatsheet.html#cheatsheet) is
  part of the Orthanc Book.
- The full documentation of the REST API in the OpenAPI/Swagger format
  is [available online](https://orthanc.uclouvain.be/api/). This
  reference is automatically generated from the source code of
  Orthanc.
