using System;

namespace DanpheEMR.Contracts.Radiology
{
    /// <summary>
    /// An external result the gateway has parsed from an <c>ORU^R01</c> and wants the EMR to record.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The third leg of the same seam: ADT in, results out, results in. The gateway is the only component
    /// that reads HL7, so the EMR receives a result body and a status, never a message.
    /// </para>
    /// <para>
    /// Text only. A PDF attachment is deliberately not modelled here: storing one forces a decision about
    /// where it lives (PACS secondary capture or the EMR file store) that has not been taken, and a
    /// half-answer would put binary blobs in a column nobody has agreed to own.
    /// </para>
    /// </remarks>
    public class ReportIntakeDto
    {
        /// <summary>Order this result answers, as <c>RAD-{ImagingRequisitionId:D8}</c>.</summary>
        public string AccessionNumber { get; set; }

        /// <summary>DICOM (0020,000D) of the study the result describes, when the sender included it.</summary>
        public string StudyInstanceUID { get; set; }

        /// <summary><c>F</c>, <c>P</c> or <c>C</c> as asserted by the RIS. Never inferred.</summary>
        public string ReportStatus { get; set; }

        /// <summary>The report body, plain text, exactly as the RIS wrote it.</summary>
        public string ReportText { get; set; }

        /// <summary>When the RIS signed it, if it said so.</summary>
        public DateTime? SignedOn { get; set; }

        /// <summary>
        /// MSH-10 of the message this came from. The dedupe key: a retried ORU carries the same control id
        /// and must not become a second revision, while a corrected result carries a new one and must.
        /// </summary>
        public string SourceControlId { get; set; }

        /// <summary>MSH-3, kept so an operator can tell which system a revision came from.</summary>
        public string SourceApplication { get; set; }

        /// <summary>MSH-4.</summary>
        public string SourceFacility { get; set; }
    }

    /// <summary>What the EMR did with an intake request.</summary>
    public class ReportIntakeResultDto
    {
        /// <summary>Row written, or the existing row when the control id had already been seen.</summary>
        public long InboundReportId { get; set; }

        /// <summary>Order the revision was filed against.</summary>
        public int ImagingRequisitionId { get; set; }

        /// <summary>Revision number within the order, starting at 1.</summary>
        public int RevisionNumber { get; set; }

        /// <summary>True when this control id had already been recorded, so nothing was written.</summary>
        public bool Duplicate { get; set; }

        /// <summary>Stored status, for the caller's log.</summary>
        public string Status { get; set; }

        /// <summary>Human-readable result, including whether the legacy report row was touched.</summary>
        public string Message { get; set; }
    }
}
