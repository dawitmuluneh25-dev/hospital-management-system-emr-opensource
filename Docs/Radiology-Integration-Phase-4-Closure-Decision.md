# Phase 4 closure — decision request (D9)

**Status: DECISIONS TAKEN 2026-12-21, awaiting named-approver signature — see §8.**
Prepared 2026-12-21. Evidence as of commit `3284660c` on `master`.

This document asks for one signature. It also states, before asking, which of Phase 4's own exit criteria
are met — because two of the three are not, and a signature that did not say so would put an unproven claim
into the project record.

---

## 1. What is being asked

Phase 4's exit criteria, quoted from the implementation plan (§16):

> **Phase 4 — HL7** | MLLP listener/sender, ADT^A08/A40, ORU^R01 (text + PDF), message log, dead letter,
> operator screen | *Exit criteria:* **ADT updates propagate; external report lands as a signed report
> row; NAKs are diagnosable and replayable**

Two of those three cannot be met today, and neither is blocked by engineering. This request therefore asks
for a **scope decision**, not a completion signature: accept what is proven as *Phase 4a (transport)*, and
re-scope the clinical half as *Phase 4b*, which starts when two clinical-record questions are answered.

Stated plainly: **it is not proposed that "Phase 4 is closed".** It is proposed that Phase 4a is accepted
and Phase 4b is named, scheduled and owned.

---

## 2. Evidence against the exit criteria

| Clause | Status | What exists | What is missing |
|---|---|---|---|
| ADT updates propagate | **Partial** | MLLP listener ACKs `AA` after staging to disk; a sweep posts the message to the EMR; `RAD_INT_MessageLog` row, idempotent on MSH-10; 50 SQL checks pass; a deliberate replay is refused as a duplicate | Nothing writes `PAT_Patient`. "Propagates" is satisfied only if it means *reaches the EMR as a recorded message*, which is what the build does. Whether demographics may be applied is Q1 — unsigned |
| External report lands as a signed report row | **Absent** | Contract, outbox and HL7 renderer exist for the **outbound** direction | No inbound `ORU` → report path at all: no `reports` endpoint, no writer for `RAD_PatientImagingReport`, no PDF handling, no amendment semantics |
| NAKs are diagnosable and replayable | **Partial** | Inbound: `AE`/`AR` with a reason, `/health` counters, staged files. Outbound: `SENT`/`RETRY`/`DEAD_LETTER`, `LastError` with the peer's code, `POST /outbox/{id}/requeue` | Inbound refusals are **not** replayable — an `AR` discards the message, so there is nothing to replay. No operator screen for HL7: the gateway's `/admin/outbox` is the DICOM queue only, and `RAD_INT_DeadLetter` has no writer |

### A hazard that outranks the rest of this document

The listener acknowledges `AA` at staging time, before the sweep decides what the message is. An `ORU^R01`
is therefore **acknowledged `AA` and then marked `IGNORED`** — the RIS is told the result was accepted and
is entitled to forget it, while no report row is created. `Hl7RegistrationService` says so in its own
comment: *"Stored and acknowledged, but no handler exists yet for this message type (ORU, ORM)."*

Today that is harmless only because no RIS is connected. **The moment one is, results are silently
discarded.** This is the single most important operational fact in this request, and it is why Required
Action 1 below is not optional and is not Phase 4b work.

---

## 3. Recommended decision (D9)

> **D9 — Phase 4 is accepted as complete for its transport scope ("Phase 4a").** The two clinical clauses
> of the Phase 4 exit criteria — an external report landing as a signed report row, and ADT writing patient
> demographics — are recorded as **not met** and are **not covered** by this acceptance. They are re-scoped
> as **Phase 4b**, to be scheduled only after questions Q1 (demographic authority) and Q2 (report-status
> ownership) are signed. Phase 4 as a whole may be described as closed only when Phase 4b closes.

