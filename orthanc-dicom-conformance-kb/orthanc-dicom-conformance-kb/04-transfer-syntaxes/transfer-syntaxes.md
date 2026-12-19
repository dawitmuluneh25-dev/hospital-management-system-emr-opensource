# Transfer syntaxes

> **Source:** <https://orthanc.uclouvain.be/hg/orthanc/raw-file/Orthanc-1.13.1/OrthancServer/Resources/DicomConformance.txt>  
> **Retrieved:** 2026-12-19 15:10 (Africa/Addis_Ababa, UTC+03:00)  
> **Content:** reproduced from the official Orthanc documentation; wording is not paraphrased.  
> **Note:** The list, the policy statements and the configuration option names below are exactly as published.

## Published list

Source statement, reproduced verbatim:

> Orthanc will accept and negotiate presentation contexts for all of the
> abovementioned supported SOP Classes using any of the following
> transfer syntaxes:

| Transfer syntax name (as in source) | Transfer syntax UID |
| --- | --- |
| `LittleEndianImplicitTransferSyntax` | `1.2.840.10008.1.2` |
| `LittleEndianExplicitTransferSyntax` | `1.2.840.10008.1.2.1` |
| `DeflatedLittleEndianExplicitTransferSyntax` | `1.2.840.10008.1.2.1.99` |
| `BigEndianExplicitTransferSyntax` | `1.2.840.10008.1.2.2` |
| `MPEG2MainProfileAtMainLevelTransferSyntax` | `1.2.840.10008.1.2.4.100` |
| `MPEG2MainProfileAtHighLevelTransferSyntax` | `1.2.840.10008.1.2.4.101` |
| `MPEG4HighProfileLevel4_1TransferSyntax` | `1.2.840.10008.1.2.4.102` |
| `MPEG4BDcompatibleHighProfileLevel4_1TransferSyntax` | `1.2.840.10008.1.2.4.103` |
| `MPEG4HighProfileLevel4_2_For2DVideoTransferSyntax` | `1.2.840.10008.1.2.4.104` |
| `MPEG4HighProfileLevel4_2_For3DVideoTransferSyntax` | `1.2.840.10008.1.2.4.105` |
| `MPEG4StereoHighProfileLevel4_2TransferSyntax` | `1.2.840.10008.1.2.4.106` |
| `HEVCMainProfileLevel5_1TransferSyntax` | `1.2.840.10008.1.2.4.107` |
| `HEVCMain10ProfileLevel5_1TransferSyntax` | `1.2.840.10008.1.2.4.108` |
| `JPEGXLLosslessTransferSyntax` | `1.2.840.10008.1.2.4.110` |
| `JPEGXLJPEGRecompressionTransferSyntax` | `1.2.840.10008.1.2.4.111` |
| `JPEGXLTransferSyntax` | `1.2.840.10008.1.2.4.112` |
| `HighThroughputJPEG2000LosslessOnlyTransferSyntax` | `1.2.840.10008.1.2.4.201` |
| `HighThroughputJPEG2000withRPCLOptionsLosslessOnlyTransferSyntax` | `1.2.840.10008.1.2.4.202` |
| `HighThroughputJPEG2000TransferSyntax` | `1.2.840.10008.1.2.4.203` |
| `JPEGProcess1TransferSyntax` | `1.2.840.10008.1.2.4.50` |
| `JPEGProcess2_4TransferSyntax` | `1.2.840.10008.1.2.4.51` |
| `JPEGProcess3_5TransferSyntax` | `1.2.840.10008.1.2.4.52` |
| `JPEGProcess6_8TransferSyntax` | `1.2.840.10008.1.2.4.53` |
| `JPEGProcess7_9TransferSyntax` | `1.2.840.10008.1.2.4.54` |
| `JPEGProcess10_12TransferSyntax` | `1.2.840.10008.1.2.4.55` |
| `JPEGProcess11_13TransferSyntax` | `1.2.840.10008.1.2.4.56` |
| `JPEGProcess14TransferSyntax` | `1.2.840.10008.1.2.4.57` |
| `JPEGProcess15TransferSyntax` | `1.2.840.10008.1.2.4.58` |
| `JPEGProcess16_18TransferSyntax` | `1.2.840.10008.1.2.4.59` |
| `JPEGProcess17_19TransferSyntax` | `1.2.840.10008.1.2.4.60` |
| `JPEGProcess20_22TransferSyntax` | `1.2.840.10008.1.2.4.61` |
| `JPEGProcess21_23TransferSyntax` | `1.2.840.10008.1.2.4.62` |
| `JPEGProcess24_26TransferSyntax` | `1.2.840.10008.1.2.4.63` |
| `JPEGProcess25_27TransferSyntax` | `1.2.840.10008.1.2.4.64` |
| `JPEGProcess28TransferSyntax` | `1.2.840.10008.1.2.4.65` |
| `JPEGProcess29TransferSyntax` | `1.2.840.10008.1.2.4.66` |
| `JPEGProcess14SV1TransferSyntax` | `1.2.840.10008.1.2.4.70` |
| `JPEGLSLosslessTransferSyntax` | `1.2.840.10008.1.2.4.80` |
| `JPEGLSLossyTransferSyntax` | `1.2.840.10008.1.2.4.81` |
| `JPEG2000LosslessOnlyTransferSyntax` | `1.2.840.10008.1.2.4.90` |
| `JPEG2000TransferSyntax` | `1.2.840.10008.1.2.4.91` |
| `JPEG2000MulticomponentLosslessOnlyTransferSyntax` | `1.2.840.10008.1.2.4.92` |
| `JPEG2000MulticomponentTransferSyntax` | `1.2.840.10008.1.2.4.93` |
| `JPIPReferencedTransferSyntax` | `1.2.840.10008.1.2.4.94` |
| `JPIPReferencedDeflateTransferSyntax` | `1.2.840.10008.1.2.4.95` |
| `RLELosslessTransferSyntax` | `1.2.840.10008.1.2.5` |
| `RFC2557MimeEncapsulationTransferSyntax` | `1.2.840.10008.1.2.6.1` |
| `XMLTransferSyntax` | `1.2.840.10008.1.2.6.2` |

