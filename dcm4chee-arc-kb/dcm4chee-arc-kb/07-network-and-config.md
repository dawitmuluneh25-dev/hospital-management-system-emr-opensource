---
id: network-config
title: Network interfaces, AE configuration, and URL map of configuration pages
source: https://dcm4chee-arc-cs.readthedocs.io/en/latest/networking/config.html
section: "4.3, 4.4"
tags: [network, ipv6, ae-title, ldap, configuration, rules, export-rule, retention, coercion, hl7, ui-config, url-map]
use_when: Looking for default AE titles/ports, or deciding which configuration reference page to fetch for a given feature.
---

# 4.3 Network interfaces and 4.4 Configuration

## 4.3 Network interfaces

- Indifferent to the physical medium; depends on OS and hardware.
- If host names (not IPs) are used for remote AE presentation addresses, the application depends on the OS name resolution.
- **IPv4 and IPv6 supported**. None of the optional IPv6 configuration identification or security features are used.

## 4.4.1 AE Title / Presentation Address mapping

AE Title to TCP/IP address and port mapping is configurable and set at install time by installation personnel (stored in LDAP, see `08-security.md`).

Table 4.74 "Default Application Entity Characteristics" (as printed; the names look like a legacy template, see gotchas):

| Application Entity | Role | Default AE Title | Default TCP/IP port |
| --- | --- | --- | --- |
| STORAGE-SCU | SCU | `EX_STORE_SCU` | None |
| STORAGE-SCP | SCP | `EX_STORE_SCP` | 4000 |
| QUERY-RETRIEVE-SCP | SCP | `EX_QUERY_SCP` | 5000 |

- STORAGE-SCU and the Q/R ("DCM4CHEE SCP") AE **may share an AE Title**; the **STORAGE-SCP AE must not** share its title with the other two.
- **Remote AE mapping** (external AE Title to host/port) is configured at install. It is **required to resolve C-MOVE Destination AEs**; it
  must be correct for the Q/R AE to work as C-MOVE SCP.

## 4.4.2 Parameters (configuration reference): NOT INGESTED

The configuration model is hierarchical (LDAP): **Device > Network Connection / Network AE > Transfer Capability; Device Extension (Archive
Device, Web Application, Keycloak Client, HL7 Application, Audit Logger, Image Reader/Writer, UI Configuration); Network AE Extension (Archive
Network AE with rules)**. These pages could not be fetched by the tool and are mapped here by title only. Base URL for every row:
`https://dcm4chee-arc-cs.readthedocs.io/en/latest/networking/config/<slug>.html`.

| Area | Page title (slug) |
| --- | --- |
| Index | Parameters (`params`) |
| Device | Device (`device`) |
| Connections | Network Connection (`networkConnection`); Network Connection Extension (`dcmNetworkConnection`) |
| AEs | Network AE (`networkAE`); Transfer Capability (`transferCapability`); Transfer Capability Extension (`dcmTransferCapability`); Network AE Extension (`dcmNetworkAE`); Archive Network AE (`archiveNetworkAE`) |
| AE rules (4.4.2.1.2.2.1.x) | Export Rule (`exportRule`); Export Priors Rule (`exportPriorsRule`); MPPS Forward Rule (`mppsForwardRule`); RESTful Forward Rule (`rsForwardRule`); Archive Compression Rule (`archiveCompressionRule`); Archive Attribute Coercion - Legacy (`archiveAttributeCoercion`); Archive Attribute Coercion - New (`archiveAttributeCoercion2`); Study Retention Policy (`studyRetentionPolicy`); Store Access Control ID Rule (`storeAccessControlIDRule`); UPS on Store (`upsOnStore`); UPS on UPS Completed (`upsOnUPSCompleted`); UPS on UPS Canceled (`upsOnUPSCanceled`) |
| Device extension | Device Extension (`dcmDevice`); Web Application (`webApplication`); Keycloak Client (`keycloakClient`); Image Writer (`imageWriter`); Image Reader (`imageReader`) |
| HL7 | HL7 Application (`hl7Application`); Archive HL7 Application (`archiveHL7Application`); HL7 Forward Rule (`hl7ForwardRule`); HL7 Export Rule (`hl7ExportRule`); UPS on HL7 (`upsOnHL7`); HL7 Prefetch Rule (`hl7PrefetchRule`); HL7 Study Retention Policy (`hl7StudyRetentionPolicy`); Scheduled Station for HL7 Order (`hl7OrderScheduledStation`); SPS Status for HL7 Order (`hl7OrderSPSStatus`) |
| Audit | Audit Logger (`auditLogger`); Audit Suppress Criteria (`auditSuppressCriteria`); Audit Record Repository (`auditRecordRepository`) |
| Archive Device and children | Archive Device (`archiveDevice`); Attribute Filter (`attributeFilter`); Attribute Set (`attributeSet`); Bulk Data Descriptor (`bulkData`); Storage (`storage`); Query Retrieve View (`queryRetrieveView`); Queue (`queue`); Metrics Descriptor (`metrics`); PDQ Service (`pdqService`); Exporter Descriptor (`exporter`); Rejection Note (`rejectionNote`); Change Access Control ID Rule (`changeAccessControlIDRule`); UPS Processing Rule (`upsProcessingRule`); ID Generator (`idGenerator`); MWL Import (`mwlImport`); MWL Idle Timeout (`mwlIdleTimeout`) |
| UI configuration | UI Configuration (`uiConfig`); UI Language Config (`uiLanguage`); UI Language Profile (`uiLanguageProfile`); Aet drop-down list (`uiAet`); Web App drop-down list (`uiWebApp`); UI Permission (`uiPermission`); UI Filter Template (`uiFilterTemplate`); UI Diff Configuration (`uiDiffConfig`); UI Diff Criteria (`uiDiffCriteria`); UI Table Configuration (`uiTable`); UI Study Table Columns (`uiTableColumns`); UI Elasticsearch Configuration (`uiElasticsearch`); UI Elasticsearch URL (`uiElasticsearchURL`); UI Cluster Configuration (`uiDeviceCluster`); UI Dashboard Configuration (`uiDashboard`); Compare Side (`uiCompareSide`); UI Dialog Template (`uiDialogTemplate`) |

Mapping from behaviours in this KB to the page that configures them (by name only; verify on the page):
overwrite/attribute-update policies, storage commitment retries, store permission, access control IDs, retention, compression, export,
forwarding -> *Archive Network AE* and its rule pages; storage backends and cache-archive thresholds -> *Storage*; retrieve views and
hiding rejected objects -> *Query Retrieve View* and *Rejection Note*; AE/IP allow-lists -> *Network AE*; TLS and ports -> *Network
Connection*; audit destinations -> *Audit Logger* / *Audit Record Repository*; OIDC -> *Keycloak Client* / *Web Application*.
