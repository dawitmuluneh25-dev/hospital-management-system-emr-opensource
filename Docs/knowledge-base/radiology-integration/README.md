# Danphe EMR — Radiology Interoperability Knowledge Pack

Self-contained context for the project *"add a modern, integrated radiology workflow to the existing
Danphe EMR / HIMS"*. Everything needed to understand, review and execute the work is in this
directory; nothing here requires the repository to be readable first.

Upload target: **Accio Work knowledge base**, project *Radiology Integration*. Upload the whole
folder as-is — the files are flat on purpose so retrieval does not have to resolve relative paths.

## Contents

| File | Type | What it answers |
|---|---|---|
| `00-handoff.md` | authored | **Start here.** Self-contained hand-off for a joining developer agent: state, confirmed context, decisions, scaffolding, prerequisites, backlog, risks, next steps |
| `01-project-requirements.md` | authored | Why the project exists, the five goals, the hard constraint, what is out of scope, non-functional targets |
| `02-implementation-plan.md` | snapshot | The full architecture assessment and 18-section implementation plan (source of truth for design) |
| `03-repository-and-stack-context.md` | authored | What the existing system is: layers, stack pins, auth model, audit gap, integration patterns, verified absences, build gates |
| `04-development-conventions.md` | snapshot | How to write code here: C# 7.3 / net461, EF6, ASP.NET Core 2.x MVC, Angular 7 rules, build and verify gates |
| `05-interoperability-guide.md` | snapshot | Boundaries, phase gates, interface rules and anti-patterns for the PACS/RIS work |
| `06-dicom-gateway-rules.md` | snapshot | DIMSE and DICOMweb conformance: C-STORE, MWL, QIDO/WADO/STOW, forwarding, failure modes |
| `07-hl7-v2-messages.md` | snapshot | MLLP framing, ACK/NAK, ADT^A08/A40, ORM^O01, ORU^R01, MDM^T02, encoding, Z-segments |
| `08-data-mappings-and-schema.md` | snapshot | EMR ↔ DICOM ↔ HL7 ↔ FHIR field mapping, identity and accession rules, `RAD_INT_*` tables, DDL convention |
| `09-security-and-audit.md` | snapshot | Service identity, viewer tokens, TLS, PHI redaction, RBAC policies, ATNA audit, retention |
| `10-testing-and-operations.md` | snapshot | Test harness, reliability contract, observability, deployment, rollback, verification honesty |
| `11-configuration-guide.md` | authored | Configuration surface, environment variables, ports, certificates, feature flags, local bootstrap |
| `12-decision-log.md` | authored | Decisions already taken (with rationale) and the eight still open, with owners |
| `13-glossary.md` | authored | DICOM / HL7 / IHE / FHIR terms as used in this project |
| `MANIFEST.md` | authored | File inventory, byte sizes, SHA-256 of every snapshot, and what was deliberately excluded |

Read `01` then `02` for the whole picture. Read `03` + `04` before touching code. Use `06`–`10` as
reference during implementation.

## Provenance

Two kinds of file, marked in the table above:

- **authored** — written for this pack, no counterpart elsewhere.
- **snapshot** — a byte-identical copy of a file that lives in the repository. `MANIFEST.md` records
  the source path and the SHA-256 prefix of each, so drift is detectable. The repository copies
  remain canonical; if they change, re-copy rather than editing the pack.

Paths mentioned *inside* snapshot files (for example `Docs/Radiology-Integration-Implementation-Plan.md`
or `.agents/skills/…`) refer to locations in the repository, not to files in this directory. The
mapping is in `MANIFEST.md`.

## Deliberately excluded

| Excluded | Why |
|---|---|
| `Database/2. EMR-Db/…/Dev_DanpheEMR_INT1.bak` (189.62 MB) and its `.zip` | Vendor database backup: patient data, far too large, and now covered by the repo's `*.bak` rule |
| `Code/Websites/DanpheEMR/appsettings.json` | Contains live connection strings, a JWT signing key and third-party API keys. Only key *names* appear in `11-configuration-guide.md` |
| `LOCAL_DEV_SETUP.md` | Machine-specific setup report: hostnames, local account names, filesystem paths, and a software-licence remediation procedure. Moved out of the repository during the cleanup pass and now ignored there; its reusable parts (build/run commands, toolchain quirks) are summarised in `11-configuration-guide.md` without any of that |
| `bin/`, `obj/`, `packages/`, `node_modules/`, `dist/`, `Logs/` | Generated output; ignored by `.gitignore` (`bin`, `obj`, `packages`, `node_modules/`) |
| `DanpheEmrAPI.xml` | Build by-product (XML documentation emit), untracked |
| `Print/`, `Flow_diagrams/`, images, PDFs, vendor manuals | Not needed to execute the integration work; large binaries with no retrieval value here |
| Git/PR/credential material | No tokens, no remote-with-credentials URLs, no CI secrets |

## Refresh procedure

Snapshots were taken at the state recorded in `MANIFEST.md`.

```powershell
# from the repository root; re-copy the eight snapshots, then regenerate MANIFEST.md
Copy-Item Docs\Radiology-Integration-Implementation-Plan.md Docs\knowledge-base\radiology-integration\02-implementation-plan.md -Force
Copy-Item .agents\skills\danphe-emr-dotnet-stack\SKILL.md   Docs\knowledge-base\radiology-integration\04-development-conventions.md -Force
Copy-Item .agents\skills\danphe-radiology-interop\SKILL.md  Docs\knowledge-base\radiology-integration\05-interoperability-guide.md -Force
$ref = ".agents\skills\danphe-radiology-interop\references"
Copy-Item "$ref\dicom-gateway.md"     Docs\knowledge-base\radiology-integration\06-dicom-gateway-rules.md -Force
Copy-Item "$ref\hl7v2-messages.md"     Docs\knowledge-base\radiology-integration\07-hl7-v2-messages.md -Force
Copy-Item "$ref\data-mappings.md"     Docs\knowledge-base\radiology-integration\08-data-mappings-and-schema.md -Force
Copy-Item "$ref\security-audit.md"    Docs\knowledge-base\radiology-integration\09-security-and-audit.md -Force
Copy-Item "$ref\testing-and-ops.md"   Docs\knowledge-base\radiology-integration\10-testing-and-operations.md -Force
```

Verify no snapshot drifted:

```powershell
Get-ChildItem Docs\knowledge-base\radiology-integration -File | ForEach-Object {
  "{0,-34} {1,7} {2}" -f $_.Name, $_.Length, (Get-FileHash $_.FullName -Algorithm SHA256).Hash.Substring(0,12)
}
```

The same values must appear in `MANIFEST.md` for the eight snapshots; the authored files are expected
to change when decisions change.
