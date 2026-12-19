# Radiology Integration — signing meeting pack

**Track 1, task 2.** Everything needed to book and run the 45-minute decision meeting, and to leave it
with signatures instead of a promise of signatures. Companion to
`Radiology-Integration-Phase-0-Readiness.md` §3 (the decisions) and §4 (the AE-title matrix).

Why this is human-only work: no amount of code closes D1, D3 or D6. They are organisational facts —
whether a RIS is coming, which viewer survives, and whether `PatientCode` can be trusted — and only
named people can assert them. Lead time, not effort, is the constraint.

---

## 0. Read this before booking a slot

**The meeting cannot succeed on the day it is booked.** Three of the eight decisions need an input that
does not exist yet, and each takes days to arrive:

| Decision | Input it needs | Comes from | If it is missing |
|---|---|---|---|
| D2 | PACS DICOM conformance statement | PACS vendor | 15 minutes spent re-explaining, decision deferred, meeting wasted |
| D1 | "Is a RIS planned within 24 months?" | radiology head / CIO | EMR-vs-RIS ownership cannot be signed; Phase 5 blocks |
| D6 | Written `PatientCode` stability statement | hospital administration | D6 degrades to "unmatched by default" — a staffing decision made by accident |

So the order is: **send the three requests today → wait ~5–10 working days → book the meeting for the
day after the last reply lands.** Booking first and chasing after is how these meetings become
recurring.

---

## 1. Send these three requests today

Each is short on purpose. Long requests get forwarded instead of answered.

### Request A — PACS conformance statement (blocks D2, all of Phase 2)

> **To:** the PACS vendor account manager (cc: IT infrastructure)
> **Subject:** DICOM Conformance Statement request — integration with Danphe EMR
>
> We are integrating our EMR with your PACS through an integration gateway. Please provide the current
> DICOM Conformance Statement for the exact product and version we are licensed for. We specifically
> need to confirm:
>
> 1. Supported SOP Classes for Storage (all modalities we send: CT, MR, US, CR/DR).
> 2. Supported transfer syntaxes, and whether compressed syntaxes are accepted on C-STORE.
> 3. DIMSE roles: is Storage SCP supported; is Query/Retrieve SCU/SCP supported for C-FIND/C-MOVE/C-GET.
> 4. Whether DICOMweb (STOW-RS, WADO-RS, QIDO-RS) is available on our licence, and its base URL.
> 5. AE title(s), hostname/IP, port, and TLS requirements for each service.
> 6. Maximum simultaneous associations and any per-calling-AE restrictions.
> 7. Whether the deployment is on-premise or hosted, and any bandwidth or egress policy.
>
> A date by which we can expect this would help us schedule the integration sign-off.

### Request B — RIS in the next 24 months (blocks D1)

> **To:** radiology head (cc: CIO)
> **Subject:** One-line confirmation needed: is a RIS planned within 24 months?
>
> Our integration design has to fix who owns the order and therefore who generates the accession.
> Today the EMR owns it (`RAD-{ImagingRequisitionId:D8}`) and nothing accepts an external order.
>
> Please confirm one of: **(a)** no RIS within 24 months, EMR stays order owner; **(b)** a RIS is
> planned, with an approximate date and product; **(c)** undecided.

### Request C — `PatientCode` stability statement (blocks D6, and reconciliation staffing)

> **To:** hospital administration / medical records (cc: radiology head)
> **Subject:** Written confirmation of patient identifier stability for imaging integration
>
> To link imaging studies to the correct patient record we intend to use `PAT_Patient.PatientCode` as
> the identifier. Before we rely on it, we need a short written statement covering the five points in
> §5 below. If any point cannot be affirmed, say so plainly — the design has a safe path for that
> (studies queue as unmatched for manual linkage), but we must know which path we are on before
> go-live, because it determines staffing.

---

## 2. The invite

