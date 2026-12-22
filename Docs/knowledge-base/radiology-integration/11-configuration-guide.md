# Configuration guide

Where each setting lives, who owns it, and what must never be committed. **No secret values appear in
this document or this pack** — only key names and their purpose.

## 1. Configuration surfaces

| Surface | File / store | Owner | In this pack? |
|---|---|---|---|
| Web app settings | `Code/Websites/DanpheEMR/appsettings.json` (+ `App.config`) | EMR deployment | **No** — contains live credentials; key names only below |
| Runtime parameters | `CORE_CFG_Parameters` table, read through each DbContext's parameter entity | EMR deployment / hospital admin | No |
| Feature flags | same table, plus `appsettings.json` booleans | EMR deployment | No |
| Gateway settings | RIG `appsettings.json` (new) | Integration operator | No — created with the RIG |
| Endpoint registry | `RAD_INT_Endpoint` table (new, additive) | Radiology admin | No |
| Secrets | Windows certificate store (thumbprint referenced by config) or a parameter row | IT security | No |
| Connection strings | `appsettings.json`, password optionally encrypted and decrypted at startup | EMR deployment | No |

## 2. EMR `appsettings.json` — key names and purpose

| Key | Purpose | Sensitive |
|---|---|---|
| `Connectionstring` | EMR database | **Yes** |
| `ConnectionStringAdmin` | Admin database (audit sink, RBAC) | **Yes** |
| `ConnectionStringPACSServer` | PACS database (`DCM_*`) | **Yes** |
| `JwtTokenConfig` (`JwtKey`, `JwtAudience`, `JwtIssuer`, `JwtValidMinutes`) | User session token; valid minutes is 1440 by design | **Yes** (key) |
| `IsAuditEnable` | Master switch for Audit.NET; currently `true` | No |
| `FileStorageRelativeLocation` | Upload root relative to `wwwroot` | No |
| `ApplicationVersionNum` | Build/version label (`CMH_V3.11.11`) | No |
| `ngbuildpath` | Where the SPA build output is served from | No |
| `LISDataBaseUrl` | External LIS service (`http://localhost:51422/`); not part of this repository | No |
| `CacheExpirationMinutes` | Cache lifetime | No |
| `highlightAbnormalLabResult` | Lab UI behaviour | No |
| `EnableDirectFonePay`, `EnableFewaPay` | Payment feature flags | No |
| `DemoEnvironment.IsDemoEnvironment` | Demo-mode flag | No |
| `environment.isdevelopment` | Enables Swagger, node_modules file server, dev error page | No |
| `GoogleDriveFileUpload.*` | Drive upload credentials and paths | **Yes** (service-account key path) |

Any change to these in a radiology phase is a red flag: this table exists so a reviewer can see that
the integration adds new keys rather than editing existing ones.

## 3. New configuration the integration introduces

| Item | Where | Notes |
|---|---|---|
| `IntegrationTokenConfig` (`Issuer`, `Audience`, `SigningKey`, `LifetimeMinutes`, `AllowedRemoteAddresses`) | `appsettings.json` + `MyConfiguration` | **Separate from `JwtTokenConfig`**: machine tokens must never be signed with the user JWT key. `SigningKey` is an HS256 pre-shared secret of at least 32 characters and is **empty in the committed file** — the deployment supplies it. `AllowedRemoteAddresses` is a comma-separated list of `a.b.c.d` / `a.b.c.d/n` entries; empty means "no address restriction", acceptable only on a VLAN-restricted listener. Missing `Issuer`/`Audience`/`SigningKey` fails closed: every machine call returns 503, never an unauthenticated 200. Clock skew is fixed at one minute in `ServiceIdentityAttribute`, not configurable |
| Radiology feature flags | `CORE_CFG_Parameters`, group `Radiology` | One flag per phase path; **default off**; read through the module's parameter entity. Seeded by `RAD_INT_003_seed_feature_flags.sql`, which inserts only missing rows: `Radiology.Integration.Enabled`, `.StudyRegistration`, `.StudyIndexRead`, `.UnmatchedQueue`, `.WorkflowState` |
| PACS/RIS credentials | parameter row in group `Radiology`, or DPAPI-protected RIG setting | Never in `appsettings.json`, never in the repo |
| Endpoints, AE titles, TLS choice | `RAD_INT_Endpoint` rows | Data, not config: changeable without a deploy, auditable |
| Certificate thumbprints | RIG `appsettings.json` | Reference only — the certificate stays in `LocalMachine\My` |
| Backoff, queue-age alert thresholds, retention days | RIG `appsettings.json` | Documented in the runbook |
| `Gateway:Pacs` — outbound archive destination | RIG `appsettings.json` | `Host`, `Port`, `CallingAeTitle` (`DANPHE_RIG`), `CalledAeTitle`, `UseTls`, `PollSeconds`, `MaxAttempts`, `BaseRetrySeconds`, `MaxRetrySeconds`, `AssociationTimeoutMs`. **`Enabled` defaults to false and `CalledAeTitle` ships as `PACS_PLACEHOLDER` on purpose**: `Validate()` refuses to start the forwarder while the placeholder is present, because a gateway that forwards to a non-existent AE title acknowledges studies locally and archives nothing. Only DIMSE C-STORE outbound is implemented — STOW-RS waits on D2 |

### 3.1 Outbound queue behaviour (Phase 2)

