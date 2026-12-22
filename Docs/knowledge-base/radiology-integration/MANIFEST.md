# Manifest

Snapshot state: branch `master`, documents as of the study-list slice (`00-handoff.md` §8.15) and the browser-read record that followed it (§8.16). A commit hash is deliberately not recorded here: it would be wrong the moment this file is committed. 16 documents, one flat directory, no binaries, no generated files.

## Inventory

`type` is either **authored** (written for this pack) or **snapshot** (byte-identical copy of a
repository file, so the copy hash equals the source hash).

| File | Type | Source in repository | Bytes | SHA-256 (first 12) |
|---|---|---|---|---|
| `00-handoff.md` | authored | — | 87,567 | — |
| `01-project-requirements.md` | authored | — | 5,860 | — |
| `02-implementation-plan.md` | snapshot | `Docs/Radiology-Integration-Implementation-Plan.md` | 55,453 | `BBBEDCB67B83` |
| `03-repository-and-stack-context.md` | authored | — | 9,486 | — |
| `04-development-conventions.md` | snapshot | `.agents/skills/danphe-emr-dotnet-stack/SKILL.md` | 8,557 | `1FF180EAA6B6` |
| `05-interoperability-guide.md` | snapshot | `.agents/skills/danphe-radiology-interop/SKILL.md` | 12,449 | `6CE20A38C830` |
| `06-dicom-gateway-rules.md` | snapshot | `.agents/skills/danphe-radiology-interop/references/dicom-gateway.md` | 7,991 | `375E181E935A` |
| `07-hl7-v2-messages.md` | snapshot | `.agents/skills/danphe-radiology-interop/references/hl7v2-messages.md` | 7,685 | `E2CD22905060` |
| `08-data-mappings-and-schema.md` | snapshot | `.agents/skills/danphe-radiology-interop/references/data-mappings.md` | 7,764 | `A0DD33D972D1` |
| `09-security-and-audit.md` | snapshot | `.agents/skills/danphe-radiology-interop/references/security-audit.md` | 6,818 | `B2EC9D10F2BF` |
| `10-testing-and-operations.md` | snapshot | `.agents/skills/danphe-radiology-interop/references/testing-and-ops.md` | 6,706 | `4B1C93963E8D` |
| `11-configuration-guide.md` | authored | — | 39,904 | — |
| `12-decision-log.md` | authored | — | 20,293 | — |
| `13-glossary.md` | authored | — | 6,533 | — |
| `README.md` | authored | — | 6,327 | — |
| `MANIFEST.md` | authored | — | 5,690 | — |

Total: 8 snapshots, 8 authored documents. Every snapshot hash above was confirmed equal to its source
hash at the time of creation.

## Exclusions

| Excluded | Rule / reason |
|---|---|
| `Database/2. EMR-Db/DanpheInternationalDB/Dev_DanpheEMR_INT1.bak` | Patient data; 189.62 MB; ignored by the root `*.bak` rule |
| `…/Dev_DanpheEMR_INT1.zip` | Same content, 30.89 MB; tracked in the repo, deliberately not duplicated here |
| `Code/Websites/DanpheEMR/appsettings.json` | Live connection strings, JWT signing key, third-party keys. Keys are documented by name in `11-configuration-guide.md` |
| `Code/Websites/DanpheEMR/App.config` | Same class of content |
| `LOCAL_DEV_SETUP.md` | Hostnames, local account names, filesystem paths and a licence-remediation procedure; reusable parts summarised in `11-configuration-guide.md`. Moved out of the repository during the cleanup pass and ignored there |
| `bin/`, `obj/`, `packages/`, `node_modules/`, `dist/` | Generated output; `.gitignore` rules `bin`, `obj`, `packages`, `node_modules/` (Angular `dist` is covered by the nested `wwwroot/DanpheApp/.gitignore`) |
| `Logs/`, `*.log` | Generated; `.gitignore` rule `*.log` |
| `Code/Websites/DanpheEMR/DanpheEmrAPI.xml` | Build by-product, untracked |
| Database backup extras, `Print/`, `Flow_diagrams/`, images, PDFs | No retrieval value for this work; large binaries |
| Source code files (`*.cs`, `*.ts`) | The pack describes the system rather than embedding it; the repository is the source. Exception: short illustrative snippets inside the plan |
| Git metadata, PR material, CI secrets, tokens | Not context; risk surface |

## Integrity check

```powershell
# sizes and hashes must match the table above for the eight snapshots
Get-ChildItem Docs\knowledge-base\radiology-integration -File |
  Sort-Object Name |
  ForEach-Object { "{0,-38} {1,7} {2}" -f $_.Name, $_.Length, (Get-FileHash $_.FullName -Algorithm SHA256).Hash.Substring(0,12) }
```

```powershell
# snapshot drift check against live sources (empty output = no drift)
$map = @{
  '02-implementation-plan.md'          = 'Docs\Radiology-Integration-Implementation-Plan.md'
  '04-development-conventions.md'      = '.agents\skills\danphe-emr-dotnet-stack\SKILL.md'
  '05-interoperability-guide.md'       = '.agents\skills\danphe-radiology-interop\SKILL.md'
  '06-dicom-gateway-rules.md'          = '.agents\skills\danphe-radiology-interop\references\dicom-gateway.md'
  '07-hl7-v2-messages.md'              = '.agents\skills\danphe-radiology-interop\references\hl7v2-messages.md'
  '08-data-mappings-and-schema.md'     = '.agents\skills\danphe-radiology-interop\references\data-mappings.md'
  '09-security-and-audit.md'           = '.agents\skills\danphe-radiology-interop\references\security-audit.md'
  '10-testing-and-operations.md'       = '.agents\skills\danphe-radiology-interop\references\testing-and-ops.md'
}
foreach ($k in $map.Keys) {
  $a = (Get-FileHash "Docs\knowledge-base\radiology-integration\$k" -Algorithm SHA256).Hash
  $b = (Get-FileHash $map[$k] -Algorithm SHA256).Hash
  if ($a -ne $b) { "DRIFT: $k" }
}
```

## Maintenance

- Snapshots are refreshed by re-copying from the sources (`README.md` has the commands), never by
  editing them in place.
- Authored documents change when requirements or decisions change; `12-decision-log.md` is the entry
  point for any such change.
- The pack is intended to be uploaded as a whole; partial uploads lose the cross-references.







