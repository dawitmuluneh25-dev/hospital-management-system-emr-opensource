---
id: sop-ts
title: SOP Classes and Transfer Syntaxes
source: https://dcm4chee-arc-cs.readthedocs.io/en/latest/networking/specs/storage/storage.html
section: "4.2.1.1, 4.2.1.4.1.2, 4.2.2.1, 4.2.2.3.1.2"
tags: [sop-class, uid, transfer-syntax, jpeg, jpeg2000, htj2k, rle, mpeg, hevc, compression, storage]
use_when: Looking up a SOP Class or Transfer Syntax UID, deciding what to propose/accept in association negotiation, or what compression targets exist.
---

# SOP Classes and Transfer Syntaxes

**Application Context Name** (always accepted and proposed, all AEs): `1.2.840.10008.3.1.1.1`.
**Default SOP Class lists** can be changed by configuration; the tables are defaults ("possible to support additional or fewer").

## Role split (default)

| AE | Storage SOP Classes | Verification | Other |
| --- | --- | --- | --- |
| Storage AE | **SCP** only (SCU = No) | SCU Yes, SCP Yes | Storage Commitment Push Model SCP (`1.2.840.10008.1.20.1`) |
| Query/Retrieve AE | **SCU** only (SCP = No) | SCU Yes, SCP Yes | Q/R (below) |

## Verification and Query/Retrieve UIDs

| SOP Class | UID | Q/R AE SCU | Q/R AE SCP |
| --- | --- | --- | --- |
| Verification | `1.2.840.10008.1.1` | Yes | Yes |
| Patient Root Q/R - FIND | `1.2.840.10008.5.1.4.1.2.1.1` | No (4.2.2 table) | Yes |
| Patient Root Q/R - MOVE | `1.2.840.10008.5.1.4.1.2.1.2` | No (4.2.2 table) | Yes |
| Patient Root Q/R - GET | `1.2.840.10008.5.1.4.1.2.1.3` | No | Yes |
| Study Root Q/R - FIND | `1.2.840.10008.5.1.4.1.2.2.1` | Yes | Yes |
| Study Root Q/R - MOVE | `1.2.840.10008.5.1.4.1.2.2.2` | Yes | Yes |
| Study Root Q/R - GET | `1.2.840.10008.5.1.4.1.2.2.3` | No | Yes |
| Storage Commitment Push Model | `1.2.840.10008.1.20.1` | No | Yes (Storage AE) |

## Workflow UIDs (4.2.3.1)

| SOP Class | UID | SCU | SCP |
| --- | --- | --- | --- |
| Modality Performed Procedure Step | `1.2.840.10008.3.1.2.3.3` | Yes | Yes |
| Instance Availability Notification | `1.2.840.10008.5.1.4.33` | Yes | No |
| Modality Worklist | `1.2.840.10008.5.1.4.31` | No | Yes |
| Unified Procedure Step - Push | `1.2.840.10008.5.1.4.34.6.1` | No | Yes |
| Unified Procedure Step - Watch | `1.2.840.10008.5.1.4.34.6.2` | No | Yes |
| Unified Procedure Step - Pull | `1.2.840.10008.5.1.4.34.6.3` | No | Yes |
| Unified Procedure Step - Event | `1.2.840.10008.5.1.4.34.6.4` | No | Yes |

## Storage SOP Class families (default, Storage AE SCP / Q/R AE SCU)

Source groups: **Image**, **Video**, **Structured Report**, **Other**. Selected UIDs (copied from the source):

