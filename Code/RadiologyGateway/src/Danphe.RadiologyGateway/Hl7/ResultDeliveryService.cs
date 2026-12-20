using System.Text.Json;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Emr;
using DanpheEMR.Contracts.Radiology;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Hl7;

/// <summary>
/// Delivers queued results to the RIS/HIS as <c>ORU^R01</c> over MLLP, and reports each outcome back.
/// </summary>
/// <remarks>
/// <para>
/// The sending counterpart of <see cref="Hl7RegistrationService"/>, and deliberately shaped the same
/// way: a sweep, not a callback. The EMR queues a result and returns; nothing clinical waits on a
/// socket. That ordering is what keeps a report signature fast when the RIS is unreachable.
/// </para>
/// <para>
/// <b>The EMR owns the delivery state, not this process.</b> Attempts, the next attempt time and the
/// final verdict all live on the outbox row, so a gateway that dies mid-flight resumes the same count
/// instead of restarting it — and an operator sees the queue in one place, in the database, whether or
/// not this service is running.
/// </para>
/// <para>
/// <b>What "delivered" means:</b> the peer answered <c>AA</c> for this control id. A connection that
/// opened, a write that succeeded, a reply of <c>AE</c> — none of them are deliveries, and each is
/// reported as an attempt that did not land.
/// </para>
/// </remarks>
public sealed class ResultDeliveryService : BackgroundService
{
    /// <summary>Payload kind this sender handles.</summary>
    public const string PayloadTypeOruR01 = "ORU_R01";

    // Outbox verdicts. Deliberately distinct from the stored states: RETRY stores as PENDING.
    private const string VerdictSent = "SENT";
    private const string VerdictRetry = "RETRY";
    private const string VerdictDeadLetter = "DEAD_LETTER";