One sidecar per staged instance, `<instance>.dcm.forward.pending.json`, written by `DicomInbox.SaveAsync`
**before** the C-STORE response is Success. Consequences worth knowing operationally:

- A crash between staging and delivery leaves a queued item, not an orphan; the queue is a directory
  scan, so it survives restarts and is backed up with the pixels.
- Failure backs off exponentially from `BaseRetrySeconds` to `MaxRetrySeconds`. At `MaxAttempts` the
  instance is dead-lettered: the `.dcm` stays, the sidecar becomes `.forward.dead.json`, and
  `/metrics` exposes `danphe_rig_pacs_dead_letter`. Recovery is a re-queue, not a restore.
- A non-Success C-STORE status is treated as a failure. Warning is **not** delivery.
- Retries stop at the first failure in a pass: if the archive is down, every item would fail
  identically and a per-item retry storm turns an outage into a log flood.
- One file per instance is chatty by design at Phase 2 volumes; if the queue ever exceeds a few
  thousand items, that is the signal to move it to a table, not to tune the poll interval.

### 3.2 Reconciliation (`Gateway:Reconciliation`)

Compares `RAD_INT_Study` with the studies the archive actually reports, via a study-level C-FIND.
Disabled by default, and it **requires `Gateway:Pacs` to be enabled** because it queries through the
same endpoint.

| Setting | Default | Note |
|---|---|---|
| `Enabled` | `false` | Opens an association to the archive on a schedule |
| `IntervalMinutes` | `1440` | Daily. The first pass waits one interval — running at startup would race the forwards it audits |
| `PageSize` | `200` | Keyset pages through the index by `StudyIndexId` |
| `MaxIndexRows`, `MaxArchiveStudies` | `100000` | Hard stops so a runaway table cannot hold a sweep open |
| `MaxReportedDifferences` | `500` | List length in the report; **counts stay exact** |
| `ReportDirectory` | `Logs/reconciliation` | Anchored to the application directory, not the working directory |

What the two directions mean, because they are not the same problem:

- **Indexed, not archived** — the clinical failure. The EMR believes the study exists and a radiologist
  cannot open it. Expected signature of a dead-lettered forward.
- **Archived, not indexed** — the integration failure. Images exist that no order points at, usually a
  modality sending to the wrong AE title.

The pass is **report-only**: it never re-sends, deletes or re-registers. Every difference has two
plausible explanations (genuinely missing, or a query that did not match), and a job that guesses
between them turns into an outage. A truncated sweep is never reported as clean, even when the sets
match — a cut-short answer is not evidence of agreement.

Reports are JSON under `Logs/reconciliation/reconciliation-<utc>.json`; the last result is on `/health`
under `reconciliation`, and `/metrics` exposes `danphe_rig_reconciliation_*`.

## 4. Network and ports

| Surface | Port | Exposure | Control |
|---|---|---|---|
| DICOM SCP (C-STORE, MWL C-FIND) | 11112 (TLS) | Modality VLAN only | AE-title allowlist + IP allowlist |
| DICOMweb (QIDO/WADO/STOW) | 8443 (HTTPS) | Viewer network only | Bearer viewer token, study-scoped |
| HL7 MLLP | 2575 (TLS) | RIS/HIS host only | IP allowlist + registered `MSH-3/4` |
| Admin/health (`/health`, `/metrics`) | 8081 | Localhost/ops only | No public exposure |

Outbound from the RIG: PACS (DIMSE and/or HTTPS), RIS, and the EMR's HTTPS API. Every rule needs a
matching entry in the AE-title ↔ IP matrix before Phase 2.

## 5. Certificates

- TLS 1.2+ everywhere: HTTPS for APIs, DICOM TLS (PS3.15) for modalities and PACS, MLLP over TLS for HL7.
- One certificate per endpoint class, in the Windows certificate store, referenced by thumbprint.
- Rotation is a runbook step; the RIG must reload without a rebuild.
- A client certificate is added only if the PACS conformance statement demands mutual TLS.

## 6. Local bootstrap (reusable summary)

The environment-specific report is deliberately not in this pack; what is reusable, without hostnames
or account names:

```powershell
# 1. Server toolchain — SDK pinned by Code/Solutions/global.json
#    dotnet-install.ps1 -Version 8.0.302 -InstallDir "%USERPROFILE%\.dotnet" -NoPath

# 2. NuGet restore (projects use packages.config, not PackageReference)
nuget.exe restore Code\Solutions\DanpheEMR.sln -PackagesDirectory Code\Solutions\packages -NonInteractive

# 3. net461 reference assemblies without the admin-only Developer Pack
nuget.exe install Microsoft.NETFramework.ReferenceAssemblies.net461 -Version 1.0.3 -OutputDirectory <dir> -ExcludeVersion
dotnet build Code\Solutions\DanpheEMR.sln -v m "/p:TargetFrameworkRootPath=<dir>\build\"

# 4. SPA
cd Code\Websites\DanpheEMR\wwwroot\DanpheApp
npm install --legacy-peer-deps --no-audit --no-fund      # peer range is unsatisfiable without this
$env:NODE_OPTIONS='--openssl-legacy-provider'            # Angular CLI 7 uses Webpack 4 / MD4
ng build

# 5. Run — from the project folder, not from bin\
$env:ASPNETCORE_ENVIRONMENT='development'
dotnet run --no-build --no-launch-profile --project Code\Websites\DanpheEMR\DanpheEMR.csproj
```

Environment quirks worth knowing before spending time on them:

