using System;

namespace DanpheEMR.Contracts.Radiology
{
    /// <summary>
    /// A message this gateway refused and kept, so that a NAK is something an operator can replay rather
    /// than only read about.
    /// </summary>
    /// <remarks>
    /// The payload is not carried here. <see cref="PayloadRef"/> points at the staged file, because a
    /// refused HL7 message contains full demographics and the integration tables deliberately hold
    /// references, not bodies.
    /// </remarks>
    public class DeadLetterDto
    {
        public long DeadLetterId { get; set; }

        /// <summary>Where it came from: the peer address, or the queue name.</summary>
        public string Source { get; set; }

        /// <summary>Relative path of the stored message.</summary>
        public string PayloadRef { get; set; }

        /// <summary>Why it was refused. Never contains patient data.</summary>
        public string Reason { get; set; }

        public DateTime FirstFailedOn { get; set; }

        public DateTime? ReplayedOn { get; set; }

        public string ReplayedBy { get; set; }
    }

    /// <summary>Result of parking or replaying one message.</summary>
    public class DeadLetterResultDto
    {
        public long DeadLetterId { get; set; }

        /// <summary>True when a replay was recorded, false when the row was already replayed.</summary>
        public bool Replayed { get; set; }

        /// <summary>Human-readable outcome.</summary>
        public string Message { get; set; }
    }
}
