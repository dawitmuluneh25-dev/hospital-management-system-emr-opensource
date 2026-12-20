using System.Text.Json;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Emr;
using DanpheEMR.Contracts.Radiology;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Hl7;

/// <summary>
/// Propagates staged ADT messages to the EMR, and marks the ones it has handled.
/// </summary>
/// <remarks>
/// Deliberately a sweep over the inbox rather than an in-line call from the listener. Two reasons:
/// the sender's ACK must not wait on the EMR, and an EMR that is down must not turn into a NAK -
/// the message is already durable, so the honest sequence is "accept, then keep trying to deliver".
/// A message that has a <c>.registered</c> marker is never posted twice; the EMR deduplicates on the
/// control id as well, so a crash between posting and marking costs a duplicate call, not a duplicate row.
/// </remarks>
public sealed class Hl7RegistrationService : BackgroundService
{
    /// <summary>Suffix of the marker written once a message has been handled.</summary>
    public const string MarkerSuffix = ".registered";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly IOptions<GatewayOptions> _options;
    private readonly Hl7Inbox _inbox;
    private readonly EmrIntegrationClient _client;
    private readonly Hl7State _state;
    private readonly TimeProvider _clock;
    private readonly ILogger<Hl7RegistrationService> _logger;

    // Retry spacing per file, in memory only: after a restart everything is retried once immediately,
    // which is the right behaviour when the reason for failure was the process being gone.
    private readonly Dictionary<string, DateTime> _lastAttemptUtc = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates the sweep.</summary>
    public Hl7RegistrationService(
        IOptions<GatewayOptions> options,
        Hl7Inbox inbox,
        EmrIntegrationClient client,
        Hl7State state,
        TimeProvider clock,
        ILogger<Hl7RegistrationService> logger)
    {
        _options = options;
        _inbox = inbox;
        _client = client;
        _state = state;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Hl7Options hl7 = _options.Value.Hl7;

        if (!hl7.Enabled || !hl7.RegisterAdt)
        {
            _logger.LogInformation("HL7 registration sweep is off (Enabled={Enabled}, RegisterAdt={RegisterAdt}).",
                hl7.Enabled, hl7.RegisterAdt);
            return;
        }

        _logger.LogInformation(
            "HL7 registration sweep every {Seconds}s over {Directory}.",
            hl7.RegistrationPollSeconds,
            _inbox.Root);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                int handled = await SweepAsync(stoppingToken).ConfigureAwait(false);
                if (handled > 0)
                {
                    _logger.LogInformation("HL7 registration sweep handled {Count} message(s).", handled);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _state.RecordRegistrationFailure("Sweep failed: " + ex.Message);
                _logger.LogError(ex, "HL7 registration sweep failed; it will run again.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(hl7.RegistrationPollSeconds), stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>Handles every unmarked message once, respecting the retry spacing. Returns how many it handled.</summary>
    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(_inbox.Root))
        {
            return 0;
        }

        int handled = 0;
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        TimeSpan spacing = TimeSpan.FromSeconds(Math.Max(5, _options.Value.Hl7.RegistrationPollSeconds / 2));

        foreach (string path in Directory
                     .EnumerateFiles(_inbox.Root, "*.hl7", SearchOption.AllDirectories)
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            if (File.Exists(path + MarkerSuffix))
            {
                continue;
            }

            if (_lastAttemptUtc.TryGetValue(path, out DateTime last) && now - last < spacing)
            {
                continue;
            }

            if (await RegisterAsync(path, cancellationToken).ConfigureAwait(false))
            {
                handled++;
            }
        }

        return handled;
    }

    /// <summary>Posts one staged message. Returns true when it is now marked as handled.</summary>
    public async Task<bool> RegisterAsync(string path, CancellationToken cancellationToken)
    {
        _lastAttemptUtc[path] = _clock.GetUtcNow().UtcDateTime;

        string raw = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);

        if (!Hl7Message.TryParse(raw, out Hl7Message? message, out string? error))
        {
            // Unreadable at this stage means it was accepted earlier and something is badly wrong: mark
            // it so the sweep does not spin, and leave the file for a human.
            _state.RecordRegistrationFailure(error!);
            await WriteMarkerAsync(path, new { status = "UNREADABLE", reason = error, at = DateTime.UtcNow }, cancellationToken)
                .ConfigureAwait(false);
            return true;
        }

        if (!Hl7AdtMapper.IsAdt(message!))
        {
            // Backstop only: the listener now refuses a type it has no handler for with AE before staging,
            // so a file reaching this branch was placed here by an operator or by an older version. Mark it
            // rather than retrying it forever.
            await WriteMarkerAsync(
                path,
                new { status = "IGNORED", reason = "no handler for " + message!.MessageType + " yet", at = DateTime.UtcNow },
                cancellationToken).ConfigureAwait(false);
            return true;
        }

        DateTime receivedOn = File.GetLastWriteTimeUtc(path);
        AdtMessageDto dto = Hl7AdtMapper.ToDto(message!, path, receivedOn);

        try
        {
            AdtResultDto result = await _client.RecordAdtAsync(dto, cancellationToken).ConfigureAwait(false);

            await WriteMarkerAsync(path, new
            {
                status = result.Status,
                messageLogId = result.MessageLogId,
                duplicate = result.Duplicate,
                at = DateTime.UtcNow
            }, cancellationToken).ConfigureAwait(false);

            _state.RecordRegistered();
            _logger.LogInformation(
                "Recorded ADT {ControlId} in the EMR (message log {MessageLogId}, duplicate={Duplicate}).",
                dto.ControlId,
                result.MessageLogId,
                result.Duplicate);
            return true;
        }
        catch (EmrIntegrationException ex)
        {
            // Not marked: the next sweep tries again. The message stays durable and the sender was
            // already told it was accepted, which is true - it is on disk.
            _state.RecordRegistrationFailure(ex.Message);
            _logger.LogWarning(
                "Could not record ADT {ControlId} in the EMR ({Transient}): {Message}",
                dto.ControlId,
                ex.IsTransient ? "transient" : "permanent",
                ex.Message);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _state.RecordRegistrationFailure("Could not read the staged message: " + ex.Message);
            _logger.LogError(ex, "Could not read a staged HL7 message at {Path}.", path);
            return false;
        }
    }

    private static async Task WriteMarkerAsync(string path, object payload, CancellationToken cancellationToken)
    {
        string json = JsonSerializer.Serialize(payload, JsonOptions);
        await File.WriteAllTextAsync(path + MarkerSuffix, json, cancellationToken).ConfigureAwait(false);
    }
}
