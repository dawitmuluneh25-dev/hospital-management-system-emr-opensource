using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Audit.EntityFramework;

namespace DanpheEMR.RadiologyIntegration.Entities
{
    /// <summary>
    /// Local index of every study the enterprise knows about (<c>RAD_INT_Study</c>).
    /// </summary>
    /// <remarks>
    /// Metadata only: this table never holds pixel data (plan §7.3). <c>StorageBackend</c> tells a
    /// caller which viewer may open the study, so a user never lands on a broken viewer during
    /// legacy coexistence.
    /// </remarks>
    [AuditInclude]
    [Table("RAD_INT_Study")]
    public class RadiologyIntegrationStudy
    {
        /// <summary>Surrogate key.</summary>
        [Key]
        public int StudyIndexId { get; set; }

        /// <summary>DICOM (0020,000D). Unique — the idempotency key of study registration.</summary>
        [Required]
        [StringLength(64)]
        public string StudyInstanceUID { get; set; }

        /// <summary>DICOM (0008,0050), either derived (<c>RAD-{id:D8}</c>) or received verbatim.</summary>
        [StringLength(32)]
        public string AccessionNumber { get; set; }

        /// <summary>Hospital patient code. Null only while the study is unmatched.</summary>
        [StringLength(32)]
        public string PatientId { get; set; }

        /// <summary>Issuer of <see cref="PatientId"/> (hospital code), so the pair is unambiguous.</summary>
        [StringLength(64)]
        public string PatientIdIssuer { get; set; }

        /// <summary>Visit correlation, when known.</summary>
        public int? PatientVisitId { get; set; }

        /// <summary>Requisition this study fulfils, when linked.</summary>
        public int? ImagingRequisitionId { get; set; }

        /// <summary>Study date exactly as the modality sent it (DICOM DA is local by convention).</summary>
        [Column(TypeName = "datetime2")]
        public DateTime? StudyDate { get; set; }

        /// <summary>Same instant normalised to UTC, so queries never have to guess a zone.</summary>
        [Column(TypeName = "datetime2")]
        public DateTime? StudyDateUtc { get; set; }

        /// <summary>DICOM (0008,0060).</summary>
        [StringLength(16)]
        public string Modality { get; set; }

        /// <summary>DICOM (0008,1030).</summary>
        [StringLength(256)]
        public string StudyDescription { get; set; }

        /// <summary>Series accepted for this study.</summary>
        public int? SeriesCount { get; set; }

        /// <summary>Instances accepted for this study.</summary>
        public int? InstanceCount { get; set; }

        /// <summary><c>PACS</c>, <c>LOCAL</c> or <c>LEGACY_DB</c> (see RadiologyConstants).</summary>
        [Required]
        [StringLength(16)]
        public string StorageBackend { get; set; }

        /// <summary>AE title of the archiving PACS; empty while the study is only staged.</summary>
        [StringLength(16)]
        public string PacsAeTitle { get; set; }

        /// <summary>False means "received, not archived" — the forwarder retries it.</summary>
        public bool IsAvailable { get; set; }

        /// <summary>UTC time of the last successful reconciliation with the PACS.</summary>
        [Column(TypeName = "datetime2")]
        public DateTime? LastSyncedOn { get; set; }

        /// <summary>Employee id that created the row, or 0 for a machine caller.</summary>
        public int? CreatedBy { get; set; }

        /// <summary>UTC creation time.</summary>
        [Column(TypeName = "datetime2")]
        public DateTime? CreatedOn { get; set; }

        /// <summary>Employee id of the last change, or 0 for a machine caller.</summary>
        public int? ModifiedBy { get; set; }

        /// <summary>UTC time of the last change.</summary>
        [Column(TypeName = "datetime2")]
        public DateTime? ModifiedOn { get; set; }
    }

    /// <summary>
    /// Provenance of a study↔requisition/report link (<c>RAD_INT_StudyLink</c>).
    /// </summary>
    /// <remarks>
    /// Every link says <em>how</em> it was made. A manual link is reviewable; a wrong-patient link
    /// is worse than an unmatched study, so provenance is not optional.
    /// </remarks>
    [AuditInclude]
    [Table("RAD_INT_StudyLink")]
    public class RadiologyIntegrationStudyLink
    {
        /// <summary>Surrogate key.</summary>
        [Key]
        public int StudyLinkId { get; set; }

        /// <summary>Index row being linked.</summary>
        public int StudyIndexId { get; set; }

        /// <summary>Requisition the study fulfils, when linked to an order.</summary>
        public int? ImagingRequisitionId { get; set; }

        /// <summary>Report the study belongs to, when linked to a report.</summary>
        public int? ImagingReportId { get; set; }

        /// <summary><c>MWL</c>, <c>ACCESSION</c> or <c>MANUAL</c>.</summary>
        [Required]
        [StringLength(16)]
        public string LinkSource { get; set; }

        /// <summary>Employee id that created the link, or 0 for a machine caller.</summary>
        public int? CreatedBy { get; set; }

        /// <summary>UTC creation time.</summary>
        [Column(TypeName = "datetime2")]
        public DateTime? CreatedOn { get; set; }

        /// <summary>Employee id of the last change.</summary>
        public int? ModifiedBy { get; set; }

        /// <summary>UTC time of the last change.</summary>
        [Column(TypeName = "datetime2")]
        public DateTime? ModifiedOn { get; set; }
    }

    /// <summary>
    /// A study that could not be matched to a patient/order (<c>RAD_INT_UnmatchedStudy</c>).
    /// </summary>
    /// <remarks>
    /// The images are clinically real, so they are still archived; only the <em>link</em> is missing.
    /// Raw values are preserved verbatim so a human can resolve it without re-querying the modality.
    /// </remarks>
    [AuditInclude]
    [Table("RAD_INT_UnmatchedStudy")]
    public class RadiologyIntegrationUnmatchedStudy
    {
        /// <summary>Surrogate key.</summary>
        [Key]
        public int UnmatchedId { get; set; }

        /// <summary>UID of the orphaned study.</summary>
        [Required]
        [StringLength(64)]
        public string StudyInstanceUID { get; set; }

        /// <summary>Patient id exactly as received.</summary>
        [StringLength(64)]
        public string PatientIdRaw { get; set; }

        /// <summary>Patient name exactly as received; this column is PHI and is never logged.</summary>
        [StringLength(256)]
        public string PatientNameRaw { get; set; }

        /// <summary>Accession exactly as received.</summary>
        [StringLength(64)]
        public string AccessionRaw { get; set; }

        /// <summary>Machine-readable reason (<c>NO_PATIENT_ID</c>, <c>NO_ORDER</c>, …).</summary>
        [StringLength(64)]
        public string Reason { get; set; }

        /// <summary>UTC time the study arrived.</summary>
        [Column(TypeName = "datetime2")]
        public DateTime ReceivedOn { get; set; }

        /// <summary>Index row created when a human resolved the entry; null while open.</summary>
        public int? ResolvedStudyIndexId { get; set; }

        /// <summary>Employee id that opened the entry, or 0 for a machine caller.</summary>
        public int? CreatedBy { get; set; }

        /// <summary>UTC creation time.</summary>
        [Column(TypeName = "datetime2")]
        public DateTime? CreatedOn { get; set; }

        /// <summary>Employee id of the last change.</summary>
        public int? ModifiedBy { get; set; }

        /// <summary>UTC time of the last change.</summary>
        [Column(TypeName = "datetime2")]
        public DateTime? ModifiedOn { get; set; }
    }
}
