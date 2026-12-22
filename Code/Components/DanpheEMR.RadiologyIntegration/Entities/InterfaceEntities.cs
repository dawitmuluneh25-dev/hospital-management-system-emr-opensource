using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Audit.EntityFramework;

namespace DanpheEMR.RadiologyIntegration.Entities
{
    /// <summary>
    /// Inbound/outbound interface log — the inbox (<c>RAD_INT_MessageLog</c>).
    /// </summary>
    /// <remarks>
    /// Durability rule: the row is written <em>before</em> the message is processed, and the DICOM
    /// or MLLP acknowledgement is only sent after the commit. The row carries metadata and a
    /// <see cref="PayloadRef"/>, never the message body: HL7 payloads contain full demographics.
    /// </remarks>
    [Table("RAD_INT_MessageLog")]
    public class RadiologyIntegrationMessageLog
    {
        /// <summary>Surrogate key.</summary>
        [Key]
        public long MessageLogId { get; set; }

        /// <summary><c>IN</c> or <c>OUT</c>.</summary>
        [Required]
        [StringLength(8)]
        public string Direction { get; set; }

        /// <summary><c>DIMSE</c>, <c>DICOMWEB</c> or <c>HL7v2</c>.</summary>
        [Required]
        [StringLength(16)]
        public string Protocol { get; set; }

        /// <summary>Message type, for example <c>C-STORE</c>, <c>ORU^R01</c>, <c>ADT^A08</c>.</summary>
        [StringLength(32)]
        public string MessageType { get; set; }

        /// <summary>Dedupe key: <c>MSH-10</c> for HL7, SOP instance UID for DICOM.</summary>
        [StringLength(128)]
        public string ControlId { get; set; }

        /// <summary>Accession the message relates to, when known (never logged unhashed).</summary>
        [StringLength(32)]
        public string AccessionNumber { get; set; }

        /// <summary>Pointer to the encrypted/ACL-restricted payload store; never the payload itself.</summary>
        [StringLength(512)]
        public string PayloadRef { get; set; }

        /// <summary><c>RECEIVED</c>, <c>PROCESSED</c>, <c>FAILED</c>, <c>DEAD_LETTER</c>.</summary>
        [Required]
        [StringLength(16)]
        public string Status { get; set; }

        /// <summary>Delivery attempts so far.</summary>
        public int AttemptCount { get; set; }

        /// <summary>UTC time the message was first seen.</summary>
        [Column(TypeName = "datetime2")]
        public DateTime FirstSeenOn { get; set; }

        /// <summary>UTC time of the last attempt.</summary>
        [Column(TypeName = "datetime2")]
        public DateTime? LastAttemptOn { get; set; }

        /// <summary>Last failure text (no PHI — segment/field names and error codes only).</summary>
        [StringLength(1024)]
        public string ErrorText { get; set; }

        /// <summary>Employee id of the last change, or 0 for a machine caller.</summary>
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
    /// Durable outbound queue (<c>RAD_INT_Outbox</c>): at-least-once delivery with a unique
    /// idempotency key and exponential backoff (1 min → 1 h, capped at 24 h).
    /// </summary>
    [Table("RAD_INT_Outbox")]
    public class RadiologyIntegrationOutbox
    {
        /// <summary>Surrogate key.</summary>
        [Key]
        public long OutboxId { get; set; }

        /// <summary>Logical destination, for example an AE title or <c>EMR</c>.</summary>
        [Required]
        [StringLength(128)]
        public string Destination { get; set; }

        /// <summary>Payload kind, for example <c>ORM_O01</c>, <c>STOW_RS</c>.</summary>
        [Required]
        [StringLength(32)]
        public string PayloadType { get; set; }

        /// <summary>Serialised payload. Contains no pixel data.</summary>
        public string PayloadJson { get; set; }

        /// <summary>Unique dedupe key (<c>{StudyUID}:{SopUID}</c> or <c>{ControlId}</c>).</summary>
        [Required]
        [StringLength(200)]
        public string IdempotencyKey { get; set; }

        /// <summary>UTC time of the next attempt.</summary>
        [Column(TypeName = "datetime2")]
        public DateTime NextAttemptOn { get; set; }

        /// <summary>Delivery attempts so far.</summary>
        public int AttemptCount { get; set; }

        /// <summary><c>PENDING</c>, <c>SENDING</c>, <c>SENT</c> or <c>DEAD_LETTER</c>.</summary>
        [Required]
        [StringLength(16)]
        public string State { get; set; }

        /// <summary>Last failure text (no PHI).</summary>
        [StringLength(1024)]
        public string LastError { get; set; }

        /// <summary>Employee id of the last change, or 0 for a machine caller.</summary>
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
    /// State transition per requisition (<c>RAD_INT_WorkflowEvent</c>). Also the ATNA-style trail
    /// for "study linked/unlinked" and "viewer token issued" (plan §9.5).
    /// </summary>
    [Table("RAD_INT_WorkflowEvent")]
    public class RadiologyIntegrationWorkflowEvent
    {
        /// <summary>Surrogate key.</summary>
        [Key]
        public long EventId { get; set; }

        /// <summary>Requisition the event belongs to.</summary>
        public int ImagingRequisitionId { get; set; }

        /// <summary>State before the transition; null for the first event.</summary>
        [StringLength(32)]
        public string FromState { get; set; }

        /// <summary>State after the transition.</summary>
        [Required]
        [StringLength(32)]
        public string ToState { get; set; }

        /// <summary>Who caused it (user name, service name or <c>SYSTEM</c>).</summary>
        [StringLength(128)]
        public string Actor { get; set; }

        /// <summary><c>USER</c>, <c>SYSTEM</c> or <c>INTERFACE</c>.</summary>
        [Required]
        [StringLength(16)]
        public string ActorType { get; set; }

