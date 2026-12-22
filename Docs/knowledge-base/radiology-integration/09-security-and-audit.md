# Security, privacy and audit

Source of truth: plan §9. This file is the working contract while coding.

## Three callers, three identity models

| Caller | Identity | Mechanism |
|---|---|---|
| Clinician in the SPA | User | Existing JWT + ASP.NET session (`Session.Get<RbacUser>("currentuser")`) |
| RIG → EMR | Service | `IntegrationTokenConfig` client-credentials token + `ServiceIdentityAttribute` |
| Browser → RIG (images) | User, study-scoped | Short-lived viewer token minted by the EMR |

`ExceptionMiddleware` throws `SessionExpiredException` when no session user exists. That is why a
machine caller cannot use an existing action, and why the service identity is additive rather than a
modification of the existing auth flow.

## Service identity (RIG → EMR)

- New `IntegrationTokenConfig` in `MyConfiguration`: issuer, audience, signing key, lifetime.
  **Separate from `JwtTokenConfig`** — the user JWT key must never sign machine tokens.
- RIG obtains a token by client credentials, caches it, refreshes before expiry; it never ships a
  credential to a browser and never logs one.
- EMR validates it in a new `ServiceIdentityAttribute` (an `ActionFilterAttribute`, additive). It
  checks signature, issuer, audience, expiry and a scopes claim, and it does **not** consult the
  session.
- Apply the attribute **only to the new `Controllers/RadiologyIntegration/*` controllers**. Adding
  it to `RadiologyController` or `DicomController` changes existing behaviour and is out of scope.
- Defence in depth: token + IP allowlist (loopback/VLAN) + the existing `RateLimitFilter`
  (`services.AddRateLimit(Configuration)` already registered) + request-size limits.

## Viewer token (browser → RIG)

- `POST /api/RadiologyStudies/{studyUid}/viewer-token` returns a JWT bound to
  `(UserId, StudyInstanceUID, exp≈5 min, jti)`, recorded in `RAD_INT_ViewerToken`.
- RIG validates signature, expiry and study scope. A token for study A requesting study B is `403`.
- **Not single use, and not revocable — corrected 2026-12-23.** This section used to claim RIG
  validated `ConsumedOn`. It never did: the redemption method existed and had no caller, so the
  property was stated in comments and absent from the running system. The method has been deleted.
  A viewer token is a bearer credential for one study, reusable until it expires. Single use was
  abandoned rather than wired for a structural reason: one viewer page load costs four reads with the
  same token (metadata, series, instances, one rendered frame) plus one per image clicked, so a token
  consumed on first presentation would break the page it exists to serve. Revocation is likewise not
  implemented; `RAD_INT_ViewerToken` is an attribution record, not a denylist.
- Consequence: PACS URLs and PACS credentials never reach the client, and every image access is
  attributable to a user.
- Issuance is itself audited. Repeated issuance for the same study in a short window is a signal,
  not an error.

## Transport

- TLS 1.2+ everywhere: HTTPS for APIs, DICOM TLS (PS3.15) for modalities/PACS, MLLP over TLS for
  HL7.
- Certificates live in the Windows certificate store and are referenced by thumbprint. Never copy a
  certificate or key into JSON configuration.
- Per-endpoint certificate choice is configuration in `RAD_INT_Endpoint` + the RIG `appsettings.json`.

## Secrets

- PACS/RIS credentials go into the existing `CORE_CFG_Parameters` `Radiology` group (house pattern,
  mapped per DbContext as `AdminParametersModel`/`CfgParameterModel`/`ParameterModel`) or a
  DPAPI-protected setting in the RIG. Not `appsettings.json` in the repo.
- Pre-existing findings (a committed JWT key, a Seq API key) are security debt for a separate,
  approved change. Do not fold that fix into a radiology phase — it changes deployment configuration.

## Privacy rules

- **Minimum necessary.** QIDO responses carry only the attributes the viewer renders. No
  `PatientAddress`, no free-text comments, no referring clinician contact details.
- **Log redaction.** A Serilog destructuring policy drops `PatientName`, `PatientID`,
  `AccessionNumber` beyond a hashed correlation token. Log the hash, never the value.
- **Payload storage.** HL7 payloads contain full demographics. `RAD_INT_MessageLog.PayloadRef`
  points to an encrypted/ACL-restricted store; the row itself holds metadata, not the message body.
- **Break-glass.** Viewing outside the user's department requires a reason and writes an elevated
  audit event; the reason is mandatory, not free text with "n/a".
- **Retention.** Index rows follow the medical-record retention rule. The message log is pruned on a
  schedule (default 90 days) keeping only audit-relevant fields long-term.
- **De-identification** (PS3.15 Annex E, Basic Profile) applies only to teaching/research export and
  is a separate, explicitly requested flow. Never de-identify in the ingest path.

## Audit destinations

| Event | Where it goes |
|---|---|
| Order created/changed, report drafted/signed/amended, study linked/unlinked | `DanpheAudit` via a `DbContext` deriving `AuditDbContext` + `AddAuditCustomField("ChangedByUserId", currentUser.EmployeeId)` |
| Study viewed, images exported, viewer token issued | `RAD_INT_WorkflowEvent` + ATNA-style audit record (RFC 3881: event, source, participant, object) |
| Interface message received/sent/failed | `RAD_INT_MessageLog` (operational) plus an audit event when it changes an order or report |
| Permission/policy changes | Existing RBAC audit |

**Verified finding:** `RadiologyDbContext` and `DicomDbContext` derive from plain `DbContext`, so
nothing in radiology is audited today. The new `RadiologyIntegrationDbContext` must derive
`AuditDbContext`. Do not retrofit the legacy contexts.

## RBAC policies to add

Rows in `RBAC_Policies` (entity `RbacPolicy`, `Code/Components/DanpheEMR.Security/RbacDbContext.cs`):

| Policy | Grants |
|---|---|
| `radiology-order` | Create/modify requisitions |
| `radiology-report` | Draft, sign, amend reports |
| `radiology-view` | Read studies and images |
| `radiology-admin` | Manage templates, film types, report masters |
| `radiology-integration-admin` | Endpoints, replay dead letters, reconciliation runs |

Applied with `[AuthorizationFilter("policy")]` on the new controllers only.
`AuthorizationFilter` (`Filters/AuthorizationFilter.cs`) validates the JWT, resolves roles through
`RBAC.GetUserAllRoles`, bypasses for sysadmin, maps policy → roles via `RolePolicyService` and throws
`ForbiddenException` otherwise. It currently has no live usage in the codebase, so adding it to new
controllers is safe and additive; adding it to legacy ones is a behaviour change for another ticket.

## Threats worth designing against explicitly

| Threat | Control |
|---|---|
| Unauthenticated bulk export of a patient's studies | Study-scoped 5-minute token, per-user rate limit, export audit |
| Credential theft from config | Certificate store + DPAPI/parameter group, no secrets in repo |
| Malicious modality sending studies for a wrong patient | Identity resolution, unmatched queue, no name/DOB fuzzy match |
| Log-based PHI leak during incident response | Redaction policy enforced in code, asserted by tests |
| Replay of an outbound ORM | Unique `IdempotencyKey` in `RAD_INT_Outbox`, dedupe at the receiver |
| Stale token replayed after a role change | Short token lifetime (5 min default, 60 min ceiling) is the only control today. Single use was never enforced and revocation does not exist — see the correction in the viewer-token section. Residual risk: anyone holding a live token reads that one study until it expires |
| PACS reachable from the browser | Viewer network only, RIG proxy, no PACS host in client config |
