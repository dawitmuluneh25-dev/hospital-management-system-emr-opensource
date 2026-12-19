using Danphe.RadiologyGateway.Configuration;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>
/// Drains the outbound queue: forwards staged instances to the archive, backs off on failure, and
/// dead-letters anything that has exhausted its attempts.
/// </summary>
/// <remarks>
/// <para>
/// Retries stop at the first failure in a pass. If the archive is unreachable, every item would fail
/// identically, and hammering it once per queued instance turns a network outage into a log flood.
/// Each item keeps its own backoff, so a single pass failing does not push the whole queue's next
/// attempt out — only the items actually tried.
/// </para>
/// <para>
/// Nothing here deletes pixels. A dead-lettered study keeps its instance file and gains a marker, so
/// recovery is an operator re-queue rather than a restore from backup.
/// </para>
/// </remarks>
internal sealed class DicomForwardService : BackgroundService
{
    private readonly IOptions<GatewayOptions> _options;
    private readonly DicomForwardQueue _queue;
    private readonly DicomForwarder _forwarder;
    private readonly DicomForwardState _state;
    private readonly TimeProvider _clock;
    private readonly ILogger<DicomForwardService> _logger;

    public DicomForwardService(
        IOptions<GatewayOptions> options,
        DicomForwardQueue queue,
        DicomForwarder forwarder,
        DicomForwardState state,
        TimeProvider clock,
        ILogger<DicomForwardService> logger)
    {
        _options = options;
        _queue = queue;
        _forwarder = forwarder;
        _state = state;
        _clock = clock;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        DicomForwardOptions pacs = _options.Value.Pacs;

        if (!pacs.Enabled)
        {
            _logger.LogInformation("Gateway:Pacs:Enabled is false; the outbound queue is not drained.");
            return;
        }

        IReadOnlyList<string> problems = pacs.Validate();
        if (problems.Count > 0)
        {
            foreach (string problem in problems)
            {
                _logger.LogError("Forwarding not started: {Problem}", problem);
            }

            _state.LastError = problems[0];
            return;
        }

        _state.Running = true;
        _state.Target = $"{pacs.CallingAeTitle} -> {pacs.CalledAeTitle}@{pacs.Host}:{pacs.Port}{(pacs.UseTls ? " (TLS)" : string.Empty)}";

        _logger.LogInformation(
            "Outbound queue draining to {Target} every {PollSeconds}s; {MaxAttempts} attempts with {BaseRetrySeconds}s base backoff.",
            _state.Target, pacs.PollSeconds, pacs.MaxAttempts, pacs.BaseRetrySeconds);

        TimeSpan interval = TimeSpan.FromSeconds(pacs.PollSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(interval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            IReadOnlyList<ForwardItem> due = _queue.EnumerateDue(_clock.GetUtcNow().UtcDateTime);
            if (due.Count == 0)
            {
                continue;
            }

            foreach (ForwardItem item in due)
            {
                if (stoppingToken.IsCancellationRequested)
                {
                    return;
                }

                if (!await TrySendAsync(item, pacs, stoppingToken).ConfigureAwait(false))
                {
                    break;
                }
            }
        }
    }

    private async Task<bool> TrySendAsync(ForwardItem item, DicomForwardOptions pacs, CancellationToken stoppingToken)
    {
        try
        {
            await _forwarder.SendAsync(item.InstancePath, stoppingToken).ConfigureAwait(false);
            _queue.Complete(item);
            _state.RecordSent();
            _state.LastSuccessUtc = DateTime.UtcNow;

            _logger.LogInformation("Archived {InstancePath} (attempt {Attempt}).", item.InstancePath, item.Attempts + 1);
            return true;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down mid-association: the sidecar is untouched, so the next pass retries.
            throw;
        }
        catch (Exception ex)
        {
            int attempted = item.Attempts + 1;
            string message = ex.Message;

            if (attempted >= pacs.MaxAttempts)
            {
                _queue.DeadLetter(item, message);
                _state.RecordDeadLetter(message);

                _logger.LogError(ex,
                    "Dead-lettered {InstancePath} after {Attempts} attempts: {Message}. The instance file is kept.",
                    item.InstancePath, attempted, message);
                return true;
            }

            TimeSpan delay = pacs.RetryDelay(attempted);
            ForwardItem updated = _queue.RecordFailure(item, message, delay);
            _state.RecordFailure(message);

            _logger.LogWarning(
                "Forwarding {InstancePath} failed (attempt {Attempts}/{MaxAttempts}): {Message}. Next attempt {NextAttemptUtc:u}.",
                item.InstancePath, updated.Attempts, pacs.MaxAttempts, message, updated.NextAttemptUtc);

            // Archive is probably down; stop the pass rather than failing every queued item identically.
            return false;
        }
    }
}