        /// <summary>UTC occurrence time.</summary>
        [Column(TypeName = "datetime2")]
        public DateTime OccurredOn { get; set; }

        /// <summary>Free-text detail; never patient demographics.</summary>
        [StringLength(1024)]
        public string Detail { get; set; }
    }

    /// <summary>
    /// Short-lived, study-scoped viewer access (<c>RAD_INT_ViewerToken</c>).
    /// </summary>
    /// <remarks>
    /// Issued by the EMR, validated by the gateway for signature, expiry and study scope. The row is
    /// the attribution record, which is why issuance is audited.
    /// <para>
    /// <b>Not single use, and not revocable.</b> Both were once intended: a redemption call was to
    /// consume the token on first presentation, and this row was to be consulted to honour a
    /// revocation. Neither reached the running system — the redemption call had no caller and the
    /// gateway never reads this table — and the redemption path has been deleted rather than left in
    /// place looking like a guarantee. A viewer token is a bearer credential for one study, valid
    /// until <see cref="ExpiresOn"/>, and it can be presented as often as the viewer needs inside that
    /// window. Revoking one today means shortening its lifetime before issue, not deleting the row.
    /// </para>
    /// <para>
    /// The reason single use was abandoned rather than implemented: one page load of the viewer costs
    /// four reads with the same token (metadata, series, instances, one rendered frame) plus one per
    /// image clicked, so a token that died on first use would break the page it exists to serve.
    /// </para>
    /// </remarks>
    [Table("RAD_INT_ViewerToken")]
    public class RadiologyIntegrationViewerToken
    {
        /// <summary>Surrogate key.</summary>
        [Key]
        public long TokenId { get; set; }

        /// <summary>JWT id (<c>jti</c>) — the lookup key for tracing an issued token back to its row.</summary>
        public Guid Jti { get; set; }

        /// <summary>User the token was issued to.</summary>
        public int UserId { get; set; }

        /// <summary>Study the token is bound to. A token for study A cannot read study B.</summary>
        [Required]
        [StringLength(64)]
        public string StudyInstanceUID { get; set; }

        /// <summary>UTC issue time.</summary>
        [Column(TypeName = "datetime2")]
        public DateTime IssuedOn { get; set; }

        /// <summary>UTC expiry (≈5 minutes).</summary>
        [Column(TypeName = "datetime2")]
        public DateTime ExpiresOn { get; set; }

        /// <summary>
        /// Reserved and always null. The column survives from the abandoned single-use design; nothing
        /// writes it, because nothing consumes a token. Kept so an existing database does not need a
        /// migration to drop a nullable column that costs nothing.
        /// </summary>
        [Column(TypeName = "datetime2")]
        public DateTime? ConsumedOn { get; set; }

        /// <summary>Client IP that received the token, for attribution.</summary>
        [StringLength(64)]
        public string IssuerIp { get; set; }

        /// <summary>Employee id of the last change.</summary>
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
    /// PACS/RIS/modality registry (<c>RAD_INT_Endpoint</c>). Endpoints are data, not configuration:
    /// changeable without a deploy and auditable.
    /// </summary>
    [Table("RAD_INT_Endpoint")]
    public class RadiologyIntegrationEndpoint
    {
        /// <summary>Surrogate key.</summary>
        [Key]
        public int EndpointId { get; set; }

        /// <summary>Display name.</summary>
        [Required]
        [StringLength(128)]
        public string Name { get; set; }

        /// <summary><c>PACS</c>, <c>RIS</c> or <c>MODALITY</c>.</summary>
        [Required]
        [StringLength(16)]
        public string Kind { get; set; }

        /// <summary>DICOM AE title, when the endpoint speaks DIMSE.</summary>
        [StringLength(16)]
        public string AeTitle { get; set; }

        /// <summary>Host name or IP.</summary>
        [StringLength(128)]
        public string Host { get; set; }

        /// <summary>TCP port.</summary>
        public int? Port { get; set; }

        /// <summary>True when TLS is required for this endpoint.</summary>
        public bool UseTls { get; set; }

        /// <summary>False disables routing to the endpoint without deleting it.</summary>
        public bool IsActive { get; set; }

        /// <summary>Modality-type → endpoint routing expression, evaluated by the gateway.</summary>
        [StringLength(512)]
        public string RoutingRule { get; set; }

        /// <summary>Employee id of the last change, or 0 for a machine caller.</summary>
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
    /// Poison message parked for operator replay (<c>RAD_INT_DeadLetter</c>). Protocol-level
    /// rejections land here instead of being retried forever.
    /// </summary>
    [Table("RAD_INT_DeadLetter")]
    public class RadiologyIntegrationDeadLetter
    {
        /// <summary>Surrogate key.</summary>
        [Key]
        public long DeadLetterId { get; set; }

        /// <summary>Origin of the message, for example a queue name or AE title.</summary>
        [Required]
        [StringLength(64)]
        public string Source { get; set; }

        /// <summary>Pointer to the stored payload (encrypted / ACL-restricted).</summary>
        [StringLength(512)]
        public string PayloadRef { get; set; }

        /// <summary>Why it was parked (error code and segment/field, no PHI).</summary>
        [StringLength(1024)]
        public string Reason { get; set; }

        /// <summary>UTC time of the first permanent failure.</summary>
        [Column(TypeName = "datetime2")]
        public DateTime FirstFailedOn { get; set; }

        /// <summary>UTC time an operator replayed it, when they did.</summary>
        [Column(TypeName = "datetime2")]
        public DateTime? ReplayedOn { get; set; }

        /// <summary>Operator who replayed it (audited).</summary>
        [StringLength(128)]
        public string ReplayedBy { get; set; }

        /// <summary>Employee id of the last change.</summary>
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