> **Subject:** Radiology integration — 45-minute decision sign-off (8 decisions, 5 need signatures)
>
> **Duration:** 45 minutes. **Format:** decision meeting, not a briefing — the pre-read carries the
> analysis.
>
> **Purpose:** close Phase 0 by signing D1–D5 and naming owners with dates for D6–D8. Until these are
> signed, the integration cannot be switched on in a clinical area, because two of them (pixel storage,
> gateway runtime) are already implemented as recommended and would have to be re-planned if rejected.
>
> **Pre-read (15 minutes, please read before attending):**
> 1. `Radiology-Integration-Phase-0-Readiness.md` §3 — the eight decisions with recommendation,
>    evidence and the cost of the alternative.
> 2. This pack §5 — what each signature commits us to.
>
> **Please bring:** the PACS conformance statement (IT), the RIS answer (radiology), the `PatientCode`
> statement (administration), and authority to accept or reject the recommendations on the spot.
>
> **Attachments:** the readiness brief, this pack, `12-decision-log.md`.

**Do not** attach the full implementation plan. It is 686 lines and will guarantee nobody reads the
pre-read.

---

## 3. Who must be in the room

| Role | Required for | Must bring | May delegate? |
|---|---|---|---|
| Radiology head (chair) | D1, D3, D4, D6 | RIS answer, viewer preference, sign-off on unmatched-study SOP | No — signs as clinical owner |
| IT infrastructure lead | D1, D4, D5, D2 status | PACS conformance statement, server/host inventory, certificate capability | No — signs as technical owner |
| Hospital administration / medical records | D6 | Written `PatientCode` statement | Yes, with the statement in writing |
| IT security | D8 | Position on exposed legacy endpoints | Yes |
| Compliance | D7 | Any teaching/research export need | Yes, or confirm none by email |
| Integration lead (you) | all | The pack, the log, the matrix | — presents, does not decide |

**Quorum rule, stated in the invite and enforced in the room:** if the radiology head or the IT
infrastructure lead is absent, the meeting is **rescheduled, not run**. Without them D1, D3 and D4
cannot be signed, and a meeting that produces no signature costs more credibility than one that was
never called. Administration may send the D6 statement by email instead of attending.

---

## 4. The 45 minutes

| Min | Item | What happens |
|---|---|---|
| 0–3 | Purpose and outcome | "We leave with D1–D5 signed or explicitly refused, and D6–D8 owned with dates. Nothing else." |
| 3–6 | **D4, D5 confirmed** | Both already implemented as recommended. Ask for acceptance, not discussion. Any objection is recorded as a re-plan request, not debated now. |
| 6–16 | **D1 order ownership** | The real discussion. Two questions: is a RIS coming, and if so does it own the accession? |
| 16–26 | **D3 viewer** | The real discussion. The constraint to state once: the legacy viewer is the only thing that can open existing `DCM_DicomFiles` blobs. |
| 26–36 | **D6 patient identity** | The real discussion. Read the statement aloud; if it does not affirm all five points, the answer is "unmatched by default" and the staffing consequence is stated. |
| 36–42 | **D2 status only** | If the conformance statement is in hand: confirm the floor (DIMSE C-STORE + C-FIND) and note whether DICOMweb is offered. If it is not in hand: record "pending vendor", do not debate. |
| 42–45 | **D7, D8 owners + dates; signatures** | Two names, two dates. Then the chair confirms each decision verbally as it is written into the log. |

Timing rationale: D1, D3 and D6 get ten minutes each because each has a real fork with a real cost.
D4 and D5 get three minutes *combined* because they are confirmations of work already done — if they
consume more, the meeting has been hijacked into re-litigating Phase 1.

---

## 5. Decision cards — what the chair reads aloud

One card per signature. The chair reads the question and the recommendation; the room says yes or no;
the reason for a "no" is written down verbatim.

### D1 — Order ownership · *radiology head + IT*

- **Ask:** "Does the EMR own the order, or does a RIS own it?"
- **Recommendation:** EMR-owned until a RIS is procured.
- **The one fact that decides it:** is a RIS planned within 24 months?
- **Cost of "no":** the RIS becomes accession authority, `RAD-{id:D8}` stops being the join key, the
  requisition table becomes a replica, and Phase 5 gains a migration plus a reconciliation job for
  every open order. This is a programme, not a toggle.

