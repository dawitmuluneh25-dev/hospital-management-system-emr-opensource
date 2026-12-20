using System;
using System.Collections.Generic;

namespace DanpheEMR.Contracts.Radiology
{
    /// <summary>
    /// One result the EMR wants delivered to the RIS/HIS, carried across the EMR→gateway seam as data.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The mirror image of <see cref="AdtMessageDto"/>: inbound, the gateway reads HL7 and hands the EMR a
    /// transport-neutral shape; outbound, the EMR hands the gateway a transport-neutral shape and the
    /// gateway is the only place that knows how to write HL7. Neither side has to agree about segments,
    /// and the HL7 rendering is unit-testable without a database.
    /// </para>
    /// <para>
    /// Strings are kept as HL7 presents them (a birth date stays <c>yyyyMMdd</c>) for the same reason as
    /// the ADT contract: normalising in two places is how a date quietly shifts by a day.
    /// </para>
    /// <para>
    /// <b>Report status is an input, not a decision.</b> The caller states <see cref="ReportStatus"/>;
    /// this contract does not assert who owns it. Until that ownership is signed (decision-log item),
    /// nothing here may change a report's state — it only describes one that already exists.
    /// </para>
    /// </remarks>
    public class ResultDeliveryDto
    {
        /// <summary>The join key with the order: <c>RAD-{ImagingRequisitionId:D8}</c> unless the RIS owns numbering.</summary>
        public string AccessionNumber { get; set; }

        /// <summary>DICOM (0020,000D) of the study the result belongs to.</summary>
        public string StudyInstanceUID { get; set; }

        /// <summary>Patient identifier as the EMR holds it (PID-3 component 1 when rendered).</summary>
        public string PatientId { get; set; }

        /// <summary>Assigning authority for <see cref="PatientId"/> (PID-3 component 4).</summary>
        public string PatientIdIssuer { get; set; }

        /// <summary>Family name, plain text. The gateway escapes it into PID-5 component 1.</summary>
        /// <remarks>
        /// Plain, not pre-formatted: a value that already contained <c>^</c> would be split by the
        /// renderer, and one that contained <c>|</c> would break the frame it travels in. Escaping is
        /// the renderer's job, because it is the only side that knows the separators.
        /// </remarks>
        public string PatientFamilyName { get; set; }

        /// <summary>Given name, plain text (PID-5 component 2).</summary>
        public string PatientGivenName { get; set; }

        /// <summary>Date of birth as <c>yyyyMMdd</c>, or empty.</summary>
        public string BirthDate { get; set; }

        /// <summary>Administrative sex as HL7 spells it: <c>M</c>, <c>F</c>, <c>O</c> or <c>U</c>.</summary>
        public string Sex { get; set; }

        /// <summary>Ordering provider's family name, plain text (ORC-12 / OBR-16 component 1).</summary>
        public string OrderingProviderFamilyName { get; set; }

        /// <summary>Ordering provider's given name, plain text.</summary>
        public string OrderingProviderGivenName { get; set; }

        /// <summary>Procedure code for OBR-4 component 1.</summary>
        public string ProcedureCode { get; set; }

        /// <summary>Procedure text for OBR-4 component 2.</summary>
        public string ProcedureName { get; set; }

        /// <summary>When the observation was made — OBR-7, and the clinical time of the result.</summary>
        public DateTime ObservationDateTime { get; set; }

        /// <summary>
        /// HL7 result status: <c>F</c> final, <c>P</c> preliminary, <c>C</c> corrected. Passed through
        /// as given; the gateway refuses anything it cannot map rather than inventing a status.
        /// </summary>
        public string ReportStatus { get; set; }

        /// <summary>When the report was signed, for OBR-22 / OBX-14. Null when the caller has none.</summary>
        public DateTime? SignedOn { get; set; }

        /// <summary>Reading radiologist's family name, plain text (OBR-32 component 1).</summary>
        public string PerformerFamilyName { get; set; }

        /// <summary>Reading radiologist's given name, plain text.</summary>
        public string PerformerGivenName { get; set; }

        /// <summary>Free-text report body sections, rendered as NTE segments after the observations.</summary>
        public List<string> Notes { get; set; }

        /// <summary>Report lines rendered as OBX segments, in the order supplied.</summary>
        public List<ResultObservationDto> Observations { get; set; }
    }

    /// <summary>One report line, rendered as a single OBX segment.</summary>
    public class ResultObservationDto
    {
        /// <summary>Observation identifier for OBX-3 component 1, for example a LOINC code.</summary>
        public string Identifier { get; set; }

