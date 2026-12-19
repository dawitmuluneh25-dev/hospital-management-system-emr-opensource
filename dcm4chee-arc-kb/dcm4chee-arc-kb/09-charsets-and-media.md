---
id: charsets-media
title: Character sets and media interchange
source: https://dcm4chee-arc-cs.readthedocs.io/en/latest/charsets.html
section: "5, 6"
tags: [character-set, specific-character-set, utf-8, iso-2022, gb18030, hl7, media]
use_when: Handling non-Latin names, choosing Specific Character Set values, or HL7 MSH-18 encodings; confirming there is no media (DICOMDIR) support.
---

# 5 Media interchange

**Media Storage is not supported.** (No DICOMDIR / File-Set creation or reading.)

# 6 Support of character sets

All **extended character sets defined in DICOM 2017**, single-byte and multi-byte, plus **ISO 2022 code extension** techniques in DICOM
messages. Names/strings in received instances (network) and in the local DB are decoded and displayed correctly.

| Description | DICOM (0008,0005) | HL7 MSH-18 |
| --- | --- | --- |
| Latin 1 / 2 / 3 / 4 | ISO_IR 100 / 101 / 109 / 110 | 8859/1, /2, /3, /4 |
| Cyrillic | ISO_IR 144 | 8859/5 |
| Arabic | ISO_IR 127 | 8859/6 |
| Greek | ISO_IR 126 | 8859/7 |
| Hebrew | ISO_IR 138 | 8859/8 |
| Latin 5 | ISO_IR 148 | 8859/9 |
| Japanese | ISO_IR 13 | ISO IR14 |
| Thai | ISO_IR 166 | CNS 11643-1992 (as printed) |
| ISO 2022 variants: IR 6, 100, 101, 109, 110, 144, 127, 126, 138, 148, 13, 166, 87, 159 (Japanese), 149 (Korean), 58 (Simplified Chinese) | `ISO 2022 IR n` | **not supported in HL7** |
| Unicode UTF-8 | ISO_IR 192 | UNICODE UTF-8 |
| GB18030 | GB18030 | GB 18030-2000 |
| GBK | GBK | GB 18030-2000 |

Footnote: escape sequences for multiple character sets in **HL7 v2 messages are not supported**. If a feed uses ISO 2022 multi-charset
escapes in HL7, convert to UTF-8 upstream.