- `bin\Debug\net461\DanpheEMR.exe` cannot be run directly: `node_modules` is not copied and
  `Startup.Configure` throws on the missing dev file-server path. Use the content-root command above.
- `Properties/launchSettings.json` defines only an IIS Express profile; without Visual Studio, Kestrel
  is the path.
- Database: restore the vendor `.bak` (three files, including a FILESTREAM group) and run the admin SQL
  script batch by batch; FILESTREAM level 2 needs the minifilter driver, the registry keys and a Windows
  share name. `Database/CleanUpScript.sql` is destructive — never run it against a real database.
- The shipped backup may carry an expired `SoftwareLicense` row in `CORE_CFG_Parameters` (group
  `TenantMgnt`), in which case login redirects to `/Account/LicenseExpired`. That is vendor data, not a
  code defect: the remedy is a licence issued by the vendor, not a workaround.
- Third-party restore reports known-vulnerable transitive packages (`System.Text.Encodings.Web` 4.3.1,
  `Microsoft.AspNetCore.Http` 1.1.2, `Newtonsoft.Json` 11.x, `System.Net.Http` 4.3.x). Upgrading them is
  its own task and outside this project.

## 7. Never commit

`appsettings.json` values, connection strings, JWT or integration signing keys, certificate private
keys, PACS/RIS credentials, `credentials.json` for cloud upload, database backups (`*.bak`, now ignored
at the root), `bin/`, `obj/`, `packages/`, `node_modules/`, `dist/`, logs, and any file containing
patient data. `appsettings.json` is tracked in this repository — treat every edit to it as a potential
secret leak and review the diff before committing.

**Dead-letter replay.** A dead letter is not terminal. `GET /admin/outbox` on the admin listener lists
them (instance path, attempts, last error); `POST /admin/outbox/requeue` with `{"all":true}` or
`{"instancePaths":[...]}` puts them back in the queue with the attempt count reset to zero — an operator
re-queues *after* fixing the cause, and resuming at attempt 9 of 10 would dead-letter the study again
minutes later. Three guards, all verified against a running host:

- **Loopback only.** Enforced per request as well as by binding, so pointing `Admin:Url` at `0.0.0.0`
  does not hand the network a file-write primitive behind a requeue call (403 otherwise).
- **An empty body is a 400**, not "re-queue everything": a bare POST must not blast the whole pile into
  an archive that may still be broken.
- **Paths outside the staging root are refused**, and so is a dead letter whose `.dcm` is gone —
  re-queuing that would only fail again and hide that the study is not locally recoverable.
### 3.4 Capability sweep (`--probe-pacs`)

```
Danphe.RadiologyGateway.exe --probe-pacs
```

Asks the archive which SOP classes and transfer syntaxes it accepts, prints a matrix, writes a JSON
report under `Logs/pacs-probe/`, and exits with the failure count (0 = the archive accepted the floor:
Verification plus Implicit VR Little Endian for every modality SOP class in the matrix).

**It transmits no objects.** Every check is an association negotiation: the request proposes a
presentation context, the accept PDU says accepted / abstract-syntax-unsupported /
transfer-syntax-unsupported, and the probe releases. That is deliberate — a C-STORE would answer the
same question by writing test images into a clinical archive, and the archive that most needs probing
(Sante, which publishes no conformance statement) is also the one nobody wants polluted.

The UL PDUs are written by hand because fo-dicom's client can only build presentation contexts from
requests it intends to send. Two bugs came out of building it, both worth remembering:

- **Item lengths are big-endian** in DICOM UL (the dataset that follows is little-endian). Written
  little-endian, a 21-byte UID reads as 5376 and the peer drops the association without answering.
- **Verification SOP Class is `1.2.840.10008.1.1`**, not `1.2.840.10008.1.2.1` (that is Explicit VR
  Little Endian). The first sweep reported our own listener as unable to C-ECHO because of it.

Results are matched to proposals by presentation context ID, never by position: a peer may answer in
any order, and positional matching silently attributes one SOP class's verdict to another.
### 3.5 Viewer tokens (Phase 3 slice, built early)

`RAD_INT_ViewerToken` existed as a table; nothing minted or consumed it. It now has a codec and the
storage half of the flow: `IssueViewerToken` (verify the study is indexed, sign, record) and
`RedeemViewerToken` (verify signature, window and study scope, then consume). Flag:
`Radiology.Integration.ViewerToken`, default `'0'`.

**The token is deliberately not a JWT.** Both ends are ours, and a JWT library would mean two
different implementations across the net461 EMR and the .NET 8 gateway — the same class of bug that
already cost a day when JWT 5.1.4 remapped the `sub` claim and every valid service token was rejected.
One hand-written HMAC-SHA256 over a compact payload cannot disagree with itself across target
frameworks, and needs no package on either side.

Properties that matter operationally:

- **Study scope is checked at verification.** A valid token for another study is refused, not warned
  about — the token is the last thing between a browser and a patient's images.
- **The token is reusable until it expires — corrected 2026-12-23.** This list used to promise
  single use enforced by `UPDATE ... WHERE Jti = @p AND ConsumedOn IS NULL`. That statement was
  implemented but never called, so the promise was not kept by the running system, and the method has
  now been deleted. It cannot be wired as written: one viewer page load makes four reads with the
  same token (metadata, series, instances, one rendered frame) plus one per image clicked, so
  consuming on first use would break the page. `RAD_INT_ViewerToken.ConsumedOn` is reserved and stays
  null. Judge a token by its lifetime, not by a use count: 5 minutes default, 60 ceiling.
