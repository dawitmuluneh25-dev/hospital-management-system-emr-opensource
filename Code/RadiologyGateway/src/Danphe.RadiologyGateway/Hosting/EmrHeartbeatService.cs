using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Emr;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Hosting;

/// <summary>
/// Periodically calls the EMR integration health endpoint, which proves three things at once:
/// the service token authenticates, the EMR integration tables are reachable, and the flags in
/// effect are known to the gateway.
/// </summary>
/// <remarks>
/// <para>
/// Phase 1 has no queue to drain yet, so the heartbeat <em>is</em> the phase-1 workload. It exits
/// the phase-gate question "does the gateway authenticate and read the index?" with evidence
/// instead of a claim.
/// </para>
/// <para>
/// Backoff is bounded (interval × 1, 2, 4 … capped at 5 minutes) so a stopped EMR does not produce
/// a log flood, and it does not stop retrying: an EMR outage is expected to end.
/// </para>
/// </remarks>
public sealed class EmrHeartbeatService : BackgroundService
{
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(5);

    private readonly EmrIntegrationClient _client;
    private readonly GatewayHealthState _state;
    private readonly GatewayOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<EmrHeartbeatService> _logger;

    /// <summary>Creates the service.</summary>
    public EmrHeartbeatService(
        EmrIntegrationClient client,
        GatewayHealthState state,
        IOptions<GatewayOptions> options,
        TimeProvider timeProvider,
        ILogger<EmrHeartbeatService> logger)
    {
        _client = client;
        _state = state;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        TimeSpan interval = TimeSpan.FromSeconds(_options.Emr.HeartbeatSeconds);

        _logger.LogInformation(
            "Radiology gateway started as {ServiceName}; probing {BaseUrl} every {IntervalSeconds}s.",
            _options.ServiceName,
            _options.Emr.BaseUrl,
            _options.Emr.HeartbeatSeconds);

        // First probe immediately: an operator restarting the service should not wait a full period
        // to learn whether configuration is right.
        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan delay = interval;

            try
            {
                var health = await _client.GetHealthAsync(stoppingToken).ConfigureAwait(false);
                _state.RecordSuccess(_timeProvider.GetUtcNow(), health);

                _logger.LogInformation(
                    "EMR integration reachable. Enabled={Enabled} Studies={StudyCount} Unmatched={UnmatchedCount} OutboxPending={OutboxPending} Notes={Notes}",
                    health.IntegrationEnabled,
                    health.StudyCount,
                    health.UnmatchedCount,
                    health.OutboxPendingCount,
                    health.Notes.Count);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (EmrIntegrationException ex)
            {
                _state.RecordFailure(_timeProvider.GetUtcNow(), ex.Message);

                delay = Backoff(interval, _state.ConsecutiveFailures);

                _logger.LogWarning(
                    "EMR integration probe failed ({StatusCode}, transient={IsTransient}, correlation {CorrelationId}): {Message}. Next attempt in {DelaySeconds}s.",
                    (int)ex.StatusCode,
                    ex.IsTransient,
                    ex.CorrelationId,
                    ex.Message,
                    (int)delay.TotalSeconds);
            }
            catch (Exception ex)
            {
                _state.RecordFailure(_timeProvider.GetUtcNow(), ex.GetType().Name);
                delay = Backoff(interval, _state.ConsecutiveFailures);

                _logger.LogError(ex, "Unexpected failure in the EMR heartbeat. Next attempt in {DelaySeconds}s.",
                    (int)delay.TotalSeconds);
            }

            try
            {
                await Task.Delay(delay, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("Radiology gateway heartbeat stopped.");
    }

    private static TimeSpan Backoff(TimeSpan interval, int consecutiveFailures)
    {
        if (consecutiveFailures <= 1)
        {
            return interval;
        }

        double factor = Math.Pow(2, Math.Min(consecutiveFailures - 1, 6));
        TimeSpan candidate = TimeSpan.FromSeconds(interval.TotalSeconds * factor);
        return candidate > MaxBackoff ? MaxBackoff : candidate;
    }
}
