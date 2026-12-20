using System;
using System.ComponentModel.DataAnnotations;

namespace DanpheEMR.RadiologyIntegration.Entities
{
    /// <summary>
    /// One received revision of an external result, filed against an imaging requisition.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This table exists because <c>RAD_PatientImagingReport</c> cannot hold revisions: its key is a
    /// foreign key to the requisition, so it is one report per order by construction. Since a corrected
    /// result must not overwrite a signed one, and altering a legacy table is out of scope, revisions live
    /// here and the legacy row stays the current view of the report.
    /// </para>
    /// <para>
    /// Nothing in this table is projected into the legacy report screen yet. Recording and showing are
    /// separate changes; see the Phase 4 closure decision.
    /// </para>
    /// </remarks>
    public class RadiologyInboundReport
    {
        [Key]
        public long InboundReportId { get; set; }

        /// <summary>Order the result answers. Resolved from the accession, never guessed.</summary>
        public int ImagingRequisitionId { get; set; }

        /// <summary>Accession exactly as the RIS sent it, which may not be our format.</summary>
        public string AccessionNumber { get; set; }

        /// <summary>DICOM (0020,000D), when the message carried one.</summary>
        public string StudyInstanceUID { get; set; }

        /// <summary><c>F</c>, <c>P</c> or <c>C</c>, as asserted by the sender.</summary>
        public string ReportStatus { get; set; }

        /// <summary>The report body. Text only; no binary attachment is stored.</summary>
        public string ReportText { get; set; }

        public DateTime? SignedOn { get; set; }

        /// <summary>
        /// MSH-10 of the message this revision came from. Unique in the DDL, which is what makes a
        /// retried ORU idempotent and a corrected one a new row rather than an overwrite.
        /// </summary>
        public string SourceControlId { get; set; }

        public string SourceApplication { get; set; }

        public string SourceFacility { get; set; }

        /// <summary>1-based position of this revision within the order.</summary>
        public int RevisionNumber { get; set; }

        public DateTime ReceivedOn { get; set; }

        public int? CreatedBy { get; set; }
    }
}
