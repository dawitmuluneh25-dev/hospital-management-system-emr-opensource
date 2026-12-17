using System;
using System.Collections.Generic;

namespace DanpheEMR.Contracts.Radiology
{
    /// <summary>
    /// Wire-compatible mirror of the EMR's <c>DanpheHTTPResponse&lt;T&gt;</c> envelope
    /// (Results/Status/ErrorMessage). The gateway cannot reference the web project, so it
    /// deserialises into this type. Property names are the contract — do not rename.
    /// </summary>
    /// <typeparam name="T">Payload type carried in <see cref="Results"/>.</typeparam>
    public class RadiologyResponseEnvelope<T>
    {
        /// <summary>Payload returned by the EMR. Default when the call failed.</summary>
        public T Results { get; set; }

        /// <summary><c>OK</c> or <c>Failed</c>, matching <c>ENUM_Danphe_HTTP_ResponseStatus</c>.</summary>
        public string Status { get; set; }

        /// <summary>Human-readable failure reason; empty on success.</summary>
        public string ErrorMessage { get; set; }

        /// <summary>True when the EMR reported success.</summary>
        public bool IsOk
        {
            get { return string.Equals(Status, "OK", StringComparison.OrdinalIgnoreCase); }
        }
    }

    /// <summary>
    /// A study as announced by the gateway (C-STORE / STOW-RS receiver) for registration in the
    /// EMR study index. Pixels are never part of this payload: the index holds metadata only.
    /// </summary>
    public class StudyRegistrationDto
    {
        /// <summary>DICOM (0020,000D). Unique key of the index row; registration is idempotent on it.</summary>
        public string StudyInstanceUID { get; set; }

        /// <summary>DICOM (0008,0050). Empty when the modality sent none — the study is then indexed by UID alone.</summary>
        public string AccessionNumber { get; set; }

        /// <summary><c>PAT_Patient.PatientCode</c>. Empty for an unmatched study.</summary>
        public string PatientId { get; set; }

        /// <summary>Issuer of the patient id (hospital code). Required whenever <see cref="PatientId"/> is set.</summary>
        public string PatientIdIssuer { get; set; }

        /// <summary>Raw DICOM patient name (<c>Family^Given</c>); kept only for the unmatched queue.</summary>
        public string PatientName { get; set; }

        /// <summary>Visit correlation, when the modality or worklist supplied one.</summary>
        public int? PatientVisitId { get; set; }

        /// <summary>Requisition the gateway believes this study fulfils, when known.</summary>
        public int? ImagingRequisitionId { get; set; }

        /// <summary>DICOM (0008,0060) modality, for example <c>CT</c>.</summary>
        public string Modality { get; set; }

        /// <summary>DICOM (0008,0020) study date as sent by the modality (local convention).</summary>
        public DateTime? StudyDate { get; set; }

        /// <summary>DICOM (0008,1030) study description.</summary>
        public string StudyDescription { get; set; }

        /// <summary>Number of series accepted for this study.</summary>
        public int? SeriesCount { get; set; }

        /// <summary>Number of instances accepted for this study.</summary>
        public int? InstanceCount { get; set; }

        /// <summary>AE title of the PACS that holds the pixels; empty while staged locally.</summary>
        public string PacsAeTitle { get; set; }

        /// <summary>One of the <c>StorageBackend*</c> constants. Defaults to <c>PACS</c>.</summary>
        public string StorageBackend { get; set; }

        /// <summary>AE title of the modality that pushed the study, for the AE-title/IP audit trail.</summary>
        public string SourceAeTitle { get; set; }

        /// <summary>Gateway-generated correlation id, echoed into logs and the unmatched queue.</summary>
        public string CorrelationId { get; set; }
    }

    /// <summary>Outcome of a study registration call. <see cref="Created"/> is false for a replay.</summary>
    public class StudyRegistrationResultDto
    {
        /// <summary>Primary key of the index row (existing row on a replay).</summary>
        public int StudyIndexId { get; set; }

        /// <summary>UID the row is keyed by.</summary>
        public string StudyInstanceUID { get; set; }

        /// <summary>True when this call inserted the row, false when it reconciled an existing one.</summary>
        public bool Created { get; set; }

        /// <summary>True when the study was linked to a requisition, false when it is unmatched.</summary>
        public bool Matched { get; set; }

        /// <summary>Unmatched-queue id when <see cref="Matched"/> is false, otherwise null.</summary>
        public int? UnmatchedId { get; set; }

        /// <summary>How the link was made (<c>MWL</c>, <c>ACCESSION</c>, <c>MANUAL</c>), when matched.</summary>
        public string LinkSource { get; set; }

        /// <summary>Short human-readable explanation for the gateway log line.</summary>
        public string Message { get; set; }
    }

    /// <summary>Index row as returned to the gateway and the admin screen.</summary>
    public class StudyIndexDto
    {
        /// <summary>Primary key of <c>RAD_INT_Study</c>.</summary>
        public int StudyIndexId { get; set; }

        /// <summary>DICOM study instance UID.</summary>
        public string StudyInstanceUID { get; set; }

        /// <summary>Accession number as stored (verbatim when the RIS owns numbering).</summary>
        public string AccessionNumber { get; set; }

        /// <summary>Hospital patient code, null while the study is unmatched.</summary>
        public string PatientId { get; set; }

        /// <summary>Issuer of <see cref="PatientId"/>.</summary>
        public string PatientIdIssuer { get; set; }

        /// <summary>Visit correlation, when known.</summary>
        public int? PatientVisitId { get; set; }

        /// <summary>Requisition the study fulfils, when linked.</summary>
        public int? ImagingRequisitionId { get; set; }

        /// <summary>Study date as sent by the modality.</summary>
        public DateTime? StudyDate { get; set; }

