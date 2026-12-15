# Testing, reliability and operations

Source of truth: plan §10, §11, §12, §14. This file is the working contract while coding.

## Test harness (no licence, no vendor needed)

| Need | Use |
|---|---|
| Test PACS | Orthanc (lightweight, DIMSE + DICOMweb) or dcm4chee-arc |
| Modality simulator | dcm4che `storescu`, `findscu`, `storescp` |
| HL7 simulator | Mirth Connect channel, or a small MLLP stub that emits golden messages |
| Load | k6/Locust for HTTP, `storescu` loop for DICOM |
| PACS conformance check | the vendor's DICOM conformance statement, read in Phase 0, not after go-live |

Orthanc is the default because it implements both DIMSE and DICOMweb — it lets one container act as
"a PACS with STOW-RS" and another as "a PACS with DIMSE only", which is exactly the D2 fork.

## Test levels

| Level | Scope | Notes |
|---|---|---|
| Unit | DICOM↔EMR and HL7↔EMR mapping, accession generation, state machine, idempotency keys | xUnit in the RIG solution; a new `DanpheEMR.Tests` (net461, xUnit) for new EMR services only |
| Integration | C-STORE in/out, MWL C-FIND, QIDO/WADO/STOW round-trip, ORM/ORU parse and emit | Against Orthanc/dcm4chee; assert on the PACS, not on log lines |
| Contract | Golden HL7 messages per vendor, DICOM conformance statements per device | Fixtures stored in the repo, one file per vendor variant |
| API | New EMR endpoints, service token, viewer token, error envelopes | Postman/newman or `WebApplicationFactory` on new controllers |
| Security | Token scope/expiry, IP allowlist, TLS handshake, PHI redaction, audit completeness | OWASP ZAP baseline + log-grep assertions |
| Performance | 500 MB multi-series CT STOW, 20 concurrent viewers, 100k-study index queries | Measure p95, not averages |
| Clinical acceptance | Phantom studies, label/annotation fidelity in both viewers, report/sign/distribute, downtime drill | Radiologist-supervised UAT scripts |

Regression rule: before Phase 3 touches the SPA, capture baseline screenshots and a legacy-viewer
smoke test. Re-run after every change. Add an automated replay test for the legacy
`POST /api/Dicom` JSON contract so it cannot drift silently.

## Reliability contract

| Concern | Rule |
|---|---|
| Inbound durability | Persist to `RAD_INT_MessageLog` (inbox) **before** processing; ACK DICOM/MLLP only after commit |
| Outbound durability | `RAD_INT_Outbox` with a unique `IdempotencyKey` (`{StudyUID}:{SopUID}` or `{ControlId}`); at-least-once with dedupe at the receiver |
| Retries | Exponential backoff 1 min → 1 h, cap 24 h, per-destination circuit breaker |
| Permanent failures | Protocol-level rejections (`AR`, association rejected-permanent, 4xx-equivalent) are not retried; they go to `RAD_INT_DeadLetter` |
| Partial failure | Study registered but PACS forward failed ⇒ `IsAvailable=0`, visible as "received, not archived", retried in background |
| Duplicates | UID uniqueness in `RAD_INT_Study`; query-before-store on `StudyInstanceUID` |
| PACS outage | Modalities still push to the RIG (it accepts and spools); reporting continues on existing studies; viewer says "archive unavailable" with retry |
| RIS outage | Outbound ORM queues; inbound reporting continues |
| EMR outage | RIG keeps accepting and storing; registration calls retry; nothing is lost |
| Clock | Store UTC; normalise DICOM DA/TM; Nepali (BS) dates are display-only |
| Referential integrity | FK to `RAD_*`/`PAT_*` is `NO ACTION`; no cascades into clinical data |

Every outbox row is inspectable: destination, attempt count, next attempt time, last error. An
operator can cancel, replay or discard a row, and that action is audited.

## Observability

| Signal | Implementation |
|---|---|
| Structured logs | Serilog with `CorrelationId = AccessionNumber ?? StudyInstanceUID`, plus `Interface`, `Direction`, `PeerAeTitle`, `DurationMs`; PHI redacted by policy |
| Metrics | Counters/histograms per interface: in/out, failures, retry depth, queue age, WADO bytes/sec, per-modality volume; exposed on RIG `/metrics` |
| Tracing | Optional OpenTelemetry in the RIG, W3C `traceparent` propagated on EMR calls — additive, no EMR change |
| Health | RIG `/health` (PACS reachable, queue depth, DB reachable) and `GET /api/RadiologyIntegration/health` for the admin screen |
| Alerts | Queue age > 10 min, dead-letter > 0, PACS unreachable > 5 min, HL7 NAK rate > 1%, study volume deviation > 3σ |
| Dashboards | Daily volume by modality, turnaround (order → acquired → signed), unmatched studies, failed forwards |

The existing codebase swallows integration errors (LIS) and has a commented-out Serilog SQL sink, so
observability has to be built deliberately here — do not model it on the legacy integrations.

## Deployment

| Item | Plan |
|---|---|
| EMR | No hosting change. New controllers and tables deploy with the normal IIS publish. App-pool recycling is safe because nothing long-lived is added to IIS |
| RIG | Windows Service (`DanpheRadiologyGateway`), .NET 8 self-contained, `sc create` or NSSM with recovery actions, dedicated low-privilege account, SQL `db_datareader`/`db_datawriter` on `RAD_INT_*` only |
| Network | 11112/TLS (modality VLAN), 8443/TLS (viewer VLAN), 2575/TLS (RIS host), outbound to PACS/RIS; AE-title ↔ IP matrix documented |
| Certificates | Per endpoint in `LocalMachine\My`, rotation documented, DICOM TLS client cert if the PACS requires it |
| Config | RIG `appsettings.json` for endpoints/timeouts + certificate thumbprints; secrets via DPAPI or the `Radiology` parameter group |
| CI | Needs a real server build (`msbuild` on `DanpheEMR.sln`) and a RIG `dotnet publish` plus test stages. The current pipeline builds only Angular and contains a non-terminating `ng build --watch` — fixing that is a prerequisite, not part of this feature |
| Rollback | Flags off + stop the RIG service restores today's behaviour. DB changes are additive, so no down-migration. Keep the previous RIG build for one release |

## Runbook items the implementer must write

Start/stop and recovery, AE-title changes, certificate rotation, dead-letter replay, reconciliation
run, PACS cutover, and a downtime drill. Each with the exact command and the expected output.

## Verification honesty

- No `msbuild`, `dotnet` or `sqlcmd` on this machine (measured). The EMR compile gate and DDL apply
  cannot be run here; say so instead of claiming a pass.
- A green Angular build proves nothing about backend or interface behaviour.
- A successful `storescu` exit code proves a transfer completed, not that the study is archived —
  assert on the PACS query and on `RAD_INT_Study.IsAvailable`.
- Never mark a phase's exit criteria met on the basis of a partial run.
