namespace Danphe.RadiologyGateway.Hl7;

/// <summary>Counters and last-error state for outbound result delivery, surfaced on <c>/health</c>.</summary>
public sealed class ResultDeliveryState
{
    private long _sent;
    private long _failures;
    private long _deadLettered;
    private long _polls;

    /// <summary>True once the loop has started with a valid configuration.</summary>
    public bool Running { get; set; }

    /// <summary>Peer the loop is delivering to, for the operator.</summary>
    public string Target { get; set; } = string.Empty;

    /// <summary>Results the peer acknowledged with <c>AA</c>.</summary>
    public long Sent => Interlocked.Read(ref _sent);

    /// <summary>Attempts that did not result in a delivery; each one leaves the row queued.</summary>
    public long Failures => Interlocked.Read(ref _failures);

    /// <summary>Rows parked because retries were exhausted, or because the payload could not be sent at all.</summary>
    public long DeadLettered => Interlocked.Read(ref _deadLettered);

    /// <summary>Outbox polls completed.</summary>
    public long Polls => Interlocked.Read(ref _polls);

    /// <summary>UTC time of the most recent acknowledged delivery.</summary>
    public DateTime? LastSuccessUtc { get; set; }

    /// <summary>Most recent failure, for the operator.</summary>
    public string? LastError { get; set; }

    internal void RecordSent()
    {
        Interlocked.Increment(ref _sent);
        LastSuccessUtc = DateTime.UtcNow;
    }

    internal void RecordFailure(string reason)
    {
        Interlocked.Increment(ref _failures);
        LastError = reason;
    }

    internal void RecordDeadLettered()
    {
        Interlocked.Increment(ref _deadLettered);
    }

    internal void RecordPoll()
    {
        Interlocked.Increment(ref _polls);
    }
}