- **Fail closed on configuration**: a missing or short signing key refuses the token instead of
  skipping the signature check.
- **Default lifetime 5 minutes, hard ceiling 60**, with 30 seconds of tolerated skew.
- Only an **indexed** study can be given a token; a credential for an unknown UID would be a promise
  the EMR cannot keep.

**Superseded, 2026-12-21:** the HTTP endpoint that hands a token to the browser was deliberately left
out of this slice, and was then built as the `radiology/viewer` page (see §3.14). The reasoning above
held for a day; the flow it waited on is the one D3 already settled — a separate route beside the legacy
viewer.
### 3.6 STOW-RS outbound (D2 unlocked this)

`Gateway:Pacs:Transport` is `C-STORE` (default) or `STOW-RS`. C-STORE stays the default even though D2
settled on dcm4chee, so swapping transport is a configuration change and never a rewrite — and so a
failed DICOMweb experiment cannot take down the path that already works.

| Setting | Default | Note |
|---|---|---|
| `Transport` | `C-STORE` | `STOW-RS` posts to `{StowRsBaseUrl}/studies` |
| `StowRsBaseUrl` | empty | Include the AE title: `https://pacs:8443/dcm4chee-arc/aets/DCM4CHEE/rs` |
| `StowTimeoutMs` | `120000` | HTTP timeout per post |

**The verdict is the difficult part, not the POST.** A STOW-RS reply can be HTTP 200 and still carry a
Failed SOP Sequence (`0008,1198`) — the archive accepted the request and refused objects inside it. So a
delivery requires **2xx and no failed objects**; a partial answer is a failure, exactly as a C-STORE
Warning is not a delivery. An unreadable response body is a failure too, not an assumption of success.
An empty 2xx body is accepted, because PS3.18 allows an archive to answer without a dataset.

A plain `http` base URL is a **hard stop, not a warning**. `Validate()` returns it as a problem and
`DicomForwardService` refuses to start while any problem is outstanding. Measured, not assumed: a
gateway configured with `StowRsBaseUrl: http://…` came up with `pacs.running=false`, held the instance
as `pending=1`, and delivered nothing to a live receiver. Fail-closed is the intent — the deployment
owns the decision by supplying `https`.

A single real STOW has now been sent to a live DICOMweb peer (dcm4che `stowrsd`) using the production
client — see `00-handoff.md` §8.4 — but `stowrsd` has no TLS listener, so it cannot be the peer the
forwarding service itself talks to. Prove the service path against the real dcm4chee over `https`
before enabling `Transport: STOW-RS` in production.

### 3.7 Live STOW-RS check (`StowRsLiveCheck`)

```
dotnet run --project Code\Utilities\StowRsLiveCheck -c Release -- --url <stowBaseUrl> --file <instance.dcm>
```

Posts one instance with the production `StowRsClient`, prints the delivery verdict, and exits with the
number of failed checks (0 = stored). It exists for exactly the gap the `http` rule creates: a lab
DICOMweb peer without TLS can be reached by the client, never by the forwarding service. Point it at
the real archive over `https` before enabling `Transport: STOW-RS`.

### 3.8 Inbound STOW-RS (`Gateway:DicomWeb`)

The receiving half: a sender that speaks DICOMweb and not DIMSE posts a study to the gateway instead
of opening an association. Disabled by default, like every other listener.

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `false` | Mounts the store endpoint at all |
| `Prefix` | `/dicomweb` | Path base; the endpoint is `{Prefix}/studies` |
| `ApiToken` | — | **Required.** Shared bearer token, at least 32 characters. Empty is a startup problem, not a request-time one |
| `AllowCleartext` | `false` | Permits plain HTTP. Lab only; the value is echoed on `/health` so it cannot be left on unnoticed |
| `MaxRequestBytes` | 50 MiB | Body cap (1 MiB – 512 MiB) |
| `MaxInstancesPerRequest` | 100 | Instance cap per request (1 – 1000) |

Behaviour worth knowing before you point a sender at it:

- Requires `multipart/related` with a boundary; a bare `application/dicom` body is refused with 400 —
  it is a different transaction, not the same one written shorter.
- Stages through the same inbox and outbox as the DIMSE listener, so both transports agree about
  patient identity and write one sidecar per instance.
- Answers `200` when every instance was staged, `202` when some were, `409` when none were. The body is
  Native DICOM Model XML carrying `ReferencedSOPSequence` and `FailedSOPSequence`, so a real sender can
  tell what to retry.
- `401` for a missing or wrong token, `403` for cleartext when `AllowCleartext` is false.

Smallest working lab configuration:

```powershell
$env:Gateway__DicomWeb__Enabled='true'
$env:Gateway__DicomWeb__ApiToken='<at least 32 characters>'
$env:Gateway__DicomWeb__AllowCleartext='true'    # lab only
# then, from the dcm4che toolkit:
stowrs --url http://127.0.0.1:8081/dicomweb/studies --bearer <token> instance.dcm
```

### 3.9 Inbound HL7 v2 over MLLP (`Gateway:Hl7`)

