using System;
using System.Collections.Generic;
using DanpheEMR.Contracts.Radiology;

namespace DanpheEMR.RadiologyIntegration
{
    /// <summary>
    /// Phase 1 surface of the radiology integration domain: the study index, the unmatched queue,
    /// the workflow read and the health snapshot.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every method except <see cref="GetHealth"/> and <see cref="IsEnabled"/> is flag-gated: with
    /// the flags off (the default) a call throws
    /// <see cref="RadiologyIntegrationDisabledException"/> and writes nothing.
    /// </para>
    /// <para>
    /// Out of scope here, by phase: study forwarding and reconciliation (Phase 2), viewer tokens
    /// and QIDO/WADO (Phase 3), order/worklist ownership (Phase 5), SLA and notifications
    /// (Phase 6). Do not add them to this interface early — each brings its own failure contract.
    /// </para>
    /// </remarks>
    public interface IRadiologyIntegrationService
    {
        /// <summary>
        /// Reads one integration flag from <c>CORE_CFG_Parameters</c> (group <c>Radiology</c>).
        /// A missing row is treated as <c>false</c>.
        /// </summary>
        /// <param name="flagKey">One of <see cref="RadiologyFlagKeys"/>.</param>
        /// <returns>The effective value of the flag.</returns>
        bool IsEnabled(string flagKey);

        /// <summary>
        /// Registers a study in the index, idempotently on <c>StudyInstanceUID</c>.
        /// </summary>
        /// <param name="study">Study metadata announced by the gateway.</param>
        /// <param name="actor">Caller identity, used for the audit trail.</param>
        /// <returns>Outcome, including whether the row was created and whether it was matched.</returns>
        /// <exception cref="RadiologyIntegrationValidationException">The payload cannot be indexed.</exception>
        StudyRegistrationResultDto RegisterStudy(StudyRegistrationDto study, RadiologyActor actor);

        /// <summary>Reads one index row by study UID; null when unknown.</summary>
        /// <param name="studyInstanceUid">DICOM (0020,000D).</param>
        StudyIndexDto GetStudy(string studyInstanceUid);

        /// <summary>
        /// Pages through index rows by ascending <c>StudyIndexId</c>, for reconciliation against the
        /// archive.
        /// </summary>
        /// <param name="afterStudyIndexId">Exclusive cursor; 0 starts at the beginning.</param>
        /// <param name="take">Maximum rows to return; clamped to 1..500.</param>
        /// <remarks>
        /// Keyset paging, not <c>Skip</c>: reconciliation must not miss rows appended while it pages,
        /// and the primary key is the only ordering that is stable under inserts.
        /// </remarks>
        IList<StudyIndexDto> ListStudies(long afterStudyIndexId, int take);

        /// <summary>
        /// Finds studies a person is looking for — by patient, accession, modality or date — newest
        /// first, one bounded page at a time.
        /// </summary>
        /// <param name="query">Exact filters; an empty query means the most recent studies.</param>
        /// <remarks>
        /// <para>
        /// Distinct from <see cref="ListStudies"/> on purpose. That one is a reconciliation sweep: it
        /// walks the whole index in key order and must not miss a row. This one answers a question at a
        /// workstation, is ordered by clinical time, and tells the caller when it had to stop
        /// (<see cref="StudySearchResultDto.Truncated"/>) rather than quietly returning a partial list.
        /// </para>
        /// <para>
        /// Unmatched studies are included. They are real images that genuinely exist, and a search that
        /// hid them would be the reason nobody ever links them to a patient.
        /// </para>
        /// </remarks>
        StudySearchResultDto SearchStudies(StudySearchQueryDto query);

        /// <summary>
        /// Earlier studies of the same patient, newest first, excluding the study being read.
        /// </summary>
        /// <param name="studyInstanceUid">The study on screen.</param>
        /// <param name="take">Maximum priors; clamped to 1..20, 0 means 10.</param>
        /// <remarks>
        /// <para>
        /// Radiology is a comparison discipline: a report on today's chest is written against last year's.
        /// Without this the viewer shows one study and the radiologist goes back to the legacy screens to
        /// find the prior, which is exactly the workflow the new viewer is meant to replace.
        /// </para>
        /// <para>
        /// Matching is on the exact <c>PatientId</c> recorded in the index — no fuzzy matching, for the same
        /// reason the unmatched queue has none: a wrong-patient prior is worse than no prior. A study with
        /// no patient on record returns an empty list rather than guessing from demographics.
        /// </para>
        /// </remarks>
        IList<StudyIndexDto> ListPriors(string studyInstanceUid, int take);