**Why this and not "Phase 4 closed".** The proven part is real: two MLLP directions, an outbox with durable
state, third-party evidence from dcm4che `hl7rcv`/`hl7snd`, 167 gateway tests, 50 checks against real SQL,
and two interop defects found by the peer that our own tests could not reach. That work is worth accepting.
But accepting it as "Phase 4" would assert that an external report can become a signed report row, which is
false, and the next reader of the record would not be able to tell.

**Why a scope split rather than simply waiting.** Phase 4b is blocked on clinical-record ownership — who may
set a report to final, and whether a HIS or the EMR owns a patient's demographics — not on engineering. Those
answers belong to the radiology head and to administration, not to the build, and holding the transport
acceptance hostage to them delays value without reducing risk. The split keeps each claim exactly as large
as its evidence.

### 3.1 Rationale

1. **The transport is genuinely finished and independently proven.** Both directions were exercised against a
   third-party peer, not only against our own doubles — including the acknowledgement rules, which is where a
   delivery claim is usually wrong.
2. **The clinical half is a different kind of risk.** It writes clinical records. It needs a decision about
   who owns report status and demographics, plus content decisions (text vs PDF, amendment vs replacement)
   that the transport work deliberately did not pre-empt.
3. **The current `AA`-then-ignore behaviour cannot survive a connected RIS.** Naming this in a signed
   document is how it gets fixed rather than discovered.
4. **Phase 5 does not depend on 4b.** Order flow (ORM^O01, MWL) needs no report rows, so 4b can be scheduled
   on clinical availability rather than blocking the roadmap.

### 3.2 Key implications

| Area | Consequence of signing |
|---|---|
| Project record | Phase 4a accepted; Phase 4b named with an owner and a trigger (Q1 + Q2). No claim of report integration anywhere |
| Clinical risk | Nil *provided* Required Action 1 lands before any RIS connects. Without it, `AA` continues to hide dropped results |
| Effort | Phase 4b is roughly 1–2 weeks once Q2 is answered: `POST reports`, ORU→report mapping, dedupe on control id, and whichever body format O2 selects |
| Scope of "done" | Phase 4b reopens the phase's exit criteria; the phase is not "closed" until it closes |
| Operations | The outbound dead-letter queue needs an owner and a runbook — replay today is an API call, not a screen |
| Schema | `RAD_INT_DeadLetter` exists with **no writer**. Either 4b populates it or it should be dropped in a later migration; an empty table that the health screen counts is a false affordance |

### 3.3 Required actions and dependencies

**Required Action 1 — fail closed on message types with no handler (before any RIS is connected).**
The listener must answer `AE` with a reason for `ORU`/`ORM` instead of `AA`, so the sender keeps the message.
Small, self-contained, and it converts a silent clinical loss into a visible interface error. *Recommendation:
implement before this document is signed, so the signature is not the thing that makes the system safe.*

**Required Action 2 — sign Q1 (demographic authority).** Even the answer "the EMR is authoritative; ADT
records and never writes" is needed, because that answer is what converts clause 1 from *deferred* to *met by
design*.

**Required Action 3 — sign Q2 (report-status ownership), then schedule Phase 4b.** Until then, an external
report cannot land as a signed row without guessing who may sign it.

**Required Action 4 — prove MLLP over TLS against a real peer.** TLS is implemented and unit-covered, but
only cleartext on loopback has been exercised against a peer. No certificate path has been run. Off-loopback
MLLP is therefore **not approved for production** by this decision.

**Required Action 5 — name an operational owner for the dead-letter queue** and record a replay runbook,
including retention.

### 3.4 Acceptance conditions

This acceptance is valid only if all five hold:

1. Required Action 1 is deployed, or no RIS that can send `ORU` is connected to the gateway.
2. `Gateway:Hl7Outbound` remains disabled until Required Action 4 is done and a certificate path is tested.
3. The retry parameters shipped in this build — 10 attempts, 1/2/4/8/16/32/60 minutes — are the approved
   operating parameters (see O5 if the plan's 24-hour cap is preferred instead).
4. The control-id convention (`MSH-10` = the outbox idempotency key, sanitised for path characters) is
   treated as an interface contract to be given to the RIS vendor (see O6).
5. Q1 is signed within the review cycle; otherwise clause 1 reverts to *unmet* and this document's scope
   language should be read as covering clause 3 only.

---

## 4. Optional decisions the human may consider

These are **not** part of the recommendation. Each is independent; none is required to sign D9. The
"Effect" column states what changes if it is chosen.

| # | Optional decision | Effect if chosen |
|---|---|---|
| **O1** | Answer Q1 as **"the EMR is authoritative; inbound ADT is recorded, never applied"** | Clause 1 becomes **met by design** rather than deferred, and Phase 4b shrinks to the ORU path alone. Cheapest route to a clean Phase 4 record |
| **O2** | Decide the report body is **text only** for 4b; defer PDF to Phase 5 | Removes a storage decision (where a PDF lives: PACS secondary capture vs EMR file store) and roughly halves 4b. Costs fidelity against a RIS that only produces PDFs |
| **O3** | Decide amendment semantics: corrected result **replaces** the row vs **appends a version** | Replacement is simpler and loses history; append is safer clinically and needs a version column that does not exist yet. This is a patient-safety choice, not a schema preference |
| **O4** | Move the HL7 outbox operator surface onto the gateway's `/admin` endpoints (as DICOM already has) instead of building it in the EMR SPA | Faster to ship and keeps parity with DICOM; but the queue is EMR-owned data, so the operator would be reading it through the gateway |
| **O5** | Restore the plan's **24-hour** retry cap instead of the shipped 60 minutes | Matches the written plan; but a result delivered a day late has no clinical value, and the row sits invisible in `PENDING` instead of surfacing as `DEAD_LETTER` |
| **O6** | Freeze the `MSH-10` / control-id convention as a formal interface contract | Prevents a RIS vendor negotiating a different convention later; costs a short appendix and a vendor acknowledgement |

---

## 5. What this decision does not authorise

- Production go-live of either MLLP direction.
- MLLP off the loopback, in cleartext or over TLS, until Required Action 4 is done.
- Any write to `PAT_Patient`.
- Creation or modification of any report row **otherwise than as authorised by Q2**, which since the
  2026-12-21 signature permits an external result to land as a `pending` row and forbids overwriting a
  `final` one.
- Connecting a RIS that sends `ORU` while Required Action 1 is outstanding.

---

## 6. Sign-off

**This block is signed by hand, on paper or in an e-signature tool. It is not, and must not be, filled in
on someone's behalf.** An approval record that a machine wrote is worth nothing: the whole point of naming
an approver is that a specific person, with that authority, read this and agreed. No signature below is
recorded until the named individual puts their name to it.

| # | What is being signed | Who signs | Name (print) | Signature | Date |
|---|---|---|---|---|---|
| 1 | D9 — accept Phase 4a, re-scope Phase 4b (§3) | Radiology head |dereje welde |DW |21-12-2026 |
| 2 | D9 — deployment scope and Required Action 5 (queue ownership) (§3) | IT lead |Fitsum G |FG |21-12-2026|
| 3 | Q1 / D10 — demographic authority: EMR authoritative, ADT records only (§8) | Administration |Dawit K |DK |21-12-2026 |
| 4 | Q2 / D11 — report-status ownership: EMR owns status, external arrives preliminary (§8) | Radiology head | dereje welde|DW | 21-12-2026|
| 5 | Conditions accepted, or varied as noted below (§3.4) | IT lead |Fitsum G | FG| 21-12-2026|

Variations and conditions recorded by the signatories:

```
(leave blank; each signatory writes any variation here before signing)
```

### 6.1 Status of this document

| Item | State |
|---|---|
| Direction on all nine decisions | **Recorded 2026-12-21**, project owner, interactively (§8) |
| Action 1 (ORU/ORM fail-closed) | **Implemented, proven against `hl7snd`, and pushed** |
| Named-approver signatures | **Signed 2026-12-21** — all five rows in §6, by the radiology head, IT lead and administration |
| Effect | D9, Q1 and Q2 are decisions of record as of 2026-12-21. Phase 4b may proceed on them, and the constraints in §5 still apply unchanged |

---

## 7. Evidence index

| Claim | Where it is recorded |
|---|---|
| ADT path, third-party ACK, idempotent replay | `Docs/knowledge-base/radiology-integration/00-handoff.md` §8.8 |
| Inbound listener, ACK matrix, `AA`/`AE`/`AR` | `11-configuration-guide.md` §3.9 |
| Outbound delivery, retry ladder, control-id rules | `00-handoff.md` §8.9; `11-configuration-guide.md` §3.10 |
| Two open clinical questions | `12-decision-log.md` §2.0 |
| `AA`-then-`IGNORED` behaviour | `Hl7RegistrationService` (the `!Hl7AdtMapper.IsAdt` branch) |
| Suite 167/167; EMR harness 50/50 | re-run 2026-12-21 on `3284660c` |

---

## 8. Recorded outcomes — 2026-12-21

Put to the project owner interactively, one decision at a time, and answered as follows. This section
records **direction**, not signature: the approver table in §6 still needs the named roles, because the
authority for Q1 is administration and for Q2 is the radiology head, and neither is a build decision.

| ID | Decision | Outcome |
|---|---|---|
| **D9** | Phase 4 closure scope | **Accept 4a, re-scope Phase 4b.** The transport scope is accepted; the two clinical clauses are recorded as not met and carried into 4b |
| **Q1** | Demographic authority | **EMR authoritative — inbound ADT is recorded, never applied.** This satisfies the "ADT propagates" clause by design, so Phase 4b is the report path alone |
| **Q2** | Report-status ownership | **EMR owns status.** An external result lands as preliminary and a radiologist signs it in the EMR |
| **Action 1** | ORU/ORM fail-closed | **Fix before signing.** The listener answers `AE` for message types with no handler instead of `AA` and ignoring them |
| **O2** | Report body for 4b | **Text only.** PDF is deferred, so no PDF storage decision is made now |
| **O3** | Corrections | **Append a version**, keeping the signed original readable. Requires a version column that does not exist yet |
| **O4** | Operator screen | **Gateway admin surface**, beside the DICOM queue |
| **O5** | Retry cap | **Keep the shipped 60-minute cap**, so a stalled result surfaces as `DEAD_LETTER` rather than sitting in `PENDING` for a day |
| **O6** | Control-id contract | **Formalise.** `MSH-10` = the outbox idempotency key, sanitised for path characters, is an interface contract to give the RIS vendor |

### 8.1 What these answers change in this document

- §3 acceptance conditions 3 and 4 are now **settled** (O5 and O6 chose the shipped behaviour and adoption).
- §3 acceptance condition 5 is **satisfied** (Q1 answered), so clause 1 is met-by-design rather than deferred.
- §4 is closed: every optional decision has an answer.
- **Action 1 is done.** Implemented 2026-12-21 and proven against `hl7snd`: `ORU^R01` now returns
  `MSA|AE|PROBE-ORU-1|Message type ORU^R01 is not accepted by this gateway yet; no result path exists (Phase 4b).`
  and leaves nothing staged, while an `ADT^A08` sent straight afterwards still returns `MSA|AA|` and is
  staged. The hazard in §2 is closed, so the signature is no longer describing a system that discards
  results.

### 8.2 Required follow-through

1. Implement Action 1 and prove it with a live `hl7snd` run (expect `AE`, not `AA`, for `ORU^R01`).
2. Draft D10 (demographic authority) and D11 (report-status ownership) from Q1 and Q2 for the named
   approvers in §6 — they are decisions of record now only in direction.
3. Schedule Phase 4b against O2 (text only) and O3 (versioned corrections), which together define its schema
   shape: a version column and a report body column, no binary storage.
4. Record the DICOM/HL7 operator surfaces as one admin surface per O4, and note that `RAD_INT_DeadLetter`
   still has no writer — Phase 4b should either populate it or the table should be dropped.