The RIS/HIS pushes ADT and ORU messages here. Disabled by default.

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `false` | Starts the listener at all |
| `BindAddress` | `127.0.0.1` | Must be **loopback** until MLLP over TLS exists; an off-host cleartext clinical feed is refused at startup |
| `Port` | 2575 | MLLP port |
| `AllowedSenderAddresses` | `[]` | **Empty means loopback only** — the opposite of the DICOM listener, because MLLP has no AE title to fall back on |
| `MaxMessageBytes` | 1 MiB | Payload cap, framing excluded |
| `StorageDirectory` | `hl7-inbox` | Where messages and their metadata are staged |
| `SendingApplication` / `SendingFacility` | `DANPHE_RIG` / `DANPHE` | Identity asserted in ACK MSH-3/MSH-4 |
| `RegisterAdt` | `true` | Propagate staged ADT messages to the EMR. Off keeps messages staged and acknowledged but never sent — a diagnostic setting, not a deployment one |
| `RegistrationPollSeconds` | 15 | How often the sweep looks for unmarked messages (minimum 5) |

What the listener answers:

| Situation | ACK | Stored |
|---|---|---|
| Parsed and written to disk | `MSA\|AA\|<control id>` | Yes |
| Parsed `ORU^R01` with intake **off**, or any other unhandled type | `MSA\|AE\|<control id>\|<reason>` | No — refused before staging |
| Parsed `ORU^R01` with `Gateway:Hl7:IntakeOru` **on** | `MSA\|AA\|<control id>` if the EMR recorded it | Recorded through the EMR, not staged |
| Parsed but could not be stored | `MSA\|AE\|<control id>\|<reason>` | No — the sender keeps it |
| Not parseable (no MSH, no MSH-9, no MSH-10) | `MSA\|AR\|\|<reason>` | No |
| Framing broken or message truncated | none; the connection is closed | No |

The refusal rows exist because of what the old behaviour cost. Until Phase 4 closure, an `ORU^R01` was
written to disk, acknowledged `AA`, and then marked `IGNORED` by the sweep — the RIS was told its result had
been accepted and was entitled to forget it, while no report row was ever created. Only ADT has a handler,
so anything else is now answered `AE` with the type named in MSA-3, and nothing is stored. `AE` rather than
`AR` because a retry should still be possible once Phase 4b exists; `AR` would tell the sender to give up.

Verified against `hl7snd` on 2026-12-21: an `ORU^R01` returns
`MSA|AE|PROBE-ORU-1|Message type ORU^R01 is not accepted by this gateway yet; no result path exists (Phase 4b).`
and leaves nothing in the staging directory; the `ADT^A08` sent immediately afterwards still returns `MSA|AA|PROBE-ADT-1`
and is staged.

Lab run, with the third-party sender from the dcm4che toolkit:

```powershell
$env:Gateway__Hl7__Enabled='true'
$env:Gateway__Hl7__BindAddress='127.0.0.1'
$env:Gateway__Hl7__Port='2575'
# then:
hl7snd -c 127.0.0.1:2575 adt-a08.hl7
```

`hl7snd` prints the ACK it receives, so the acknowledgement is observable from the sender's side rather
than inferred from a log. A message with an empty MSH-10 is a fast way to see the AR path.

### 3.10 Outbound HL7 v2 result delivery (`Gateway:Hl7Outbound`)

The sending half. The EMR queues an `ORU^R01`, the gateway renders it, opens an MLLP connection to the
RIS/HIS, and reports what the peer said. Disabled by default, and disabled independently of `Gateway:Hl7`:
a site may accept ADT long before it is allowed to emit results.

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `false` | Delivers at all |
| `Host` | `127.0.0.1` | Peer address |
| `Port` | `2575` | Peer MLLP port |
| `UseTls` | `false` | **Required for any non-loopback host.** A cleartext peer off the loopback is a startup problem |
| `AllowUntrustedCertificate` | `false` | Accept an unvalidated peer certificate. Lab only: with this on, TLS is obfuscation |
| `SendingApplication` / `SendingFacility` | `DANPHE_RIG` / `DANPHE` | MSH-3 / MSH-4 |
| `ReceivingApplication` / `ReceivingFacility` | — | **Required.** MSH-5 / MSH-6. A message addressed to nobody is refused by well-behaved interfaces, and the failure then looks like a network fault |
| `VersionId` | `2.5.1` | MSH-12 |
| `PollSeconds` | 15 | How often the outbox is polled (minimum 5) |
| `MaxBatch` | 20 | Rows per poll (1 – 100) |
| `ConnectTimeoutSeconds` | 10 | TCP connect timeout (1 – 120) |
| `AckTimeoutSeconds` | 15 | How long to wait for the acknowledgement (1 – 300) |
| `MaxAckBytes` | 64 KiB | Largest accepted acknowledgement |
| `MaxAttempts` | 10 | Attempts before a row is dead-lettered (1 – 50). Counted on the row, so it survives a restart |

The EMR side is gated by `Radiology.Integration.ResultDelivery` and exposes four endpoints the gateway
uses: `POST /outbox` (enqueue), `GET /outbox?take=`, `POST /outbox/{id}/outcome` and
`POST /outbox/{id}/requeue`.

**What counts as delivered.** Only `AA` for the control id that was sent. Not a successful connection,
not a written frame, not `AE`, and not an acknowledgement that echoes a different control id. The control
id is the outbox row's idempotency key, sanitised once and used for both the header and the check, so a
retry is recognisably the same message rather than a new result.

### 3.11 Inbound external results (Radiology.Integration.ReportIntake)