        /// <summary>
        /// Mints a short-lived token that opens exactly one indexed study, and records it so the grant
        /// is attributable afterwards.
        /// </summary>
        /// <remarks>
        /// The token is a bearer credential valid until it expires, not a one-shot ticket. That is a
        /// deliberate limit of the design rather than an oversight: the viewer needs several reads to
        /// fill one page (study metadata, series, instances, one rendered frame per image clicked), so a
        /// token that died on first use would break the page it exists to serve. Single use was once
        /// intended here and enforced by a redemption call; that call had no caller, the enforcement
        /// never existed in the running system, and the path was removed rather than left looking like a
        /// guarantee. What the gateway does enforce is signature, expiry and study scope — see
        /// <c>ViewerTokenGate</c>.
        /// </remarks>
        /// <param name="studyInstanceUid">Study the token will open; must already be indexed.</param>
        /// <param name="userId">User the grant is for.</param>
        /// <param name="issuerIp">Caller's address, recorded for attribution.</param>
        /// <param name="ttlMinutes">Requested lifetime; clamped by the codec.</param>
        /// <param name="signingKey">Shared key; the same one the gateway verifies with.</param>
        ViewerTokenDto IssueViewerToken(
            string studyInstanceUid,
            int userId,
            string issuerIp,
            int ttlMinutes,
            string signingKey);

        /// <summary>Open entries in the unmatched-study worklist, oldest first.</summary>
        /// <param name="take">Maximum rows to return; clamped to 1..200.</param>
        IList<UnmatchedStudyDto> GetUnmatched(int take);

        /// <summary>
        /// Links an unmatched study to a patient/visit/requisition. The reason is mandatory and
        /// goes into the audit trail — a manual link is always reviewable.
        /// </summary>
        /// <param name="unmatchedId">Row in <c>RAD_INT_UnmatchedStudy</c>.</param>
        /// <param name="request">Patient, optional visit/requisition and the mandatory reason.</param>
        /// <param name="actor">Human performing the link.</param>
        StudyRegistrationResultDto LinkUnmatched(int unmatchedId, UnmatchedLinkRequestDto request, RadiologyActor actor);

        /// <summary>Current workflow state plus history for a requisition.</summary>
        /// <param name="imagingRequisitionId">Requisition primary key.</param>
        WorkflowStateDto GetWorkflowState(int imagingRequisitionId);

        /// <summary>
        /// Records an inbound ADT message in the interface log, idempotently on the control id.
        /// </summary>
        /// <remarks>
        /// This is the audit half of Phase 4, not the demographic half: it accepts the message and
        /// writes down what the sender claimed, and deliberately does not touch <c>PAT_Patient</c>.
        /// Which system owns demographics (HIS or EMR) is an unsigned decision, and overwriting a
        /// patient's name from an interface is not something to guess at.
        /// </remarks>
        /// <param name="message">The message as the gateway read it.</param>
        /// <param name="actor">Machine caller, or the operator replaying it.</param>
        AdtResultDto RecordAdt(AdtMessageDto message, RadiologyActor actor);

        /// <summary>
        /// Queues a result for delivery to the RIS/HIS, idempotently per report version.
        /// </summary>
        /// <remarks>
        /// The caller states the report status; this method does not decide it. Re-signing the same
        /// version produces the same idempotency key, so it cannot send the same result twice; a
        /// corrected or amended report carries a different key and is delivered as its own message.
        /// </remarks>
        /// <param name="result">The result to deliver.</param>
        /// <param name="destination">Logical destination, for example <c>RIS</c>.</param>
        /// <param name="actor">Caller identity, for the audit trail.</param>
        OutboxEnqueueResultDto EnqueueResult(ResultDeliveryDto result, string destination, RadiologyActor actor);

