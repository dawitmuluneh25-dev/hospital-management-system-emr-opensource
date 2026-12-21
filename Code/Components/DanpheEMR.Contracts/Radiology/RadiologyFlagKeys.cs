namespace DanpheEMR.Contracts.Radiology
{
    /// <summary>
    /// Names of the feature flags that gate every new radiology integration path.
    /// </summary>
    /// <remarks>
    /// Flags are rows in <c>CORE_CFG_Parameters</c> (house pattern, read through each module's
    /// parameter entity), seeded by <c>Database/Incremental/RAD_INT_003_seed_feature_flags.sql</c>
    /// with <c>ParameterValue = 0</c>. Rule 2 of the interoperability guide: every new path is
    /// gated and every flag defaults to off, so a release is rolled back by configuration and
    /// not by reverting code.
    /// </remarks>
    public static class RadiologyFlagKeys
    {
        /// <summary>Parameter group that owns every flag below.</summary>
        public const string ParameterGroup = "Radiology";

        /// <summary>Master switch. When off, every integration endpoint refuses to do work.</summary>
        public const string IntegrationEnabled = "Radiology.Integration.Enabled";

        /// <summary>Gates <c>POST /api/Integration/Radiology/studies</c> (RIG study registration).</summary>
        public const string StudyRegistration = "Radiology.Integration.StudyRegistration";

        /// <summary>Gates the study index read paths (<c>GET .../studies/{uid}</c>).</summary>
        public const string StudyIndexRead = "Radiology.Integration.StudyIndexRead";

        /// <summary>Gates the unmatched-study queue and the manual link action.</summary>
        public const string UnmatchedQueue = "Radiology.Integration.UnmatchedQueue";

        /// <summary>Gates the workflow state/history read used by the operator screen.</summary>
        public const string WorkflowState = "Radiology.Integration.WorkflowState";

        /// <summary>
        /// Study-scoped viewer tokens: minting a short-lived grant and consuming it on first use.
        /// Separate from <see cref="StudyIndexRead"/> because issuing a token is a write, and because
        /// a site may want to read the index without yet opening images through the integration.
        /// </summary>
        public const string ViewerToken = "Radiology.Integration.ViewerToken";

        /// <summary>
        /// Inbound ADT recording: accepting <c>ADT^A08</c>/<c>A40</c> into the interface log.
        /// Kept separate from the other writes because a site may want the feed recorded for audit
        /// before it is ready to act on what the message claims about a patient.
        /// </summary>
        public const string AdtUpdates = "Radiology.Integration.AdtUpdates";

        /// <summary>
        /// Outbound result delivery: reading the outbox and reporting what happened to each row.
        /// Separate from <see cref="AdtUpdates"/> because the two directions fail differently - an
        /// inbound feed that is refused costs an acknowledgement, an outbound one that is refused
        /// leaves a result undelivered while the report already reads as final in the EMR.
        /// </summary>
        public const string ResultDelivery = "Radiology.Integration.ResultDelivery";

        /// <summary>
        /// Inbound external results: recording an ORU^R01 revision against a requisition.
        /// Separate from <see cref="ResultDelivery"/>, which is the outbound direction, because a site may
        /// want to send results long before it is willing to let a vendor system write into its reports.
        /// </summary>
        public const string ReportIntake = "Radiology.Integration.ReportIntake";

        /// <summary>
        /// Parking and replaying refused messages. Kept apart from the transport flags: a site may accept
        /// the feeds while refusing to let anyone replay a message by hand until the runbook exists.
        /// </summary>
        public const string DeadLetter = "Radiology.Integration.DeadLetter";

        /// <summary>
        /// Modality worklist reads: a scanner asking what it is scheduled to perform. Separate from
        /// <see cref="StudyRegistration"/> because the two directions carry different data — a worklist
        /// response names patients who have not been imaged yet, so a site may want studies recorded
        /// before it is willing to publish a schedule.
        /// </summary>
        public const string Worklist = "Radiology.Integration.Worklist";

        /// <summary>Every flag key declared here, for diagnostics and the admin health screen.</summary>
        public static readonly string[] All =
        {
            IntegrationEnabled,
            StudyRegistration,
            StudyIndexRead,
            UnmatchedQueue,
            WorkflowState,
            ViewerToken,
            AdtUpdates,
            ResultDelivery,
            ReportIntake,
            DeadLetter,
            Worklist
        };
    }
}