Phase 4b's storage half. An external result is recorded as a **revision** in RAD_INT_InboundReport,
gated by its own flag, and exposed as POST api/Integration/Radiology/reports.

| Field | Meaning |
|---|---|
| AccessionNumber | The order it answers, RAD-{id}; anything that does not name a real requisition is refused |
| ReportStatus | F, P or C as the sender asserted it. Never inferred, never defaulted to F |
| ReportText | The body, plain text. Attachments are out of scope until a storage decision exists |
| SourceControlId | The ORU's MSH-10. Uniquely indexed, which is what makes a retry idempotent and a correction a new revision |

**Why revisions live in a new table.** RAD_PatientImagingReport has ImagingRequisitionId as both its
key and a foreign key to the requisition, so it holds exactly one report per order. A corrected result
must not overwrite a signed one, and altering a legacy table is outside the add-only scope, so revisions
are stored separately and the legacy row remains the current view.

**Where the listener fits.** `Gateway:Hl7:IntakeOru` (default **false**) is what turns the refusal into a
recording. With it off, an `ORU^R01` is answered `AE` and nothing is stored; with it on, the gateway parses
the message with `Hl7OruParser` and posts the DTO to this endpoint before acknowledging, so persistence
still precedes the `AA`. The three outcomes are distinct on purpose: unreadable message → `AR`; content the
EMR refuses (unknown order, empty body) → `AR` with the reason in MSA-3; flag off, EMR down or timeout →
`AE`, so the sender keeps it.

Verified 2026-12-21 with `hl7snd` against this endpoint through a stand-in: an `ORU^R01` carrying
`OBR-3 ACC-9` and `OBX-5 No acute abnormality` returned `MSA|AA|PROBE-ORU-1`, and the endpoint received
`{"AccessionNumber":"ACC-9","ReportStatus":"P","ReportText":"No acute abnormality","SignedOn":"2026-12-21T12:00:00Z","SourceControlId":"PROBE-ORU-1",...}`
— status defaulted to `P` because the message asserted none, and `SignedOn` fell back to MSH-7.

### 3.12 Parked refusals and the operator surface (`Radiology.Integration.DeadLetter`)

A NAK an operator can only read about is half an answer. When this flag is on, a refused message is written
to `<Hl7:StorageDirectory>\deadletter\<sha256>.hl7` and a row is recorded in `RAD_INT_DeadLetter` — the table
that until now had no writer.

**Enable the master flag too.** Every dead-letter call passes through `EnsureEnabled`, which checks
`Radiology.Integration.Enabled` as well as `Radiology.Integration.DeadLetter`. With the master flag off,
parking writes the file but not the row, and because parking is best effort the only symptom is a warning —
the queue then looks empty while the disk slowly fills. Proven the hard way on 2026-12-21.

**Content addressing is the point.** The file is named by the SHA-256 of the message, so a sender that
retries a message this gateway keeps refusing resolves to the same file and the same row. Without it, the
queue an operator opens at 2 a.m. would be thirty identical lines.

**What is parked.** Refusals: unparseable messages, an ORU the parser cannot read, content the EMR rejects
(`400`), and a message type with no handler. **Not** transient failures — an `AE` caused by an unreachable
EMR is a path problem, and parking those would fill the queue with messages that will simply succeed later.

| Endpoint | Purpose |
|---|---|
| `GET /admin/hl7` | Unreplayed parked messages, loopback only |
| `POST /admin/hl7/replay` | `{ "deadLetterIds": [1,2], "replayedBy": "<name>" }` — replays each through the same EMR endpoints the live path uses, then marks it |

A replay that fails stays parked on purpose: the row is the work list, and quietly clearing it would hide
the failure. The operator's name is required on the mark, because replaying a clinical message by hand is
an auditable act.

Parking is best effort and deliberately cannot change the acknowledgement: the sender is owed its NAK
regardless of whether the copy was filed, and the file lands before the row so a dead EMR still leaves the
message recoverable by hand.

**The projection.** The result is written into RAD_PatientImagingReport in the same transaction as the
revision, so the two cannot disagree. Three rules, taken from the legacy creation path in
`RadiologyController`:

| Case | Action |
|---|---|
| No row for the requisition | Insert, copying the requisition's item, type and prescriber fields, with `OrderStatus = 'pending'` |
| Row exists and is not `final` | Replace `ReportText`, set `ModifiedOn` / `ModifiedBy` |
| Row exists and is `final` | **Nothing.** A signed report is a clinical record; the revision is kept for amendment |

The row is always created `pending` even when the sender asserted `F`, because Q2 makes the EMR the owner
of report status: an external system may propose a conclusion but not sign it. What it claimed is kept
verbatim on the revision row.

Apply RAD_INT_006_inbound_report.sql (table and indexes) and RAD_INT_007_seed_report_intake_flag.sql
(the flag, seeded off).

**Retry schedule.** The EMR owns it: attempts 1, 2, 4, 8, 16, 32 then every 60 minutes, stored in
`NextAttemptOn`. It is capped at an hour rather than the plan's 24 because a result a day late has no
clinical value — parking it as `DEAD_LETTER`, where an operator sees it, is more honest than retrying
quietly until it is irrelevant.

**Lab run, with the third-party receiver:**