        /// <summary>
        /// Rows that are due for delivery, oldest first. Read-only; the gateway claims nothing
        /// exclusively because a stale claim is harder to recover than a duplicate attempt.
        /// </summary>
        /// <param name="take">Maximum rows; clamped to 1..100.</param>
        /// <param name="nowUtc">Current UTC time, injected so "due" is testable.</param>
        IList<OutboxItemDto> ListOutbox(int take, DateTime nowUtc);

        /// <summary>
        /// Records what the gateway did with one row: delivered, worth another attempt, or out of
        /// retries. The EMR owns the retry schedule, so one place decides when a row is due next.
        /// </summary>
        /// <param name="outcome">The verdict, as reported by the sender.</param>
        /// <param name="actor">Caller identity, for the audit trail.</param>
        OutboxOutcomeResultDto ReportOutboxOutcome(OutboxOutcomeDto outcome, RadiologyActor actor);

        /// <summary>
        /// Puts a dead-lettered row back in the queue with its attempt count reset. Deliberately
        /// refuses rows that were already delivered: resending a final result is a clinical event,
        /// not an operator convenience.
        /// </summary>
        /// <param name="outboxId">Row in <c>RAD_INT_Outbox</c>.</param>
        /// <param name="actor">Operator performing the replay.</param>
        OutboxOutcomeResultDto RequeueOutbox(long outboxId, RadiologyActor actor);

        /// <summary>
        /// Records an external result revision against the order its accession names.
        /// </summary>
        /// <remarks>
        /// Idempotent on the source message's control id, so a retried ORU writes nothing while a
        /// corrected result — which carries a new control id — becomes the next revision. The legacy
        /// report row is not modified: revisions live in their own table, because that row is one per
        /// requisition and cannot hold a sequence.
        /// </remarks>
        /// <param name="report">Result as the gateway parsed it.</param>
        /// <param name="actor">Who or what is recording it.</param>
        ReportIntakeResultDto RecordReport(ReportIntakeDto report, RadiologyActor actor);

        /// <summary>
        /// Parks a refused message so that a NAK is replayable rather than only readable.
        /// </summary>
        /// <remarks>
        /// The body stays in a file and only its reference is stored. Idempotent on the reference, which
        /// the gateway makes content-addressed, so a sender retrying a message that is repeatedly refused
        /// does not fill the queue with copies of itself.
        /// </remarks>
        /// <param name="deadLetter">Reference, source and reason.</param>
        /// <param name="actor">Who or what parked it.</param>
        DeadLetterDto RecordDeadLetter(DeadLetterDto deadLetter, RadiologyActor actor);

        /// <summary>Lists parked messages, newest first, optionally including those already replayed.</summary>
        /// <param name="includeReplayed">True to include messages an operator has already dealt with.</param>
        /// <param name="take">Maximum rows; clamped to 1..200.</param>
        IList<DeadLetterDto> ListDeadLetters(bool includeReplayed, int take);

        /// <summary>
        /// Records that an operator replayed a parked message, idempotently.
        /// </summary>
        /// <param name="deadLetterId">Row to mark.</param>
        /// <param name="replayedBy">Name of the person who replayed it; required, because it is audited.</param>
        /// <param name="actor">Who or what is recording the mark.</param>
        DeadLetterResultDto MarkDeadLetterReplayed(long deadLetterId, string replayedBy, RadiologyActor actor);

        /// <summary>
        /// Scheduled imaging orders for a modality worklist, oldest first.
        /// </summary>
        /// <remarks>
        /// <para>
        /// A read, but a gated one: <see cref="RadiologyFlagKeys.Worklist"/> defaults to off because the
        /// answer names patients who have not been imaged yet.
        /// </para>
        /// <para>
        /// The window is bounded by the service, not the caller. Orders whose imaging type maps to no
        /// DICOM modality are excluded and counted, because a response without (0008,0060) is one a
        /// modality cannot match — but an omission the caller cannot see is an omission nobody fixes.
        /// </para>
        /// </remarks>
        /// <param name="query">Modality, local-date window, and optional accession or patient filter.</param>
        WorklistResultDto ListWorklist(WorklistQueryDto query);

        /// <summary>
        /// Connectivity and backlog summary for the admin screen and the gateway probe. Never
        /// throws and never gated by a flag: it is the diagnostic that explains a gate.
        /// </summary>
        IntegrationHealthDto GetHealth();
    }
}
