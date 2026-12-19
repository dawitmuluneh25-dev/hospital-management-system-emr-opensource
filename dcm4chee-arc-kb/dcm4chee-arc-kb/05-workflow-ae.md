---
id: workflow-ae
title: Workflow Application Entity specification
source: https://dcm4chee-arc-cs.readthedocs.io/en/latest/networking/specs/workflow/workflow.html
section: "4.2.3"
tags: [mpps, mwl, ups, ian, instance-availability-notification, workflow, forwarding]
use_when: Forwarding MPPS, sending IAN, or checking which worklist/UPS SOP Classes the archive serves.
---

# 4.2.3 Workflow Application Entity

| SOP Class | UID | SCU | SCP |
| --- | --- | --- | --- |
| Modality Performed Procedure Step | `1.2.840.10008.3.1.2.3.3` | Yes | Yes |
| Instance Availability Notification | `1.2.840.10008.5.1.4.33` | Yes | No |
| Modality Worklist | `1.2.840.10008.5.1.4.31` | No | Yes |
| Unified Procedure Step - Push / Watch / Pull / Event | `1.2.840.10008.5.1.4.34.6.1` / `.6.2` / `.6.3` / `.6.4` | No | Yes |

## Association policies

- Accepts multiple simultaneous associations from peers (unlimited by default, configurable).
- Initiates **one association at a time** to send MPPS N-CREATE/N-SET, and **one at a time** to send IANs.
- Asynchronous operations: unlimited by default, configurable. Implementation Class UID `1.2.40.0.13.1.3`, Version `dcm4che-5.xx.yy`.

## Association initiation

| Activity | Proposed presentation context |
| --- | --- |
| **Forward Modality Performed Procedure Step** | MPPS `1.2.840.10008.3.1.2.3.3`; Implicit VR LE `1.2.840.10008.1.2` and Explicit VR LE `1.2.840.10008.1.2.1`; role **SCU/SCP**; no extended negotiation |
| **Send Instance Available Notification** | IAN `1.2.840.10008.5.1.4.33`; Implicit VR LE and Explicit VR LE; role SCU; no ext. neg. |

## Not specified upstream (`<TODO>`)

- 4.2.3.3.1.1 Description and sequencing (MPPS forward)
- 4.2.3.3.1.3 SOP specific conformance (MPPS forward)
- 4.2.3.3.2.1 Description and sequencing (IAN)
- 4.2.3.3.2.3 SOP specific conformance (IAN)
- 4.2.3.4 Association Acceptance Policies

So the statement does **not** say how MWL C-FIND, MPPS receipt, or UPS are processed on the accepting side; the MWL and UWL C-FIND
matching-key tables are in `04-query-retrieve-ae.md` (Tables 4.33, 4.34).
Configuration attributes for forwarding exist (see `07-network-and-config.md`: *MPPS Forward Rule*, *UPS on Store*, *UPS on HL7*,
*UPS Processing Rule*, *MWL Import*), but their pages were not ingested.