```powershell
$env:Gateway__Hl7Outbound__Enabled='true'
$env:Gateway__Hl7Outbound__Host='127.0.0.1'
$env:Gateway__Hl7Outbound__Port='2576'
$env:Gateway__Hl7Outbound__ReceivingApplication='RIS'
$env:Gateway__Hl7Outbound__ReceivingFacility='RISFAC'
# then, from the dcm4che toolkit:
hl7rcv -b 127.0.0.1:2576 --directory .\oru-inbox
```

`hl7rcv` writes each message under its message type and names the file after MSH-10. That is how the
control-id rules in this section were found: a `:` in the id made a real receiver answer `AR` because it
could not create the file, and the sanitised id is what the peer echoes back in MSA-2.
### 3.13 Modality worklist (`Gateway:Mwl` + `Radiology.Integration.Worklist`)

A scanner asks what it is scheduled to perform; the answer comes from the EMR's own requisitions. Two
switches, because the read and the listener are separate decisions: the EMR flag decides whether a
schedule may be published at all, the gateway section decides whether a port is open.

| Key | Default | Meaning |
|---|---|---|
| `Gateway:Mwl:Enabled` | `false` | Starts the worklist listener at all |
| `AeTitle` | `DANPHE_MWL` | AE title answered, max 16 characters |
| `Port` | `4242` | **Must differ from `Gateway:Dicom:Port`** when both listeners run — two fo-dicom servers cannot share a port, and the collision surfaces as a startup failure that reads like a network fault |
| `AllowedCallingAeTitles` | `[]` | **Empty means any caller.** The DICOM listener's convention is the opposite: there, an empty list is lab mode too, but a worklist names patients who have not been imaged yet, so production must list the modalities |
| `ScheduledStationAeTitle` | *(empty)* | Station title told to the modality. Empty means the caller's own AE, which is what a single-room scanner expects and what makes its station filter match |
| `ScheduledStationName` | `DANPHE` | Human label for the room, informational |
| `LookBackDays` / `LookAheadDays` | `0` / `7` | Window used when a query carries no scheduled date (each 0..31) |
| `MaxResults` | `200` | Items per C-FIND (1..500); also the EMR page size |
| `ModalityOverrides` | `{}` | Per-site mapping from the EMR imaging-type name to a modality code, for master data the default rule reads wrongly. A bad value is a startup problem, not a runtime one |

The EMR side is gated by `Radiology.Integration.Worklist` and exposed as
`GET api/Integration/Radiology/worklist?modality=&from=&to=&accession=&patientId=&take=` with
`yyyy-MM-dd` dates. Its own bounds: a 31-day window, a 2,000-row read and a 500-item return. A wider
window is a `400` that says so, not a slow query.

**Modality is derived, not stored.** `RAD_MST_ImagingType.ProcedureCoding` is empty in the shipped
database and requisitions keep the type as free text (`X-ray`, `USG`, `CT-Sacan`), so
`RadiologyModalityMap` maps names to codes: `MG`, `PT`, `BMD`, `RF`, `XA`, `US`, `CT`, `MR`, `NM`, `IO`
and radiography to `CR`, falling back to the item's procedure code. An order that maps to nothing is
**excluded and counted** in `UnmappedModalityCount` / `danphe_rig_mwl_unmapped_skipped_total` — an order
missing from a worklist with no counter is an omission nobody can fix.

**The rule the listener enforces.** Three outcomes, kept apart on purpose:

| Situation | C-FIND answer |
|---|---|
| Items matched | one `Pending` response per item, then success |
| Nothing booked in the window | success with no responses |
| EMR unreachable, flag off, timeout | `ProcessingFailure` — never an empty success |

An empty success tells the technologist the day is clear, so it is reserved for the case where it is
true. `/health` reflects the same distinction: `queries` rising with `itemsReturned` at zero is an empty
schedule; `failures` rising is a gateway that could not ask.

Working lab configuration:

```powershell
# EMR side: publish the schedule (default off)
# UPDATE dbo.CORE_CFG_Parameters SET ParameterValue='1'
#  WHERE ParameterGroupName='Radiology' AND ParameterName IN
#        ('Radiology.Integration.Enabled','Radiology.Integration.Worklist');

# Gateway side
$env:Gateway__Mwl__Enabled='true'
$env:Gateway__Mwl__Port='4242'
$env:Gateway__Mwl__LookAheadDays='7'

# Query it with a real client (dcm4che), date keys in a file because -m is unreliable from PowerShell
findscu -c DANPHE_MWL@127.0.0.1:4242 -b CT_ROOM1 -M MWL findscu-mwl-query.xml
```

Verified 2026-12-21 end to end against a hosted EMR: `status=ff00H` with `(0008,0050) RAD-00000003`,
`(0008,0060) CT`, `(0010,0020) 2505000001`, `(0032,1060) CT SCAN`, `(0040,0002) 20250507`,
`(0040,0003) 120140`, then final `status=0H`; `/health` `queries=2, itemsReturned=1, failures=0`.

Two limits worth knowing before a site switches this on: the listener has **no TLS and no bind-address
restriction** yet — fo-dicom binds every interface — so the caller allowlist (which is empty by default,
meaning any caller) plus a network rule are its entire access control, and an off-host deployment must
not be attempted before both exist. `C-CANCEL` is not handled explicitly because fo-dicom 5.1's C-FIND
provider interface takes no cancellation token: a cancelling scanner closes the association and the
enumeration stops with it.

### 3.14 The Phase 3 browser surfaces (`radiology/viewer`, `radiology/studies`)

Two server-rendered pages, both additive: no legacy radiology route, view or controller is modified, and
`Dicom.dicomViewerUrl` keeps pointing at the legacy viewer.

