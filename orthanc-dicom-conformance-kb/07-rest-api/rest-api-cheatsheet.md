# Cheat sheet of the REST API

> **Source:** <https://orthanc.uclouvain.be/book/users/rest-cheatsheet.html>  
> **Retrieved:** 2026-12-19 15:10 (Africa/Addis_Ababa, UTC+03:00)  
> **Content:** reproduced from the official Orthanc documentation; wording is not paraphrased.  
> **Note:** Complete page as published.

## REST API chapters in this folder

| File | Content |
| --- | --- |
| [`01-overview-and-resources.md`](01-overview-and-resources.md) | Introduction, Windows cURL warning, upload, browsing and downloading resources |
| [`02-find-changes-deletion.md`](02-find-changes-deletion.md) | `/tools/find`, `/changes`, `/exports`, deletion |
| [`03-dicom-scu-operations.md`](03-dicom-scu-operations.md) | Orthanc peering over HTTP/HTTPS, C-Store, C-Echo, C-Move, C-Get, DIMSE status, C-Find query/retrieve |
| [`04-anonymization-and-modification.md`](04-anonymization-and-modification.md) | Anonymization and modification, further reading |
| [`rest-api-cheatsheet.md`](rest-api-cheatsheet.md) | The official cheat sheet of the REST API |
| [`advanced-rest-api.md`](advanced-rest-api.md) | Jobs, DICOM-ization, PDF/JPEG encapsulation, private tags, Prometheus |

