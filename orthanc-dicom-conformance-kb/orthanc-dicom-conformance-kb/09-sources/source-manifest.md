# Source manifest

> **Source:** <https://www.orthanc-server.com/static.php?page=documentation>  
> **Retrieved:** 2026-12-19 15:10 (Africa/Addis_Ababa, UTC+03:00)  
> **Content:** reproduced from the official Orthanc documentation; wording is not paraphrased.  
> **Note:** Hashes are SHA-256 of the byte-exact files downloaded on the retrieval date.

## Retrieval

| Item | Value |
| --- | --- |
| Retrieval date | 2026-12-19 |
| Retrieval time and zone | 2026-12-19 15:10 (Africa/Addis_Ababa, UTC+03:00) |
| Entry point | <https://www.orthanc-server.com/static.php?page=documentation> (linked from the official Documentation page) |

## Files retrieved and used

| Retrieved file | Role in the knowledge base | URL | Bytes | SHA-256 |
| --- | --- | --- | --: | --- |
| `DicomConformance.txt` | Primary conformance summary (SOP Classes, transfer syntaxes, policy) | <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/OrthancServer/Resources/DicomConformance.txt> | 28629 | `00eb02eb89e7e9838e6306c61b5ecb43ba32e5805b34f50a1ff85c4f49ad3a0e` |
| `Configuration.json` | Default configuration file with documented DICOM options | <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/OrthancServer/Resources/Configuration.json> | 37958 | `f342eab685e652dfd7c53af3708e8034385a8e75f3aca21822c42a9e93e6dd99` |
| `AdvancedConfiguration.json` | Advanced configuration options (timeouts, TLS protocol, parser) | <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/OrthancServer/Resources/AdvancedConfiguration.json> | 19343 | `159f8f947cd671b303b28db3f1290f72df573179fe496e2235aee058c1570bdc` |
| `NEWS` | Release notes (version number, release date, API version, naming change) | <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/NEWS> | 134767 | `b7dcf09239a66bc1b178eb480a3501e7456941c398093b3a6c3602389729c35c` |
| `book_index.html` | Orthanc Book table of contents | <https://orthanc.uclouvain.be/book/index.html> | 10892 | `38eaaa35b67b841a9262052577a504467e5354870744bb2d5da435916949beeb` |
| `dicom-guide.html` | Orthanc Book: Understanding DICOM with Orthanc (networking chapter) | <https://orthanc.uclouvain.be/book/dicom-guide.html> | 51826 | `30be2c290d340e45d9509664f98fd2b880c90b69af3e54121300c9d344b062de` |
| `configuration.html` | Orthanc Book: Configuration of Orthanc | <https://orthanc.uclouvain.be/book/users/configuration.html> | 13191 | `9be4fcf3e96ac7f258105b9e4a5ce1693bda13c2afef8f567f5a4fcf6ba3cd6b` |
| `rest.html` | Orthanc Book: REST API of Orthanc | <https://orthanc.uclouvain.be/book/users/rest.html> | 123272 | `cde5992cd07c86508a026d4fa0a738859607f05178446cf38099ef86949e44b3` |
| `rest-cheatsheet.html` | Orthanc Book: Cheat sheet of the REST API | <https://orthanc.uclouvain.be/book/users/rest-cheatsheet.html> | 104352 | `275e89a4d63c2e705228250edbc11616073c2498e6125bd508c805176a41252e` |
| `advanced-rest.html` | Orthanc Book: Advanced features of the REST API | <https://orthanc.uclouvain.be/book/users/advanced-rest.html> | 55618 | `ffe4babad0b925fb013c03de2ec6b08afe97e596b60b9d90ad4020f5346fb814` |
| `download.html` | Official download page (current core version) | <https://www.orthanc-server.com/download.php> | 12869 | `9cc1ecd6f5e5bc28543b66dddc0e665ed4107735e854370875e0448a26c6e794` |

The two configuration files are shipped byte-for-byte inside
[`06-configuration/`](../06-configuration/); the HTML pages were only converted
to Markdown and are not duplicated in this archive.

## Official pages referenced

| Page | URL |
| --- | --- |
| Documentation (entry point) | <https://www.orthanc-server.com/static.php?page=documentation> |
| Orthanc Book | <https://orthanc.uclouvain.be/book/index.html> |
| DICOM conformance summary (browsable) | <https://orthanc.uclouvain.be/hg/orthanc/file/Orthanc-1.13.1/OrthancServer/Resources/DicomConformance.txt> |
| DICOM conformance summary (raw) | <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/OrthancServer/Resources/DicomConformance.txt> |
| Default configuration file (raw) | <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/OrthancServer/Resources/Configuration.json> |
| Advanced configuration file (raw) | <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/OrthancServer/Resources/AdvancedConfiguration.json> |
| Release notes (raw) | <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/NEWS> |
| REST API cheat sheet | <https://orthanc.uclouvain.be/book/users/rest-cheatsheet.html> |
| Detailed REST API (OpenAPI) | <https://orthanc.uclouvain.be/api/> |
| Download page | <https://www.orthanc-server.com/download.php> |

## Pages of the official documentation that were not included

These are linked from the documentation entry point but fall outside the DICOM
conformance scope of this archive; they are listed so that the boundary of the
archive is explicit rather than implied.

| Page | URL |
| --- | --- |
| Frequently asked questions | <https://orthanc.uclouvain.be/book/faq.html> |
| Plugins (including DICOMweb, whole-slide imaging, viewers) | <https://orthanc.uclouvain.be/book/plugins.html> |
| Developer's guide / creating plugins | <https://orthanc.uclouvain.be/book/developers/creating-plugins.html> |
| Integrations with third-party systems | <https://orthanc.uclouvain.be/book/integrations.html> |
| Beginner's tutorial for Windows (third-party) | <https://www.orthanc-server.com/resources/2015-02-09-emsy-tutorial/index.html> |