### D2 — What the PACS speaks · *vendor evidence, IT records*

- **Ask:** "DIMSE only, DICOMweb, or both — and is it on-premise?"
- **Recommendation:** DIMSE C-STORE + C-FIND as the floor; DICOMweb where offered; on-premise preferred.
- **Note for the room:** this is not a preference, it is a reading of the vendor's document. The
  decision is "we accept the vendor's transport as the design input" — nothing to debate without the
  document in hand.
- **Already true:** the inbound listener is DIMSE, so this half is safe under any answer.

### D3 — Viewer · *radiology head + IT*

- **Ask:** "Extend the current viewer to DICOMweb, adopt cornerstone3D, or embed OHIF?"
- **Recommendation:** keep Cornerstone 2.2.8 untouched for legacy studies; add a separate DICOMweb
  route for new studies.
- **The constraint to say out loud once:** the existing viewer is the only path that opens the legacy
  SQL blobs. Replacing it outright risks making historical studies unreadable — a clinical-records
  problem, not a UI preference.
- **Cost of "no" (replace outright):** Phase 3 must re-implement blob viewing or accept that prior
  studies cannot be opened.

### D4 — Pixel storage · *IT + radiology head* — **confirmation**

- **Ask:** "Confirm PACS-only for new studies, and freeze `DCM_DicomFiles`?"
- **Status:** already implemented that way behind flags.
- **Why it matters anyway:** the `varbinary(max)` blobs are why scans are slow and the backup is ~190 MB.

### D5 — Gateway runtime · *IT* — **confirmation**

- **Ask:** "Confirm .NET 8 Windows Service?"
- **Status:** already built that way (`Code/RadiologyGateway`).
- **Why it matters anyway:** IIS recycling destroys the long-lived DICOM/HL7 sessions; sharing EF6
  models across processes would create two writers to the EMR database.

### D6 — Patient identity · *hospital administration*

- **Ask:** "Is `PatientCode` authoritative and stable enterprise-wide, and is an MPI planned?"
- **Recommendation:** trust it **only** against a written stability statement; otherwise treat every
  inbound study as unmatched for manual linkage.
- **The five points the statement must affirm** (this is the checklist to read aloud against whatever
  arrives):
  1. `PatientCode` is unique per patient — never reused, never reassigned.
  2. It is never changed after creation (or, if it can change, the change is recorded and exported).
  3. It is the same identifier across registration, billing, lab and radiology — not a per-module id.
  4. Merges and duplicates are resolved by a defined process that preserves the surviving code.
  5. Any MPI or renumbering plan is disclosed, with a date, or explicitly stated as none.
- **Cost of no statement:** integration runs in "unmatched by default", so every study needs a human
  link. That is a real staffing commitment, not a technicality — do not let it be accepted silently.
- **Boundary:** the integration never fuzzy-matches. A wrong-patient link is a safety event; a queued
  study is an operational one.

### D7 — De-identification · *compliance*

- **Ask:** "Is there a teaching or research export need that requires PS3.15 Annex E now?"
- **Recommendation:** not now; record the trigger (first research request) and revisit.

### D8 — Legacy controller hardening · *IT security*

- **Ask:** "Approve adding `[AuthorizationFilter]` to `RadiologyController`/`DicomController` as a
  separate, scheduled change?"
- **Recommendation:** approve separately, after Phase 2 has test coverage. Both endpoints are
  currently reachable without a policy attribute — a real exposure, but changing it alters behaviour
  for every deployed modality and the SPA.
- **Cost of "no":** record it as an accepted risk with a review date. An undocumented exposure is worse
  than a documented one.

---

## 6. The record — what to type into `12-decision-log.md`

> **Filled 2026-12-20.** The authoritative record is now `12-decision-log.md` §1.1; this block is kept
> as the template it was filled from, not as the source of truth.

Per the readiness brief §2: move the row from §2 (open) to §1 (taken); add date and approver; **leave
the superseded row visible rather than editing history**.