## Selection and negotiation policy (verbatim)

> Orthanc will accept and negotiate presentation contexts for all of the
> abovementioned supported SOP Classes using any of the following
> transfer syntaxes:
>
> It is possible to disable a subset of these transfer syntaxes thanks
> to the "AcceptedTransferSyntaxes" and "*TransferSyntaxAccepted"
> options in the Orthanc configuration file.
>
> When possible, Orthanc will prefer the
> LittleEndianExplicitTransferSyntax transfer syntax
> (1.2.840.10008.1.2.1).
>
> Orthanc does not support extended negotiation.

## Configuration options referenced by the source

The source names two configuration options and one preferred default:

| Option or value (as written in the source) | Statement of the source |
| --- | --- |
| `AcceptedTransferSyntaxes` and `*TransferSyntaxAccepted` | "It is possible to disable a subset of these transfer syntaxes thanks to the "AcceptedTransferSyntaxes" and "\*TransferSyntaxAccepted" options in the Orthanc configuration file." |
| `LittleEndianExplicitTransferSyntax` (`1.2.840.10008.1.2.1`) | "When possible, Orthanc will prefer the LittleEndianExplicitTransferSyntax transfer syntax (1.2.840.10008.1.2.1)." |

The concrete `*TransferSyntaxAccepted` switches, their default values and their
comments are reproduced in
[`06-configuration/dicom-configuration-reference.md`](../06-configuration/dicom-configuration-reference.md)
and the full default configuration file is included as
[`06-configuration/orthanc-configuration-1.13.1.json`](../06-configuration/orthanc-configuration-1.13.1.json).

## Related material

- SOP Classes for which these syntaxes are negotiated:
  [`02-sop-classes/supported-sop-classes.md`](../02-sop-classes/supported-sop-classes.md)
- Transcoding over HTTP / ingest transcoding options (version-specific):
  see the DICOM sections of the reference configuration files in
  [`06-configuration/`](../06-configuration/).