        /// <summary>Modality that produced the study.</summary>
        public string Modality { get; set; }

        /// <summary>Study description.</summary>
        public string StudyDescription { get; set; }

        /// <summary>Series count accepted.</summary>
        public int? SeriesCount { get; set; }

        /// <summary>Instance count accepted.</summary>
        public int? InstanceCount { get; set; }

        /// <summary>Where the pixels are (<c>PACS</c>, <c>LOCAL</c>, <c>LEGACY_DB</c>).</summary>
        public string StorageBackend { get; set; }

        /// <summary>AE title of the archiving PACS.</summary>
        public string PacsAeTitle { get; set; }

        /// <summary>False means "received, not archived" and the row is retried by the forwarder.</summary>
        public bool IsAvailable { get; set; }

        /// <summary>UTC timestamp of the last successful reconciliation.</summary>
        public DateTime? LastSyncedOn { get; set; }
    }

    /// <summary>Entry in the unmatched-study worklist.</summary>
    public class UnmatchedStudyDto
    {
        /// <summary>Primary key of <c>RAD_INT_UnmatchedStudy</c>.</summary>
        public int UnmatchedId { get; set; }

        /// <summary>Study UID of the orphaned study.</summary>
        public string StudyInstanceUID { get; set; }

        /// <summary>Patient id exactly as received (may be blank or wrong).</summary>
        public string PatientIdRaw { get; set; }

        /// <summary>Patient name exactly as received.</summary>
        public string PatientNameRaw { get; set; }

        /// <summary>Accession exactly as received.</summary>
        public string AccessionRaw { get; set; }

        /// <summary>Why the study could not be matched.</summary>
        public string Reason { get; set; }

        /// <summary>UTC receive time.</summary>
        public DateTime ReceivedOn { get; set; }

        /// <summary>Index row created once a human linked it.</summary>
        public int? ResolvedStudyIndexId { get; set; }
    }

    /// <summary>Manual resolution of an unmatched study. Every field is audited.</summary>
    public class UnmatchedLinkRequestDto
    {
        /// <summary>Correct hospital patient code. Required — no fuzzy matching is applied.</summary>
        public string PatientId { get; set; }

        /// <summary>Visit to attach the study to, when known.</summary>
        public int? PatientVisitId { get; set; }

        /// <summary>Requisition to attach the study to, when known.</summary>
        public int? ImagingRequisitionId { get; set; }

        /// <summary>Mandatory reason recorded on the link and the audit event.</summary>
        public string Reason { get; set; }
    }

    /// <summary>One workflow state transition for a requisition.</summary>
    public class WorkflowEventDto
    {
        /// <summary>Primary key of <c>RAD_INT_WorkflowEvent</c>.</summary>
        public long EventId { get; set; }

        /// <summary>State before the transition; null for the first event.</summary>
        public string FromState { get; set; }

        /// <summary>State after the transition.</summary>
        public string ToState { get; set; }

        /// <summary>Who caused it (user name, service name or <c>SYSTEM</c>).</summary>
        public string Actor { get; set; }

        /// <summary><c>USER</c>, <c>SYSTEM</c> or <c>INTERFACE</c>.</summary>
        public string ActorType { get; set; }

        /// <summary>UTC occurrence time.</summary>
        public DateTime OccurredOn { get; set; }

        /// <summary>Free-text detail (never patient demographics).</summary>
        public string Detail { get; set; }
    }

    /// <summary>Current workflow state plus history for a requisition.</summary>
    public class WorkflowStateDto
    {
        /// <summary>Requisition the history belongs to.</summary>
        public int ImagingRequisitionId { get; set; }

        /// <summary>Latest state, or <c>UNKNOWN</c> when no event exists yet.</summary>
        public string CurrentState { get; set; }

        /// <summary>State history, oldest first.</summary>
        public List<WorkflowEventDto> Events { get; set; }

        /// <summary>Creates an empty history.</summary>
        public WorkflowStateDto()
        {
            Events = new List<WorkflowEventDto>();
        }
    }

    /// <summary>Gateway connectivity and backlog summary for the admin screen and the RIG probe.</summary>
    public class IntegrationHealthDto
    {
        /// <summary>UTC time the snapshot was produced.</summary>
        public DateTime GeneratedOn { get; set; }

        /// <summary>Master flag <c>Radiology.Integration.Enabled</c>.</summary>
        public bool IntegrationEnabled { get; set; }

        /// <summary>Effective value of every flag in <see cref="RadiologyFlagKeys.All"/>.</summary>
        public Dictionary<string, bool> Flags { get; set; }

        /// <summary>True when the EMR could query the integration tables.</summary>
        public bool DatabaseReachable { get; set; }

        /// <summary>Rows in <c>RAD_INT_Study</c>.</summary>
        public int StudyCount { get; set; }

        /// <summary>Unresolved rows in <c>RAD_INT_UnmatchedStudy</c>.</summary>
        public int UnmatchedCount { get; set; }

        /// <summary>Rows in <c>RAD_INT_Outbox</c> not yet sent.</summary>
        public int OutboxPendingCount { get; set; }

        /// <summary>Rows in <c>RAD_INT_DeadLetter</c> awaiting an operator.</summary>
        public int DeadLetterCount { get; set; }

        /// <summary>UTC time of the most recent inbound interface message, when any.</summary>
        public DateTime? LastMessageOn { get; set; }

        /// <summary>Actionable notes (missing table, flag off, clock skew) — no PHI.</summary>
        public List<string> Notes { get; set; }

        /// <summary>Creates an empty snapshot.</summary>
        public IntegrationHealthDto()
        {
            Flags = new Dictionary<string, bool>();
            Notes = new List<string>();
        }
    }
}