| Route | Purpose | Flag that gates it |
|---|---|---|
| `GET /radiology/viewer?study={uid}` | Opens exactly one study through the gateway's DICOMweb proxy | `Radiology.Integration.ViewerToken` |
| `GET /radiology/studies` | Finds studies by patient, accession, modality or date | `Radiology.Integration.StudyIndexRead` |

| Setting | Default | Meaning |
|---|---|---|
| `RadiologyViewer:GatewayUrl` | `http://127.0.0.1:8081` | Where the page sends its DICOMweb reads. Must be the gateway's base URL, **not** the archive: the gateway is what validates the viewer token |
| `IntegrationTokenConfig:SigningKey` | *(empty)* | The same key the gateway verifies viewer tokens with. A short or missing key refuses the token rather than skipping the signature |
| `IntegrationTokenConfig:ViewerTokenLifetimeMinutes` | `10` | Requested lifetime per grant; the codec clamps it to 1..60, so this is a preference, not a boundary |
| `Gateway:Viewer:AllowedOrigins` | `[]` | Origins allowed to call the proxy from a browser. **Empty means same origin only.** The EMR page is served from the EMR origin and fetches the gateway origin, so unless both sit behind one host this must name the EMR (`http://127.0.0.1:5099` in the lab). Entries are `scheme://host[:port]` with no path, no query, at most 10 |

| `RadiologyViewer:LegacyViewerUrlTemplate` | *(empty)* | The hospital's legacy-viewer URL shape, with `{studyInstanceUid}` and/or `{accession}`. Empty means the legacy rows stay labelled and get no link. `http(s)` only; a template with no placeholder, or one left unfilled, is refused rather than guessed |

**The image route.** The page shows an image through `…/instances/{instance}/rendered` on the gateway, which
returns one `image/png`/`image/jpeg`. That endpoint is a **dcm4chee extension**, not WADO-RS proper — the
standard alternative is `frames/{n}`, which returns multipart DICOM that a browser cannot display without a
JS decoder. Both routes are proxied; only `rendered` is what this page consumes. The token travels in an
`Authorization` header and the response becomes a blob URL, because an `<img src>` cannot carry a header and
a token in a query string would be written into browser history and server logs.

**Why `AllowedOrigins` exists.** It was added after the first browser read of a study: the gateway answered
`200` with DICOM JSON to the same URL from a terminal, and the page showed `Failed to fetch`, because a
cross-origin `fetch` with an `Authorization` header needs a preflight and the gateway sent no CORS headers.
The policy is scoped to the proxy's own path base, so the outbound-queue admin routes do not start
answering preflights; the fix is a setting, not a wildcard.

The study list applies its own bounds: exact filters (no `LIKE`, no prefix matching), a **half-open**
date window compared against the study date the modality sent — `StudyDate`, not `StudyDateUtc`, so a
study does not move to another day — newest first, 50 rows by default and 200 at most. When more studies
match than fit, the page says so in a banner; it never presents a capped page as the whole answer.

**Coexistence is decided per row, from the index, not from hope.** Only a row that is `StorageBackend =
PACS` **and** `IsAvailable` links into the modern viewer. A `LEGACY_DB` row is labelled *legacy — opens in
the old viewer* and gets no link, because the DICOMweb route cannot read a legacy blob and a link to a
`502` is worse than an honest label. A row received but not yet archived says *waiting for the archive*
and starts linking as soon as the forwarder flips `IsAvailable`.

**Deployment note — views must exist beside the binary.** This application sets
`MvcRazorCompileOnPublish=false`, so `.cshtml` files are compiled at run time and must be in a `Views`
directory next to the output. The project previously copied them only into the publish directory, which
is why a Debug build served `500 — The view 'Login' was not found` on `/` and `/Account/Login`. The
`Views\**\*` item now sets `CopyToOutputDirectory` as well as `CopyToPublishDirectory`. A publish folder
was never affected; `dotnet run` was.

### 3.15 Running the lab locally

```powershell
pwsh -File Code\Utilities\RigLab\Start-RigLab.ps1          # start whatever is not already up
pwsh -File Code\Utilities\RigLab\Start-RigLab.ps1 -Force   # restart all three
```

Three processes: the stand-in DICOMweb archive (`:8099`), the gateway with the viewer proxy (`:8081`), and
the EMR (`:5099`). The script reads `IntegrationTokenConfig` and `RadiologyViewer:GatewayUrl` from the EMR's
**untracked** `appsettings.Development.json` and passes them to the gateway, so the signing key, issuer and
audience cannot drift between the two sides — a mismatch there presents as a viewer failure, not as a
configuration problem. It waits for `/health` and `/Account/Login` before printing `READY`, and writes each
process's console output to `%TEMP%\rig-lab\`.

`appsettings.Development.json` is not in the repository on purpose: it holds a lab signing key (at least 32
characters, or the codec refuses to mint). A deployed site sets the same keys in its service configuration
instead, and leaves `Gateway:Viewer:AllowedOrigins` empty when the gateway sits behind the same host as the
EMR.

One behaviour worth knowing when opening a deep link such as `/radiology/studies` while signed out: the
session gate now sends you to `/Account/Login?returnUrl=…`, and a successful sign-in returns you to that
page. Before that change, the destination was dropped and every deep link ended on the SPA shell, which is
blank in a checkout with no Angular build.
