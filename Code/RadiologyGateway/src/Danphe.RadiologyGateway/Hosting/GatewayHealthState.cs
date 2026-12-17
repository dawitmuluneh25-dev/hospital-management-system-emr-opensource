using DanpheEMR.Contracts.Radiology;

namespace Danphe.RadiologyGateway.Hosting;

/// <summary>
/// In-memory view of the last EMR probe, served on <c>/health</c> and <c>/metrics</c>.
/// </summary>
/// <remarks>
/// Deliberately memory-only: health is a liveness signal, not a record. Anything that must survive
/// a restart belongs in <c>RAD_INT_MessageLog</c>, not here.
/// </remarks>
public sealed class GatewayHealthState
{
    private readonly object _sync = new();
    private IntegrationHealthDto? _lastHealth;

    /// <summary>Creates the state with the start timestamp.</summary>
    public GatewayHealthState(TimeProvider timeProvider)
    {
        StartedUtc = timeProvider.GetUtcNow();
    }

    /// <summary>Process start time (UTC).</summary>
    public DateTimeOffset StartedUtc { get; }

    /// <summary>UTC time of the last probe attempt.</summary>
    public DateTimeOffset? LastProbeUtc { get; private set; }

    /// <summary>UTC time of the last successful probe.</summary>
    public DateTimeOffset? LastSuccessUtc { get; private set; }

    /// <summary>Message of the last failure (no PHI), or null.</summary>
    public string? LastError { get; private set; }

    /// <summary>UTC time of the last failure, or null.</summary>
    public DateTimeOffset? LastErrorUtc { get; private set; }

    /// <summary>Consecutive failures; reset to 0 on success.</summary>
    public int ConsecutiveFailures { get; private set; }

    /// <summary>Total probes attempted since start.</summary>
    public long ProbeCount { get; private set; }

    /// <summary>Total probes that failed since start.</summary>
    public long FailureCount { get; private set; }

    /// <summary>Last health snapshot the EMR returned, for the backlog gauges.</summary>
    public IntegrationHealthDto? LastHealth
    {
        get
        {
            lock (_sync)
            {
                return _lastHealth;
            }
        }
    }

    /// <summary>Records a successful probe.</summary>
    public void RecordSuccess(DateTimeOffset at, IntegrationHealthDto health)
    {
        lock (_sync)
        {
            ProbeCount++;
            LastProbeUtc = at;
            LastSuccessUtc = at;
            ConsecutiveFailures = 0;
            _lastHealth = health;
        }
    }

    /// <summary>Records a failed probe.</summary>
    public void RecordFailure(DateTimeOffset at, string error)
    {
        lock (_sync)
        {
            ProbeCount++;
            FailureCount++;
            LastProbeUtc = at;
            LastErrorUtc = at;
            LastError = error;
            ConsecutiveFailures++;
        }
    }
}
