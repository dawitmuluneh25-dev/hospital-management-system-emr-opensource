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
    /// and QIDO/WADO (Phase 3), HL7 inbound (Phase 4), order/worklist ownership (Phase 5), SLA and
    /// notifications (Phase 6). Do not add them to this interface early — each brings its own
    /// failure contract.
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
        /// Mints a short-lived token that opens exactly one indexed study, and records it so the grant
        /// can be traced and consumed once.
        /// </summary>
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

        /// <summary>
        /// Verifies a viewer token and consumes it, so the same grant cannot be replayed.
        /// </summary>
        /// <param name="token">Token presented by the viewer.</param>
        /// <param name="studyInstanceUid">Study actually being requested.</param>
        /// <param name="signingKey">Shared key.</param>
        /// <param name="nowUtc">Current time, injected so expiry is testable.</param>
        ViewerTokenRedemptionDto RedeemViewerToken(
            string token,
            string studyInstanceUid,
            string signingKey,
            DateTime nowUtc);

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
        /// Connectivity and backlog summary for the admin screen and the gateway probe. Never
        /// throws and never gated by a flag: it is the diagnostic that explains a gate.
        /// </summary>
        IntegrationHealthDto GetHealth();
    }
}