        /// <summary>Human-readable name for OBX-3 component 2.</summary>
        public string Text { get; set; }

        /// <summary>
        /// HL7 value type for OBX-2: <c>TX</c>, <c>ST</c>, <c>FT</c>, <c>NM</c>, <c>CE</c>.
        /// Determines whether <see cref="Value"/> is escaped as text or sent as a number.
        /// </summary>
        public string ValueType { get; set; }

        /// <summary>The value, as text. Numeric values are passed through unescaped.</summary>
        public string Value { get; set; }

        /// <summary>Units for OBX-6 (<c>mm</c>, <c>mg/dL</c>), or empty.</summary>
        public string Units { get; set; }

        /// <summary>Reference range for OBX-7, or empty.</summary>
        public string ReferenceRange { get; set; }

        /// <summary>Abnormal flag for OBX-8: <c>N</c>, <c>H</c>, <c>L</c>, <c>A</c>, or empty.</summary>
        public string AbnormalFlag { get; set; }
    }

    /// <summary>
    /// One row of <c>RAD_INT_Outbox</c> as handed to the gateway, payload included.
    /// </summary>
    /// <remarks>
    /// The payload travels as a string with a type tag rather than as a typed property, so the queue can
    /// carry a second message kind (an <c>ORM^O01</c> order, say) without a schema change or a contract
    /// version bump. The gateway owns deserialisation because it owns the rendering.
    /// </remarks>
    public class OutboxItemDto
    {
        /// <summary>Row id in <c>RAD_INT_Outbox</c>; the handle used to report an outcome.</summary>
        public long OutboxId { get; set; }

        /// <summary>Logical destination, for example <c>RIS</c> or an AE title. Routing hint, not a host.</summary>
        public string Destination { get; set; }

        /// <summary><c>ORU_R01</c> today; other kinds may be added without a schema change.</summary>
        public string PayloadType { get; set; }

        /// <summary>Serialised payload (a <see cref="ResultDeliveryDto"/> for <c>ORU_R01</c>).</summary>
        public string PayloadJson { get; set; }

        /// <summary>
        /// Dedupe key, also used as the HL7 control id so a retry looks like the same message to the
        /// receiver instead of a new result.
        /// </summary>
        public string IdempotencyKey { get; set; }

        /// <summary>Attempts made so far, so a restarted gateway resumes the count rather than restarting it.</summary>
        public int AttemptCount { get; set; }

        /// <summary>Earliest UTC time the row may be attempted again.</summary>
        public DateTime NextAttemptOn { get; set; }
    }

    /// <summary>
    /// What the gateway did with one outbox row. Reported back so the EMR, not the gateway, keeps the
    /// delivery state of record.
    /// </summary>
    public class OutboxOutcomeDto
    {
        /// <summary>Row the outcome refers to.</summary>
        public long OutboxId { get; set; }

        /// <summary>
        /// <c>SENT</c> (peer answered AA), <c>RETRY</c> (no answer, transport failure, or AE) or
        /// <c>DEAD_LETTER</c> (retries exhausted — needs a human).
        /// </summary>
        public string State { get; set; }

        /// <summary>MSA-1 from the peer's acknowledgement, when there was one.</summary>
        public string AckCode { get; set; }

        /// <summary>Why it failed. Segment and field names only — never patient data.</summary>
        public string Error { get; set; }
    }

    /// <summary>The stored state after an outcome was applied.</summary>
    public class OutboxOutcomeResultDto
    {
        /// <summary>Row id.</summary>
        public long OutboxId { get; set; }

        /// <summary>State now stored: <c>PENDING</c>, <c>SENT</c> or <c>DEAD_LETTER</c>.</summary>
        public string State { get; set; }

        /// <summary>Attempts recorded against the row.</summary>
        public int AttemptCount { get; set; }

        /// <summary>Next UTC attempt time; null once the row is terminal.</summary>
        public DateTime? NextAttemptOn { get; set; }

        /// <summary>Plain description of what was stored, including when nothing changed.</summary>
        public string Message { get; set; }
    }

    /// <summary>Result of queueing a result for delivery.</summary>
    public class OutboxEnqueueResultDto
    {
        /// <summary>Row id, new or existing.</summary>
        public long OutboxId { get; set; }

        /// <summary>True when the idempotency key was already queued, so nothing new was written.</summary>
        public bool Duplicate { get; set; }

        /// <summary>State of the row after the call.</summary>
        public string State { get; set; }

        /// <summary>Plain description, including the idempotency key used.</summary>
        public string Message { get; set; }
    }
}