| SOP Class | UID |
| --- | --- |
| Computed Radiography Image Storage | `1.2.840.10008.5.1.4.1.1.1` |
| Digital X-Ray Image Storage - For Presentation / For Processing | `1.2.840.10008.5.1.4.1.1.1.1` / `1.2.840.10008.5.1.4.1.1.1.1.1` |
| Digital Mammography X-Ray - For Presentation / For Processing | `1.2.840.10008.5.1.4.1.1.1.2` / `1.2.840.10008.5.1.4.1.1.1.2.1` |
| CT Image Storage / Enhanced CT / Legacy Converted Enhanced CT | `1.2.840.10008.5.1.4.1.1.2` / `.2.1` / `.2.2` |
| CT Image Storage - For Processing SCP | `1.2.840.10008.5.1.4.1.1.2.3` |
| MR Image Storage / Enhanced MR / Enhanced MR Color / Legacy Converted Enhanced MR | `1.2.840.10008.5.1.4.1.1.4` / `.4.1` / `.4.3` / `.4.4` |
| MR Spectroscopy Storage | `1.2.840.10008.5.1.4.1.1.4.2` |
| Ultrasound Image Storage / Multi-frame Ultrasound | `1.2.840.10008.5.1.4.1.1.6.1` / `1.2.840.10008.5.1.4.1.1.3.1` |
| Enhanced US Volume Storage | `1.2.840.10008.5.1.4.1.1.6.2` |
| Photoacoustic Image Storage | `1.2.840.10008.5.1.4.1.1.6.3` |
| Secondary Capture Image Storage | `1.2.840.10008.5.1.4.1.1.7` |
| Multi-frame Grayscale Byte / Word / True Color SC | `...7.2` / `...7.3` / `...7.4` (prefix `1.2.840.10008.5.1.4.1.1.`) |
| X-Ray Angiographic Image Storage / Enhanced XA | `1.2.840.10008.5.1.4.1.1.12.1` / `.12.1.1` |
| X-Ray Radiofluoroscopic / Enhanced XRF | `1.2.840.10008.5.1.4.1.1.12.2` / `.12.2.1` |
| Nuclear Medicine Image Storage | `1.2.840.10008.5.1.4.1.1.20` |
| Positron Emission Tomography Image Storage / Enhanced PET | `1.2.840.10008.5.1.4.1.1.128` / `.130` |
| RT Image Storage | `1.2.840.10008.5.1.4.1.1.481.1` |
| VL Whole Slide Microscopy Image Storage | `1.2.840.10008.5.1.4.1.1.77.1.6` |
| Video Endoscopic / Microscopic / Photographic (Video SOP Classes) | `1.2.840.10008.5.1.4.1.1.77.1.1.1` / `.77.1.2.1` / `.77.1.4.1` |
| Basic Text SR / Enhanced SR / Comprehensive SR / Comprehensive 3D SR / Extensible SR | `...88.11` / `.88.22` / `.88.33` / `.88.34` / `.88.35` |
| Key Object Selection Document Storage | `1.2.840.10008.5.1.4.1.1.88.59` |
| X-Ray Radiation Dose SR | `1.2.840.10008.5.1.4.1.1.88.67` |
| 12-lead ECG Waveform Storage | `1.2.840.10008.5.1.4.1.1.9.1.1` |
| Grayscale Softcopy Presentation State | `1.2.840.10008.5.1.4.1.1.11.1` |
| Segmentation Storage / Label Map Segmentation | `1.2.840.10008.5.1.4.1.1.66.4` / `.66.7` |
| Parametric Map Storage | `1.2.840.10008.5.1.4.1.1.30` |
| Raw Data Storage | `1.2.840.10008.5.1.4.1.1.66` |
| Encapsulated PDF / CDA / STL / OBJ / MTL | `...104.1` / `.104.2` / `.104.3` / `.104.4` / `.104.5` |
| RT Dose / Structure Set / Plan | `1.2.840.10008.5.1.4.1.1.481.2` / `.481.3` / `.481.5` |

Other families included by default (not enumerated here): ophthalmic images and measurements, confocal/dermoscopic/corneal
maps, breast tomosynthesis and projection, intravascular OCT, waveforms (ECG, EEG, EMG, EOG, respiratory, arterial pulse,
body position, audio, hemodynamic, cardiac electrophysiology), all presentation-state classes (including volumetric/MPR/blending
and **Variable Modality LUT** `...11.12`), registrations and fiducials, surface scans, real-world value mapping, tractography,
content assessment, microscopy bulk annotations, CT/XA performed procedure protocols (`...200.2`, `...200.8`), the full RT
family (including C-Arm, tomotherapeutic, robotic radiation sets/records and delivery instructions), retired classes (stored print,
hardcopy, standalone overlay/curve/LUT, trial SR, VL trial), and **vendor-private** classes: Fuji, GE, Philips (3D, MR, X-ray,
Live/Run, cardio), PixelMed, PMOD, Toshiba, Agfa, ERAD, Siemens, TomTec, and three **dcm4che private** encapsulated classes
`1.2.40.0.13.1.5.1.4.1.1.104.1` (Genozip), `.104.2` (Bzip2 VCF), `.104.3` (Bzip2 Document).
Full table: https://dcm4chee-arc-cs.readthedocs.io/en/latest/networking/specs/storage/storage.html (Table 4.1).