```
| D1 | Order ownership | EMR-owned until a RIS is procured | followed | 2026-12-20 | radiology head, Dereje welde |
| D3 | Viewer | Legacy Cornerstone 2.2.8 kept; separate DICOMweb route for new studies | followed | 2026-12-20 | radiology head,Dereje welde |
| D4 | Pixel storage | PACS-only for new studies; DCM_DicomFiles frozen | followed (confirmation) | 2026-12-20| <IT lead, Fitsum G |
| D5 | Gateway runtime | .NET 8 Windows Service | followed (confirmation) | 2026-12-20_ | <IT lead, Fitsum G |
| D6 | Patient identity | <followed → PatientCode authoritative with statement on file matched-by-default> | followed | 2026-12-20 | administration, Dawit K |
| D7 | De-identification | Not in scope now; trigger = first research request | followed | 2026-12-30 | <compliance, Dawit M |
| D8 | Legacy hardening | Separate change, scheduled after Phase 2 coverage | followed | 2026-12-21 | <IT security, Fitsum G |
```

If any decision goes **against** its recommendation, the rule from §2 applies: stop the affected phase
and re-plan it. Do not let the code keep implementing the recommendation while the log records the
opposite — that divergence is the defect this whole document exists to prevent.

---

## 7. Same day, after the room empties

| Action | Owner | Note |
|---|---|---|
| Update `12-decision-log.md` | you | Before anything else, while wording is fresh |
| Issue the firewall + certificate request from §4 | IT infrastructure | Now unblocked: AE titles and IPs come from the D1/D2/D6 answers plus IT's asset list |
| Request the test PACS (Orthanc or dcm4chee) | IT | Backlog item 7; unblocks end-to-end proof |
| Circulate minutes to attendees | you | One page: decisions, dissent, owners, dates |
| Tick §7 of the readiness brief | you | First four boxes are this meeting's output |
| Book the viewer/report screenshot sitting | radiology head | The last open Phase 0 artefact, needs a human at a workstation |

---

## 8. What makes this meeting fail

Recorded now, because each has a cheap prevention:

1. **No pre-read.** 45 minutes becomes 45 minutes of education. Prevention: the invite states the
   pre-read is required, and the meeting opens on decision 1, not on background.
2. **The person who can say "no RIS" is absent.** Prevention: the quorum rule in §3.
3. **D2 debated without the statement.** Prevention: D2 is a status item, capped at six minutes.
4. **Scope creep into Phase 3 planning.** Prevention: the chair closes any "how would the viewer work"
   thread with "that is Phase 3 design, after D3 is signed".
5. **D4/D5 re-opened because someone has not read that they are already built.** Prevention: present
   them as confirmations with the code location named.
6. **D6 accepted verbally.** Prevention: read the five points against the written statement; no
   statement, no signature — the answer is "unmatched by default", recorded as such.

---

## 9. The task after this one

**Track 1, task 3 — firewall and certificate requests from §4.** It is not independent: the rows need
AE titles and IPs that only exist once D1/D2/D6 are answered and IT supplies the asset list.

Placeholder policy, so the ticket is not rejected at review:

- **AE titles** may be submitted as agreed conventions now — the RIG is already `DANPHE_RIG`, and
  modalities follow the vendor's factory default until a site standard is agreed. Submitting the
  convention plus "final value confirmed at install" is normally accepted; submitting a blank is not.
- **IP addresses** may not be invented. Submit the *subnet and port set* (RIG host: 11112 DIMSE,
  8443 DICOMweb/TLS, 8081 health) and mark the host row "address to be assigned by IT", with a named
  owner and a date. A placeholder without an owner is the reason firewall tickets bounce.
- **Certificate** needs the RIG hostname and its SANs; the hostname is an IT decision, so request it in
  the same ticket rather than after the firewall work.
- **Never** request a rule that lets the browser reach the PACS, or a subnet-wide rule where a single
  host will do. The RIG is the only host permitted to reach the archive (§4 rules).
