using System;

namespace DanpheEMR.Contracts.Radiology
{
    /// <summary>
    /// One inbound ADT message as the gateway read it off the wire.
    /// </summary>
    /// <remarks>
    /// Transport-neutral on purpose: the gateway maps HL7 v2 segments into this shape and the EMR decides
    /// what may be done with it. Fields are kept exactly as received (an HL7 date stays <c>yyyyMMdd</c>)
    /// because normalising in two places is how a birth date quietly shifts by a day.
    /// </remarks>
    public class AdtMessageDto
    {
        /// <summary>MSH-10. The dedupe key: a retransmission carries the same value.</summary>
        public string ControlId { get; set; }

        /// <summary>Message code and trigger, for example <c>ADT^A08</c>.</summary>
        public string MessageType { get; set; }

        /// <summary>MSH-12 as received (<c>2.5.1</c>, or <c>2.5</c> from a laxer sender).</summary>
        public string VersionId { get; set; }

        /// <summary>MSH-3, the sending application.</summary>
        public string SendingApplication { get; set; }

        /// <summary>MSH-4, the sending facility.</summary>
        public string SendingFacility { get; set; }

        /// <summary>PID-3 component 1: the patient identifier as the sender knows it.</summary>
        public string PatientId { get; set; }

        /// <summary>PID-3 assigning authority, when the sender supplies one.</summary>
        public string PatientIdIssuer { get; set; }

        /// <summary>PID-5 as received, components joined by <c>^</c>.</summary>
        public string PatientName { get; set; }

        /// <summary>PID-7 as received.</summary>
        public string BirthDate { get; set; }

        /// <summary>PID-8 as received.</summary>
        public string Sex { get; set; }

        /// <summary>UTC time the gateway received it (not the message's own EVN timestamp).</summary>
        public DateTime ReceivedOn { get; set; }

        /// <summary>Where the gateway staged the raw message, for audit and replay.</summary>
        public string PayloadRef { get; set; }
    }

    /// <summary>
    /// What the EMR did with an inbound ADT message.
    /// </summary>
    /// <remarks>
    /// <see cref="Accepted"/> means the message is recorded and safe for the sender to forget. It does
    /// **not** mean demographics were changed: applying an ADT update to <c>PAT_Patient</c> requires a
    /// signed decision on which system owns demographics, and until that exists nothing is overwritten.
    /// </remarks>
    public class AdtResultDto
    {
        /// <summary>True when the message was recorded (or was already recorded).</summary>
        public bool Accepted { get; set; }

        /// <summary>True when the control id was already present, so nothing new was written.</summary>
        public bool Duplicate { get; set; }

        /// <summary>Row id in <c>RAD_INT_MessageLog</c>, when a row exists.</summary>
        public long? MessageLogId { get; set; }

        /// <summary><c>RECEIVED</c>, <c>PROCESSED</c> or <c>FAILED</c>.</summary>
        public string Status { get; set; }

        /// <summary>Plain description of what was and was not done.</summary>
        public string Message { get; set; }
    }
}