    private const int MaxErrorLength = 1000;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = null
    };

    private readonly IOptions<GatewayOptions> _options;
    private readonly EmrIntegrationClient _client;
    private readonly MllpClient _mllp;
    private readonly ResultDeliveryState _state;
    private readonly TimeProvider _clock;
    private readonly ILogger<ResultDeliveryService> _logger;

    /// <summary>Creates the sender.</summary>
    public ResultDeliveryService(
        IOptions<GatewayOptions> options,
        EmrIntegrationClient client,
        MllpClient mllp,
        ResultDeliveryState state,
        TimeProvider clock,
        ILogger<ResultDeliveryService> logger)
    {
        _options = options;
        _client = client;
        _mllp = mllp;
        _state = state;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Hl7OutboundOptions options = _options.Value.Hl7Outbound;

        if (!options.Enabled)
        {
            _logger.LogInformation("Gateway:Hl7Outbound:Enabled is false; no results will be delivered.");
            return;
        }

        IReadOnlyList<string> problems = options.Validate();
        if (problems.Count > 0)
        {
            foreach (string problem in problems)
            {
                _logger.LogError("Result delivery not started: {Problem}", problem);
            }

            _state.LastError = problems[0];
            return;
        }

        _state.Running = true;
        _state.Target = FormattableString.Invariant($"{options.Host}:{options.Port}");

        _logger.LogInformation(
            "Outbound result delivery to {Target} every {Seconds}s (TLS={UseTls}); up to {Batch} per poll, dead letter after {Attempts} attempts.",
            _state.Target,
            options.PollSeconds,
            options.UseTls,
            options.MaxBatch,
            options.MaxAttempts);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    int delivered = await RunOnceAsync(stoppingToken).ConfigureAwait(false);

                    if (delivered > 0)
                    {
                        _logger.LogInformation("Delivered {Count} result(s) to the RIS.", delivered);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    // A poll that failed must not stop the loop: the rows are still queued, and the
                    // next poll is the recovery.
                    _state.RecordFailure("Poll failed: " + ex.Message);
                    _logger.LogError(ex, "Result delivery poll failed; it will run again.");
                }

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(options.PollSeconds), stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
        finally
        {
            _state.Running = false;
        }
    }

    /// <summary>
    /// One pass over the due rows. Returns how many were delivered.
    /// </summary>
    /// <remarks>
    /// Stops early only on cancellation: a single failing row must not block the ones behind it, or one
    /// malformed result would hold the whole queue behind it indefinitely.
    /// </remarks>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        Hl7OutboundOptions options = _options.Value.Hl7Outbound;

        IList<OutboxItemDto> due = await _client.ListOutboxAsync(options.MaxBatch, cancellationToken)
            .ConfigureAwait(false);

        _state.RecordPoll();

        if (due.Count == 0)
        {
            return 0;
        }

        int delivered = 0;

        foreach (OutboxItemDto item in due)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await DeliverAsync(item, options, cancellationToken).ConfigureAwait(false))
            {
                delivered++;
            }
        }

        return delivered;
    }

    /// <summary>Delivers one row. Returns true only when the peer acknowledged it.</summary>
    public async Task<bool> DeliverAsync(
        OutboxItemDto item,
        Hl7OutboundOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(options);

        if (!string.Equals(item.PayloadType, PayloadTypeOruR01, StringComparison.OrdinalIgnoreCase))
        {
            // Parked rather than retried: there is no sender for this kind, so every retry would fail
            // the same way and the row would never reach an operator's attention.
            await ReportAsync(
                item,
                VerdictDeadLetter,
                null,
                "Payload type '" + (item.PayloadType ?? "null") + "' has no sender in this gateway.",
                cancellationToken).ConfigureAwait(false);

            _state.RecordDeadLettered();
            _logger.LogError(
                "Outbox row {OutboxId} has payload type {PayloadType}, which this gateway cannot send; parked.",
                item.OutboxId,
                item.PayloadType);
            return false;
        }

        ResultDeliveryDto? payload = TryDeserialize(item.PayloadJson, out string? payloadError);

        if (payload is null)
        {
            await ReportAsync(item, VerdictDeadLetter, null, payloadError, cancellationToken).ConfigureAwait(false);
            _state.RecordDeadLettered();
            _logger.LogError("Outbox row {OutboxId} could not be read: {Error}", item.OutboxId, payloadError);
            return false;
        }

        // The idempotency key doubles as MSH-10 so that a retry is recognisably the same message.
        //
        // It is sanitised *here*, once, and the same value is used for the header and for checking the
        // acknowledgement. Passing the raw key to one and letting the builder sanitise for the other
        // compares two different strings: the peer echoes what it received, so every sanitised id would
        // look like an acknowledgement for a different message. Found against dcm4che's hl7rcv, which
        // echoed the sanitised id back and was disbelieved.
        string controlId;
        string message;

        try
        {
            controlId = Hl7OruBuilder.SanitiseControlId(item.IdempotencyKey);
            message = Hl7OruBuilder.Build(payload, controlId, options, _clock.GetUtcNow().UtcDateTime);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            // A result that cannot be rendered will never render; retrying it wastes attempts and
            // hides it from the operator who has to fix the data.
            await ReportAsync(item, VerdictDeadLetter, null, ex.Message, cancellationToken).ConfigureAwait(false);
            _state.RecordDeadLettered();
            _logger.LogError("Outbox row {OutboxId} cannot be rendered as ORU^R01: {Error}", item.OutboxId, ex.Message);
            return false;
        }

        MllpSendResult ack = await _mllp
            .SendAsync(message, controlId, options, cancellationToken)
            .ConfigureAwait(false);

        if (ack.Delivered)
        {
            await ReportAsync(item, VerdictSent, ack.AckCode, null, cancellationToken).ConfigureAwait(false);
            _state.RecordSent();
            _logger.LogInformation(
                "Outbox row {OutboxId} delivered ({ControlId}, ACK {AckCode}).",
                item.OutboxId,
                controlId,
                ack.AckCode);
            return true;
        }

        // Counted against the attempts already on the row, so a restart continues the ladder instead
        // of granting a fresh set of retries.
        bool exhausted = item.AttemptCount + 1 >= options.MaxAttempts;

        await ReportAsync(
            item,
            exhausted ? VerdictDeadLetter : VerdictRetry,
            ack.AckCode,
            ack.Error,
            cancellationToken).ConfigureAwait(false);

        if (exhausted)
        {
            _state.RecordDeadLettered();
            _logger.LogError(
                "Outbox row {OutboxId} dead-lettered after {Attempts} attempts: {Error}",
                item.OutboxId,
                item.AttemptCount + 1,
                ack.Error);
        }
        else
        {
            _state.RecordFailure(ack.Error ?? "Delivery failed.");
            _logger.LogWarning(
                "Outbox row {OutboxId} not delivered (attempt {Attempt}): {Error}",
                item.OutboxId,
                item.AttemptCount + 1,
                ack.Error);
        }

        return false;
    }

    /// <summary>Reports an outcome to the EMR, tolerating an EMR that is down.</summary>
    private async Task ReportAsync(
        OutboxItemDto item,
        string verdict,
        string? ackCode,
        string? error,
        CancellationToken cancellationToken)
    {
        OutboxOutcomeDto outcome = new OutboxOutcomeDto
        {
            OutboxId = item.OutboxId,
            State = verdict,
            AckCode = ackCode,
            Error = Truncate(error)
        };

        try
        {
            await _client.ReportOutboxOutcomeAsync(outcome, cancellationToken).ConfigureAwait(false);
        }
        catch (EmrIntegrationException ex)
        {
            // If the outcome cannot be recorded, the row stays queued and the result is sent again
            // later. That is at-least-once delivery on purpose: the control id is what stops the
            // receiver filing the same result twice, and a lost delivery has no such recovery.
            _state.RecordFailure(
                "Could not record the outcome for outbox row " + item.OutboxId + ": " + ex.Message);

            _logger.LogWarning(
                "Could not report the outcome for outbox row {OutboxId} ({Transient}): {Message}",
                item.OutboxId,
                ex.IsTransient ? "transient" : "permanent",
                ex.Message);
        }
    }

    private static ResultDeliveryDto? TryDeserialize(string? json, out string? error)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            error = "The outbox row has no payload.";
            return null;
        }

        try
        {
            ResultDeliveryDto? payload = JsonSerializer.Deserialize<ResultDeliveryDto>(json, JsonOptions);

            if (payload is null)
            {
                error = "The payload deserialised to nothing.";
                return null;
            }

            error = null;
            return payload;
        }
        catch (JsonException ex)
        {
            error = "The payload is not a readable result (" + ex.Message + ").";
            return null;
        }
    }

    private static string? Truncate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string trimmed = value.Trim();
        return trimmed.Length <= MaxErrorLength ? trimmed : trimmed[..MaxErrorLength];
    }
}