This quick reference of the [REST API of Orthanc](https://orthanc.uclouvain.be/book/users/rest.html#rest) is
automatically generated from the source code of Orthanc. Clicking on
one of the HTTP methods will open its full OpenAPI documentation.

If you are looking for samples, check out the dedicated [FAQ
entry](https://orthanc.uclouvain.be/book/faq/rest-samples.html#rest-samples).

| Path | GET | POST | DELETE | PUT | Summary |
| --- | --- | --- | --- | --- | --- |
| `/changes` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Tracking-changes/paths/~1changes/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Tracking-changes/paths/~1changes/delete) |  | List changes |
| `/exports` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Tracking-changes/paths/~1exports/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Tracking-changes/paths/~1exports/delete) |  | List exports |
| `/instances` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances/get) | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances/post) |  |  | List the available instances |
| `/instances/{id}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}/delete) |  | Get information about some instance |
| `/instances/{id}/anonymize` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1anonymize/post) |  |  | Anonymize instance |
| `/instances/{id}/attachments` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1attachments/get) |  |  |  | List attachments |
| `/instances/{id}/attachments/{name}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Other/paths/~1instances~1{id}~1attachments~1{name}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1attachments~1{name}/delete) | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1attachments~1{name}/put) | List operations on attachments |
| `/instances/{id}/attachments/{name}/compress` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1attachments~1{name}~1compress/post) |  |  | Compress attachment |
| `/instances/{id}/attachments/{name}/compressed-data` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1attachments~1{name}~1compressed-data/get) |  |  |  | Get attachment (no decompression) |
| `/instances/{id}/attachments/{name}/compressed-md5` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1attachments~1{name}~1compressed-md5/get) |  |  |  | Get MD5 of attachment on disk |
| `/instances/{id}/attachments/{name}/compressed-size` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1attachments~1{name}~1compressed-size/get) |  |  |  | Get size of attachment on disk |
| `/instances/{id}/attachments/{name}/data` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1attachments~1{name}~1data/get) |  |  |  | Get attachment |
| `/instances/{id}/attachments/{name}/info` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1attachments~1{name}~1info/get) |  |  |  | Get info about the attachment |
| `/instances/{id}/attachments/{name}/is-compressed` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1attachments~1{name}~1is-compressed/get) |  |  |  | Is attachment compressed? |
| `/instances/{id}/attachments/{name}/md5` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1attachments~1{name}~1md5/get) |  |  |  | Get MD5 of attachment |
| `/instances/{id}/attachments/{name}/size` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1attachments~1{name}~1size/get) |  |  |  | Get size of attachment |
| `/instances/{id}/attachments/{name}/uncompress` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1attachments~1{name}~1uncompress/post) |  |  | Uncompress attachment |
| `/instances/{id}/attachments/{name}/verify-md5` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1attachments~1{name}~1verify-md5/post) |  |  | Verify attachment |
| `/instances/{id}/content/{path}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1content~1{path}/get) |  |  |  | Get raw tag |
| `/instances/{id}/export` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1export/post) |  |  | Write DICOM onto filesystem |
| `/instances/{id}/file` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1file/get) |  |  |  | Download DICOM |
| `/instances/{id}/frames` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1frames/get) |  |  |  | List available frames |
| `/instances/{id}/frames/{frame}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Other/paths/~1instances~1{id}~1frames~1{frame}/get) |  |  |  | List operations |
| `/instances/{id}/frames/{frame}/image-int16` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1frames~1{frame}~1image-int16/get) |  |  |  | Decode a frame (int16) |
| `/instances/{id}/frames/{frame}/image-uint16` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1frames~1{frame}~1image-uint16/get) |  |  |  | Decode a frame (uint16) |
| `/instances/{id}/frames/{frame}/image-uint8` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1frames~1{frame}~1image-uint8/get) |  |  |  | Decode a frame (uint8) |
| `/instances/{id}/frames/{frame}/matlab` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1frames~1{frame}~1matlab/get) |  |  |  | Decode frame for Matlab |
| `/instances/{id}/frames/{frame}/numpy` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1frames~1{frame}~1numpy/get) |  |  |  | Decode frame for numpy |
| `/instances/{id}/frames/{frame}/preview` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1frames~1{frame}~1preview/get) |  |  |  | Decode a frame (preview) |
| `/instances/{id}/frames/{frame}/raw` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1frames~1{frame}~1raw/get) |  |  |  | Access raw frame |
| `/instances/{id}/frames/{frame}/raw.gz` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1frames~1{frame}~1raw.gz/get) |  |  |  | Access raw frame (compressed) |
| `/instances/{id}/frames/{frame}/rendered` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1frames~1{frame}~1rendered/get) |  |  |  | Render a frame |
| `/instances/{id}/header` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1header/get) |  |  |  | Get DICOM meta-header |
| `/instances/{id}/image-int16` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1image-int16/get) |  |  |  | Decode an image (int16) |
| `/instances/{id}/image-uint16` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1image-uint16/get) |  |  |  | Decode an image (uint16) |
| `/instances/{id}/image-uint8` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1image-uint8/get) |  |  |  | Decode an image (uint8) |
| `/instances/{id}/labels` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1labels/get) |  |  |  | List labels |
| `/instances/{id}/labels/{label}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1labels~1{label}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1labels~1{label}/delete) | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1labels~1{label}/put) | Test label |
| `/instances/{id}/matlab` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1matlab/get) |  |  |  | Decode frame for Matlab |
| `/instances/{id}/metadata` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1metadata/get) |  |  |  | List metadata |
| `/instances/{id}/metadata/{name}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1metadata~1{name}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1metadata~1{name}/delete) | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1metadata~1{name}/put) | Get metadata |
| `/instances/{id}/modify` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1modify/post) |  |  | Modify instance |
| `/instances/{id}/module` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1module/get) |  |  |  | Get instance module |
| `/instances/{id}/numpy` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1numpy/get) |  |  |  | Decode instance for numpy |
| `/instances/{id}/patient` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1patient/get) |  |  |  | Get parent patient |
| `/instances/{id}/pdf` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1pdf/get) |  |  |  | Get embedded PDF |
| `/instances/{id}/preview` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1preview/get) |  |  |  | Decode an image (preview) |
| `/instances/{id}/reconstruct` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1reconstruct/post) |  |  | Reconstruct tags & optionally files of instance |
| `/instances/{id}/rendered` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1rendered/get) |  |  |  | Render an image |
| `/instances/{id}/series` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1series/get) |  |  |  | Get parent series |
| `/instances/{id}/simplified-tags` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1simplified-tags/get) |  |  |  | Get human-readable tags |
| `/instances/{id}/statistics` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1statistics/get) |  |  |  | Get instance statistics |
| `/instances/{id}/study` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1study/get) |  |  |  | Get parent study |
| `/instances/{id}/tags` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Instances/paths/~1instances~1{id}~1tags/get) |  |  |  | Get DICOM tags |
| `/jobs` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Jobs/paths/~1jobs/get) |  |  |  | List jobs |
| `/jobs/{id}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Jobs/paths/~1jobs~1{id}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Jobs/paths/~1jobs~1{id}/delete) |  | Get job |
| `/jobs/{id}/cancel` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Jobs/paths/~1jobs~1{id}~1cancel/post) |  |  | Cancel job |
| `/jobs/{id}/pause` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Jobs/paths/~1jobs~1{id}~1pause/post) |  |  | Pause job |
| `/jobs/{id}/resubmit` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Jobs/paths/~1jobs~1{id}~1resubmit/post) |  |  | Resubmit job |
| `/jobs/{id}/resume` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Jobs/paths/~1jobs~1{id}~1resume/post) |  |  | Resume job |
| `/jobs/{id}/{key}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Jobs/paths/~1jobs~1{id}~1{key}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Jobs/paths/~1jobs~1{id}~1{key}/delete) |  | Get job output |
| `/modalities` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities/get) |  |  |  | List DICOM modalities |
| `/modalities/{id}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities~1{id}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities~1{id}/delete) | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities~1{id}/put) | List operations on modality |
| `/modalities/{id}/configuration` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities~1{id}~1configuration/get) |  |  |  | Get modality configuration |
| `/modalities/{id}/echo` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities~1{id}~1echo/post) |  |  | Trigger C-ECHO SCU |
| `/modalities/{id}/find` |  | [(post)](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities~1{id}~1find/post) |  |  | *(deprecated)* Hierarchical C-FIND SCU |
| `/modalities/{id}/find-instance` |  | [(post)](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities~1{id}~1find-instance/post) |  |  | *(deprecated)* C-FIND SCU for instances |
| `/modalities/{id}/find-patient` |  | [(post)](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities~1{id}~1find-patient/post) |  |  | *(deprecated)* C-FIND SCU for patients |
| `/modalities/{id}/find-series` |  | [(post)](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities~1{id}~1find-series/post) |  |  | *(deprecated)* C-FIND SCU for series |
| `/modalities/{id}/find-study` |  | [(post)](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities~1{id}~1find-study/post) |  |  | *(deprecated)* C-FIND SCU for studies |
| `/modalities/{id}/find-worklist` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities~1{id}~1find-worklist/post) |  |  | C-FIND SCU for worklist |
| `/modalities/{id}/get` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities~1{id}~1get/post) |  |  | Trigger C-GET SCU |
| `/modalities/{id}/move` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities~1{id}~1move/post) |  |  | Trigger C-MOVE SCU |
| `/modalities/{id}/query` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities~1{id}~1query/post) |  |  | Trigger C-FIND SCU |
| `/modalities/{id}/storage-commitment` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities~1{id}~1storage-commitment/post) |  |  | Trigger storage commitment request |
| `/modalities/{id}/store` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities~1{id}~1store/post) |  |  | Trigger C-STORE SCU |
| `/modalities/{id}/store-straight` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1modalities~1{id}~1store-straight/post) |  |  | Straight C-STORE SCU |
| `/patients` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients/get) |  |  |  | List the available patients |
| `/patients/{id}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}/delete) |  | Get information about some patient |
| `/patients/{id}/anonymize` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1anonymize/post) |  |  | Anonymize patient |
| `/patients/{id}/archive` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1archive/get) | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1archive/post) |  |  | Create ZIP archive |
| `/patients/{id}/attachments` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1attachments/get) |  |  |  | List attachments |
| `/patients/{id}/attachments/{name}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Other/paths/~1patients~1{id}~1attachments~1{name}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1attachments~1{name}/delete) | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1attachments~1{name}/put) | List operations on attachments |
| `/patients/{id}/attachments/{name}/compress` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1attachments~1{name}~1compress/post) |  |  | Compress attachment |
| `/patients/{id}/attachments/{name}/compressed-data` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1attachments~1{name}~1compressed-data/get) |  |  |  | Get attachment (no decompression) |
| `/patients/{id}/attachments/{name}/compressed-md5` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1attachments~1{name}~1compressed-md5/get) |  |  |  | Get MD5 of attachment on disk |
| `/patients/{id}/attachments/{name}/compressed-size` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1attachments~1{name}~1compressed-size/get) |  |  |  | Get size of attachment on disk |
| `/patients/{id}/attachments/{name}/data` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1attachments~1{name}~1data/get) |  |  |  | Get attachment |
| `/patients/{id}/attachments/{name}/info` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1attachments~1{name}~1info/get) |  |  |  | Get info about the attachment |
| `/patients/{id}/attachments/{name}/is-compressed` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1attachments~1{name}~1is-compressed/get) |  |  |  | Is attachment compressed? |
| `/patients/{id}/attachments/{name}/md5` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1attachments~1{name}~1md5/get) |  |  |  | Get MD5 of attachment |
| `/patients/{id}/attachments/{name}/size` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1attachments~1{name}~1size/get) |  |  |  | Get size of attachment |
| `/patients/{id}/attachments/{name}/uncompress` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1attachments~1{name}~1uncompress/post) |  |  | Uncompress attachment |
| `/patients/{id}/attachments/{name}/verify-md5` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1attachments~1{name}~1verify-md5/post) |  |  | Verify attachment |
| `/patients/{id}/instances` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1instances/get) |  |  |  | Get child instances |
| `/patients/{id}/instances-tags` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1instances-tags/get) |  |  |  | Get tags of instances |
| `/patients/{id}/labels` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1labels/get) |  |  |  | List labels |
| `/patients/{id}/labels/{label}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1labels~1{label}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1labels~1{label}/delete) | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1labels~1{label}/put) | Test label |
| `/patients/{id}/media` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1media/get) | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1media/post) |  |  | Create DICOMDIR media |
| `/patients/{id}/metadata` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1metadata/get) |  |  |  | List metadata |
| `/patients/{id}/metadata/{name}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1metadata~1{name}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1metadata~1{name}/delete) | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1metadata~1{name}/put) | Get metadata |
| `/patients/{id}/modify` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1modify/post) |  |  | Modify patient |
| `/patients/{id}/module` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1module/get) |  |  |  | Get patient module |
| `/patients/{id}/protected` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1protected/get) |  |  | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1protected/put) | Is the patient protected against recycling? |
| `/patients/{id}/reconstruct` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1reconstruct/post) |  |  | Reconstruct tags & optionally files of patient |
| `/patients/{id}/series` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1series/get) |  |  |  | Get child series |
| `/patients/{id}/shared-tags` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1shared-tags/get) |  |  |  | Get shared tags |
| `/patients/{id}/statistics` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1statistics/get) |  |  |  | Get patient statistics |
| `/patients/{id}/studies` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Patients/paths/~1patients~1{id}~1studies/get) |  |  |  | Get child studies |
| `/peers` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1peers/get) |  |  |  | List Orthanc peers |
| `/peers/{id}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1peers~1{id}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1peers~1{id}/delete) | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1peers~1{id}/put) | List operations on peer |
| `/peers/{id}/configuration` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1peers~1{id}~1configuration/get) |  |  |  | Get peer configuration |
| `/peers/{id}/store` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1peers~1{id}~1store/post) |  |  | Send to Orthanc peer |
| `/peers/{id}/store-straight` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1peers~1{id}~1store-straight/post) |  |  | Straight store to peer |
| `/peers/{id}/system` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1peers~1{id}~1system/get) |  |  |  | Get peer system information |
| `/plugins` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1plugins/get) |  |  |  | List plugins |
| `/plugins/explorer.js` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1plugins~1explorer.js/get) |  |  |  | JavaScript extensions to Orthanc Explorer |
| `/plugins/{id}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1plugins~1{id}/get) |  |  |  | Get plugin |
| `/queries` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1queries/get) |  |  |  | List query/retrieve operations |
| `/queries/{id}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1queries~1{id}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1queries~1{id}/delete) |  | List operations on a query |
| `/queries/{id}/answers` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1queries~1{id}~1answers/get) |  |  |  | List answers to a query |
| `/queries/{id}/answers/{index}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1queries~1{id}~1answers~1{index}/get) |  |  |  | List operations on an answer |
| `/queries/{id}/answers/{index}/content` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1queries~1{id}~1answers~1{index}~1content/get) |  |  |  | Get one answer |
| `/queries/{id}/answers/{index}/query-instances` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1queries~1{id}~1answers~1{index}~1query-instances/post) |  |  | Query the child instances of an answer |
| `/queries/{id}/answers/{index}/query-series` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1queries~1{id}~1answers~1{index}~1query-series/post) |  |  | Query the child series of an answer |
| `/queries/{id}/answers/{index}/query-studies` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1queries~1{id}~1answers~1{index}~1query-studies/post) |  |  | Query the child studies of an answer |
| `/queries/{id}/answers/{index}/retrieve` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1queries~1{id}~1answers~1{index}~1retrieve/post) |  |  | Retrieve one answer with a C-MOVE or a C-GET SCU |
| `/queries/{id}/level` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1queries~1{id}~1level/get) |  |  |  | Get level of original query |
| `/queries/{id}/modality` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1queries~1{id}~1modality/get) |  |  |  | Get modality of original query |
| `/queries/{id}/query` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1queries~1{id}~1query/get) |  |  |  | Get original query arguments |
| `/queries/{id}/retrieve` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1queries~1{id}~1retrieve/post) |  |  | Retrieve all answers with C-MOVE SCU |
| `/series` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series/get) |  |  |  | List the available series |
| `/series/{id}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}/delete) |  | Get information about some series |
| `/series/{id}/anonymize` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1anonymize/post) |  |  | Anonymize series |
| `/series/{id}/archive` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1archive/get) | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1archive/post) |  |  | Create ZIP archive |
| `/series/{id}/attachments` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1attachments/get) |  |  |  | List attachments |
| `/series/{id}/attachments/{name}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Other/paths/~1series~1{id}~1attachments~1{name}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1attachments~1{name}/delete) | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1attachments~1{name}/put) | List operations on attachments |
| `/series/{id}/attachments/{name}/compress` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1attachments~1{name}~1compress/post) |  |  | Compress attachment |
| `/series/{id}/attachments/{name}/compressed-data` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1attachments~1{name}~1compressed-data/get) |  |  |  | Get attachment (no decompression) |
| `/series/{id}/attachments/{name}/compressed-md5` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1attachments~1{name}~1compressed-md5/get) |  |  |  | Get MD5 of attachment on disk |
| `/series/{id}/attachments/{name}/compressed-size` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1attachments~1{name}~1compressed-size/get) |  |  |  | Get size of attachment on disk |
| `/series/{id}/attachments/{name}/data` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1attachments~1{name}~1data/get) |  |  |  | Get attachment |
| `/series/{id}/attachments/{name}/info` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1attachments~1{name}~1info/get) |  |  |  | Get info about the attachment |
| `/series/{id}/attachments/{name}/is-compressed` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1attachments~1{name}~1is-compressed/get) |  |  |  | Is attachment compressed? |
| `/series/{id}/attachments/{name}/md5` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1attachments~1{name}~1md5/get) |  |  |  | Get MD5 of attachment |
| `/series/{id}/attachments/{name}/size` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1attachments~1{name}~1size/get) |  |  |  | Get size of attachment |
| `/series/{id}/attachments/{name}/uncompress` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1attachments~1{name}~1uncompress/post) |  |  | Uncompress attachment |
| `/series/{id}/attachments/{name}/verify-md5` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1attachments~1{name}~1verify-md5/post) |  |  | Verify attachment |
| `/series/{id}/instances` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1instances/get) |  |  |  | Get child instances |
| `/series/{id}/instances-tags` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1instances-tags/get) |  |  |  | Get tags of instances |
| `/series/{id}/labels` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1labels/get) |  |  |  | List labels |
| `/series/{id}/labels/{label}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1labels~1{label}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1labels~1{label}/delete) | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1labels~1{label}/put) | Test label |
| `/series/{id}/media` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1media/get) | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1media/post) |  |  | Create DICOMDIR media |
| `/series/{id}/metadata` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1metadata/get) |  |  |  | List metadata |
| `/series/{id}/metadata/{name}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1metadata~1{name}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1metadata~1{name}/delete) | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1metadata~1{name}/put) | Get metadata |
| `/series/{id}/modify` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1modify/post) |  |  | Modify series |
| `/series/{id}/module` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1module/get) |  |  |  | Get series module |
| `/series/{id}/numpy` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1numpy/get) |  |  |  | Decode series for numpy |
| `/series/{id}/ordered-slices` | [(get)](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1ordered-slices/get) |  |  |  | *(deprecated)* Order the slices |
| `/series/{id}/patient` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1patient/get) |  |  |  | Get parent patient |
| `/series/{id}/reconstruct` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1reconstruct/post) |  |  | Reconstruct tags & optionally files of series |
| `/series/{id}/shared-tags` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1shared-tags/get) |  |  |  | Get shared tags |
| `/series/{id}/statistics` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1statistics/get) |  |  |  | Get series statistics |
| `/series/{id}/study` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Series/paths/~1series~1{id}~1study/get) |  |  |  | Get parent study |
| `/statistics` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1statistics/get) |  |  |  | Get database statistics |
| `/storage-commitment/{id}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1storage-commitment~1{id}/get) |  |  |  | Get storage commitment report |
| `/storage-commitment/{id}/remove` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Networking/paths/~1storage-commitment~1{id}~1remove/post) |  |  | Remove after storage commitment |
| `/studies` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies/get) |  |  |  | List the available studies |
| `/studies/{id}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}/delete) |  | Get information about some study |
| `/studies/{id}/anonymize` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1anonymize/post) |  |  | Anonymize study |
| `/studies/{id}/archive` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1archive/get) | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1archive/post) |  |  | Create ZIP archive |
| `/studies/{id}/attachments` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1attachments/get) |  |  |  | List attachments |
| `/studies/{id}/attachments/{name}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Other/paths/~1studies~1{id}~1attachments~1{name}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1attachments~1{name}/delete) | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1attachments~1{name}/put) | List operations on attachments |
| `/studies/{id}/attachments/{name}/compress` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1attachments~1{name}~1compress/post) |  |  | Compress attachment |
| `/studies/{id}/attachments/{name}/compressed-data` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1attachments~1{name}~1compressed-data/get) |  |  |  | Get attachment (no decompression) |
| `/studies/{id}/attachments/{name}/compressed-md5` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1attachments~1{name}~1compressed-md5/get) |  |  |  | Get MD5 of attachment on disk |
| `/studies/{id}/attachments/{name}/compressed-size` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1attachments~1{name}~1compressed-size/get) |  |  |  | Get size of attachment on disk |
| `/studies/{id}/attachments/{name}/data` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1attachments~1{name}~1data/get) |  |  |  | Get attachment |
| `/studies/{id}/attachments/{name}/info` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1attachments~1{name}~1info/get) |  |  |  | Get info about the attachment |
| `/studies/{id}/attachments/{name}/is-compressed` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1attachments~1{name}~1is-compressed/get) |  |  |  | Is attachment compressed? |
| `/studies/{id}/attachments/{name}/md5` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1attachments~1{name}~1md5/get) |  |  |  | Get MD5 of attachment |
| `/studies/{id}/attachments/{name}/size` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1attachments~1{name}~1size/get) |  |  |  | Get size of attachment |
| `/studies/{id}/attachments/{name}/uncompress` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1attachments~1{name}~1uncompress/post) |  |  | Uncompress attachment |
| `/studies/{id}/attachments/{name}/verify-md5` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1attachments~1{name}~1verify-md5/post) |  |  | Verify attachment |
| `/studies/{id}/instances` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1instances/get) |  |  |  | Get child instances |
| `/studies/{id}/instances-tags` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1instances-tags/get) |  |  |  | Get tags of instances |
| `/studies/{id}/labels` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1labels/get) |  |  |  | List labels |
| `/studies/{id}/labels/{label}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1labels~1{label}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1labels~1{label}/delete) | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1labels~1{label}/put) | Test label |
| `/studies/{id}/media` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1media/get) | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1media/post) |  |  | Create DICOMDIR media |
| `/studies/{id}/merge` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1merge/post) |  |  | Merge study |
| `/studies/{id}/metadata` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1metadata/get) |  |  |  | List metadata |
| `/studies/{id}/metadata/{name}` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1metadata~1{name}/get) |  | [DELETE](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1metadata~1{name}/delete) | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1metadata~1{name}/put) | Get metadata |
| `/studies/{id}/modify` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1modify/post) |  |  | Modify study |
| `/studies/{id}/module` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1module/get) |  |  |  | Get study module |
| `/studies/{id}/module-patient` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1module-patient/get) |  |  |  | Get patient module of study |
| `/studies/{id}/patient` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1patient/get) |  |  |  | Get parent patient |
| `/studies/{id}/reconstruct` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1reconstruct/post) |  |  | Reconstruct tags & optionally files of study |
| `/studies/{id}/series` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1series/get) |  |  |  | Get child series |
| `/studies/{id}/shared-tags` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1shared-tags/get) |  |  |  | Get shared tags |
| `/studies/{id}/split` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1split/post) |  |  | Split study |
| `/studies/{id}/statistics` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Studies/paths/~1studies~1{id}~1statistics/get) |  |  |  | Get study statistics |
| `/system` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1system/get) |  |  |  | Get system information |
| `/tools` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Other/paths/~1tools/get) |  |  |  | List operations |
| `/tools/accepted-sop-classes` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1accepted-sop-classes/get) |  |  |  | Get accepted SOPClassUID |
| `/tools/accepted-transfer-syntaxes` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1accepted-transfer-syntaxes/get) |  |  | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1accepted-transfer-syntaxes/put) | Get accepted transfer syntaxes |
| `/tools/bulk-anonymize` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1bulk-anonymize/post) |  |  | Anonymize a set of resources |
| `/tools/bulk-content` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1bulk-content/post) |  |  | Describe a set of resources |
| `/tools/bulk-delete` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1bulk-delete/post) |  |  | Delete a set of resources |
| `/tools/bulk-modify` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1bulk-modify/post) |  |  | Modify a set of resources |
| `/tools/count-resources` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1count-resources/post) |  |  | Count local resources |
| `/tools/create-archive` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1create-archive/get) | [POST](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1create-archive/post) |  |  | Create ZIP archive |
| `/tools/create-dicom` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1create-dicom/post) |  |  | Create one DICOM instance |
| `/tools/create-media` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1create-media/get) | [POST](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1create-media/post) |  |  | Create DICOMDIR media |
| `/tools/create-media-extended` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1create-media-extended/get) | [POST](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1create-media-extended/post) |  |  | Create DICOMDIR media |
| `/tools/default-encoding` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1default-encoding/get) |  |  | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1default-encoding/put) | Get default encoding |
| `/tools/dicom-conformance` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1dicom-conformance/get) |  |  |  | Get DICOM conformance |
| `/tools/dicom-echo` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1dicom-echo/post) |  |  | Trigger C-ECHO SCU |
| `/tools/execute-script` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1execute-script/post) |  |  | Execute Lua script |
| `/tools/find` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1find/post) |  |  | Look for local resources |
| `/tools/generate-uid` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1generate-uid/get) |  |  |  | Generate an identifier |
| `/tools/invalidate-tags` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1invalidate-tags/post) |  |  | Invalidate DICOM-as-JSON summaries |
| `/tools/labels` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1labels/get) |  |  |  | Get all the used labels |
| `/tools/log-level` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Logs/paths/~1tools~1log-level/get) |  |  | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Logs/paths/~1tools~1log-level/put) | Get main log level |
| `/tools/log-level-dicom` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Logs/paths/~1tools~1log-level-dicom/get) |  |  | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Logs/paths/~1tools~1log-level-dicom/put) | Get log level for dicom |
| `/tools/log-level-generic` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Logs/paths/~1tools~1log-level-generic/get) |  |  | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Logs/paths/~1tools~1log-level-generic/put) | Get log level for generic |
| `/tools/log-level-http` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Logs/paths/~1tools~1log-level-http/get) |  |  | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Logs/paths/~1tools~1log-level-http/put) | Get log level for http |
| `/tools/log-level-jobs` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Logs/paths/~1tools~1log-level-jobs/get) |  |  | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Logs/paths/~1tools~1log-level-jobs/put) | Get log level for jobs |
| `/tools/log-level-lua` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Logs/paths/~1tools~1log-level-lua/get) |  |  | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Logs/paths/~1tools~1log-level-lua/put) | Get log level for lua |
| `/tools/log-level-plugins` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Logs/paths/~1tools~1log-level-plugins/get) |  |  | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Logs/paths/~1tools~1log-level-plugins/put) | Get log level for plugins |
| `/tools/log-level-sqlite` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/Logs/paths/~1tools~1log-level-sqlite/get) |  |  | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/Logs/paths/~1tools~1log-level-sqlite/put) | Get log level for sqlite |
| `/tools/lookup` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1lookup/post) |  |  | Look for DICOM identifiers |
| `/tools/metrics` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1metrics/get) |  |  | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1metrics/put) | Are metrics collected? |
| `/tools/metrics-prometheus` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1metrics-prometheus/get) |  |  |  | Get usage metrics |
| `/tools/now` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1now/get) |  |  |  | Get UTC time |
| `/tools/now-local` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1now-local/get) |  |  |  | Get local time |
| `/tools/reconstruct` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1reconstruct/post) |  |  | Reconstruct all the index |
| `/tools/reset` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1reset/post) |  |  | Restart Orthanc |
| `/tools/shutdown` |  | [POST](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1shutdown/post) |  |  | Shutdown Orthanc |
| `/tools/unknown-sop-class-accepted` | [GET](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1unknown-sop-class-accepted/get) |  |  | [PUT](https://orthanc.uclouvain.be/api/index.html#tag/System/paths/~1tools~1unknown-sop-class-accepted/put) | Is unknown SOP class accepted? |

NB: Up to Orthanc 1.8.1, this cheat sheet was manually published as an
[online spreadsheet](https://docs.google.com/spreadsheets/d/e/2PACX-1vSBEymDKGZgskFEFF6yzge5JovGHPK_FIbEnW5a6SWUbPkX06tkoObUHh6T1XQhgj-HqFd0AWSnVFOv/pubhtml). This
spreadsheet is still available online for history purpose, but is now
left unmaintained.
