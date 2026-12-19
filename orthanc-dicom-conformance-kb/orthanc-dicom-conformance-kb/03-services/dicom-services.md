# DICOM services provided by Orthanc

> **Source:** <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/OrthancServer/Resources/DicomConformance.txt>  
> **Retrieved:** 2026-12-19 15:10 (Africa/Addis_Ababa, UTC+03:00)  
> **Content:** reproduced from the official Orthanc documentation; wording is not paraphrased.  
> **Note:** Role data comes from the conformance summary; SOP Class lists are held in 02-sop-classes to avoid repeating the identifiers.

## Service and role matrix

The second column reproduces the section titles of the "DICOM network
protocol" chapter of the Orthanc Book (<https://orthanc.uclouvain.be/book/dicom-guide.html>), which is the official
narrative description of each service.

| DIMSE service | Official section title in the Orthanc Book | SCP | SCU | SOP Classes (SCP) | SOP Classes (SCU) | Note |
| --- | --- | :-: | :-: | --: | --: | --- |
| C-Echo | C-Echo: Testing connectivity | yes | yes | 1 | 1 |  |
| C-Store | C-Store: Sending images to a server | yes | yes (all SCP entries) | 200 | 200 | The SCU covers every SOP Class of the SCP list. |
| C-Find | C-Find: Browsing the content of a server | yes | yes (except Modality Worklist) | 3 | 2 | `FINDModalityWorklistInformationModel` (`1.2.840.10008.5.1.4.31`) is SCP-only. |
| C-Move | C-Move: Query/retrieve | yes | yes | 2 | 2 |  |
| C-Get | C-Get: Retrieve with one single SCP | yes | yes | 2 | 2 |  |

## Where each fact comes from

| Fact | Source |
| --- | --- |
| Which services Orthanc implements, and in which role | Conformance summary, sections "Echo/Store/Find/Move/Get SCP Conformance" and "… SCU Conformance" (<https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/OrthancServer/Resources/DicomConformance.txt>) |
| Which SOP Classes belong to each service | Same sections, tabulated in [`02-sop-classes/supported-sop-classes.md`](../02-sop-classes/supported-sop-classes.md) |
| How the services behave on the network | Orthanc Book, DICOM network protocol (<https://orthanc.uclouvain.be/book/dicom-guide.html>) |
| How to trigger them from HTTP | Orthanc Book, REST API (<https://orthanc.uclouvain.be/book/users/rest.html>) |

## Related material in this knowledge base

| Topic | File |
| --- | --- |
| SOP Class names and UIDs per service | [`02-sop-classes/supported-sop-classes.md`](../02-sop-classes/supported-sop-classes.md) |
| Transfer syntaxes accepted for these services | [`04-transfer-syntaxes/transfer-syntaxes.md`](../04-transfer-syntaxes/transfer-syntaxes.md) |
| Network protocol, associations, ports, AETs | [`05-networking/dicom-network-protocol.md`](../05-networking/dicom-network-protocol.md) |
| REST calls that trigger these services | [`07-rest-api/03-dicom-scu-operations.md`](../07-rest-api/03-dicom-scu-operations.md) |
| Configuration of the DICOM server and of remote modalities | [`06-configuration/dicom-configuration-reference.md`](../06-configuration/dicom-configuration-reference.md) |
