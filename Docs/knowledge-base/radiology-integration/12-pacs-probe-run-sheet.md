# PACS probe — run sheet

Phase 2 is built and unsigned. Five facts stand between it and a real deployment, and all five belong to the
hospital rather than to this repository:

| # | Fact | Who can supply it |
|---|---|---|
| 1 | Archive host and port | PACS administrator |
| 2 | Called AE title (the archive) and the calling AE title they will allow (ours) | PACS administrator |
| 3 | TLS profile: plain, TLS on the same port, or a separate TLS port | PACS administrator / network |
| 4 | Firewall: our gateway host → that host and port | Network team |
| 5 | One real modality study, to prove the path end to end | Radiologist / modality lead |

`--probe-pacs` retires **1, 2, 3 and most of 4** in a single command. It does not retire 5, and it does not
answer the DICOMweb URL the viewer needs — that is a separate base URL (`…/dcm4chee-arc/aets/{AET}/rs` or
equivalent) and it is fact 6, usually on the same sheet.

**The probe writes nothing.** It opens an association, proposes a matrix of SOP classes × transfer syntaxes,
records which pairs the archive accepts, and exits before the host is built — no listener starts, no queue is
touched, no object is stored. It is safe to run during clinical hours, and it should be run against the
production archive rather than a test one, because the AE-title allowlist and TLS profile are the things most
likely to differ.

## Running it

Configuration comes from the environment, so no file is edited and nothing secret is committed. On PowerShell:

```powershell
$env:Gateway__Pacs__Host           = 'pacs.hospital.local'   # fact 1
$env:Gateway__Pacs__Port           = '11112'                 # fact 1
$env:Gateway__Pacs__CalledAeTitle  = 'PACS_AE'               # fact 2 — theirs
$env:Gateway__Pacs__CallingAeTitle = 'DANPHE_RIG'            # fact 2 — ours, must be on their allowlist
$env:Gateway__Pacs__UseTls         = 'true'                  # fact 3 — 'false' if plain
$env:Gateway__Pacs__AssociationTimeoutMs = '10000'

dotnet run --project Code/RadiologyGateway/src/Danphe.RadiologyGateway -- --probe-pacs
```

The command exits **0 when every SOP class the integration needs was accepted**, and non-zero otherwise, so it
can be dropped into a change record as a pass/fail.

The JSON report lands in `Logs\pacs-probe\` **beside the built binary**, not in the working directory you ran it
from — and the command now prints its absolute path, because "written under Logs/pacs-probe" is not enough to
find it. The report carries the negotiation matrix plus the association failure, when there was one.

## Reading the three outcomes

**1. The association is refused.** The archive is unreachable, the called AE title is wrong, or TLS does not
match. The console says so by name, and then says what to check:

```
No presentation contexts were negotiated.
Association refused: Connection failed: No connection could be made because the target machine actively refused it.
  Nothing was learned about SOP classes - the archive never accepted the association. Check the called AE title,
  that the port speaks DICOM, and whether it expects TLS (Gateway:Pacs:UseTls).
1 failed check(s). Report: C:\...\Logs\pacs-probe\pacs-probe-20261222T233703Z.json
```

This is the most common first result and it is almost always fact 2 or 3 — a wrong called AE, or TLS on a port
that speaks plain DICOM. Nothing about SOP classes has been learned yet.

**2. The association is accepted but contexts are refused.** Network and AE titles are correct, and the archive
told us which storage classes and transfer syntaxes it will take. This is a real answer even when it is a
disappointing one: a PACS that refuses `Explicit VR Little Endian` for CT storage will refuse the forwarder, and
that is far better learned here than during go-live.

**3. Everything the integration needs is accepted.** Facts 1–3 are settled and can be written into the decision
record. What remains is fact 5 — one real study through `C-STORE`, then read back through the viewer.

## What to send back

- The console output, including the exit code.
- The file under `Logs/pacs-probe`, which carries the full matrix rather than the summary.
- For fact 6: the DICOMweb base URL, and whether it is the same host and port as DIMSE or a different one.

With those, the Phase 2 signature stops waiting on discovery and waits only on the people who sign.

## Verified locally

The command shape was exercised against a real DIMSE peer (`dcm4che` 5.35.2 `storescp`) before this sheet was
written, so the first thing the hospital sees is not a command nobody has run. Results are recorded in
`00-handoff.md` §8.21.