## Transfer Syntaxes accepted by the Storage AE (and proposed by the Q/R AE as SCU), by object family

**Presentation Context default roles**: Storage AE accepts all listed Storage SOP Classes as SCP. Only **Implicit VR Little Endian**
is proposed for Storage Commitment. If several TS are in one Presentation Context, preference = proposal order.

### Image Storage SOP Classes (Table 4.8; Table 4.24 for Q/R SCU)

| Transfer Syntax | UID |
| --- | --- |
| Implicit VR Little Endian | `1.2.840.10008.1.2` |
| Explicit VR Little Endian | `1.2.840.10008.1.2.1` |
| JPEG Baseline (Process 1) | `1.2.840.10008.1.2.4.50` |
| JPEG Extended (Process 2 & 4) | `1.2.840.10008.1.2.4.51` |
| JPEG Lossless, Non-Hierarchical (Process 14) | `1.2.840.10008.1.2.4.57` (Q/R table prints `.4.54`; see gotchas) |
| JPEG Lossless, First-Order Prediction (Process 14 [SV 1]) | `1.2.840.10008.1.2.4.70` |
| JPEG-LS Lossless | `1.2.840.10008.1.2.4.80` |
| JPEG-LS Lossy (Near-Lossless) | `1.2.840.10008.1.2.4.81` |
| JPEG 2000 (Lossless Only) | `1.2.840.10008.1.2.4.90` |
| JPEG 2000 | `1.2.840.10008.1.2.4.91` |
| High-Throughput JPEG 2000 (Lossless Only) | `1.2.840.10008.1.2.4.201` |
| HTJ2K with RPCL (Lossless Only) | `1.2.840.10008.1.2.4.202` |
| High-Throughput JPEG 2000 | `1.2.840.10008.1.2.4.203` |
| RLE Lossless | `1.2.840.10008.1.2.5` |

### Video Storage SOP Classes (Tables 4.9 / 4.25)

JPEG Baseline `1.2.840.10008.1.2.4.50`; MPEG2 MP@ML `.4.100` and fragmentable `.4.100.1`; MPEG2 MP@HL `.4.101` / `.4.101.1`;
H.264 High 4.1 `.4.102` / `.4.102.1`; H.264 BD-compatible High 4.1 `.4.103` / `.4.103.1`; H.264 High 4.2 for 2D `.4.104` / `.4.104.1`;
H.264 High 4.2 for 3D `.4.105` / `.4.105.1`; H.264 Stereo High 4.2 `.4.106` / `.4.106.1`; HEVC/H.265 Main 5.1 `.4.107`;
HEVC/H.265 Main 10 5.1 `.4.108` (all prefix `1.2.840.10008.1.2.`).

### SR Storage SOP Classes (Tables 4.10 / 4.26)

Implicit VR LE `1.2.840.10008.1.2`, Explicit VR LE `1.2.840.10008.1.2.1`, **Deflated Explicit VR LE** `1.2.840.10008.1.2.1.99`.

### Other Storage SOP Classes (Tables 4.11 / 4.27)

Implicit VR LE and Explicit VR LE only.

### Image compression on receive (Table 4.12), per source AE/HTTP client and attribute values

JPEG Baseline `.4.50`, JPEG Extended `.4.51`, JPEG Lossless FOP `.4.70`, JPEG-LS Lossless `.4.80`, JPEG 2000 Lossless `.4.90`,
JPEG 2000 `.4.91`. **Default: no image compression.**

### WADO-URI / WADO-RS / WADO-WS transfer syntax support

All reference the Q/R tables above (Tables 4.24 to 4.27). WADO-URI: if the requested TS is unsupported, the instance is returned in
**Implicit VR Little Endian**.
