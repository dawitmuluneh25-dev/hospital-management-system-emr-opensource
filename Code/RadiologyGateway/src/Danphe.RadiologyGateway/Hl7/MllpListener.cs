using System.Net;
using System.Net.Sockets;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Emr;
using DanpheEMR.Contracts.Radiology;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Hl7;

/// <summary>
/// Owns the lifetime of the MLLP listener: binds it when enabled and configured, answers each message
/// with an ACK or NAK, and stops cleanly so a restart never hits an address in use.
/// </summary>
/// <remarks>
/// One connection carries an arbitrary number of messages (MLLP is a stream protocol), so the read loop
/// stays on the connection until the peer closes it. A framing error closes the connection rather than
/// trying to resynchronise: once a frame boundary is lost, every later byte on that socket is suspect.
/// </remarks>
internal sealed class MllpListener : BackgroundService
{
    private readonly IOptions<GatewayOptions> _options;
    private readonly Hl7State _state;
    private readonly Hl7Inbox _inbox;
    private readonly EmrIntegrationClient _emr;
    private readonly Hl7DeadLetterStore _deadLetters;
    private readonly TimeProvider _clock;
    private readonly ILogger<MllpListener> _logger;

    /// <summary>Creates the listener.</summary>
    public MllpListener(
        IOptions<GatewayOptions> options,
        Hl7State state,
        Hl7Inbox inbox,
        EmrIntegrationClient emr,
        Hl7DeadLetterStore deadLetters,
        TimeProvider clock,
        ILogger<MllpListener> logger)
    {
        _options = options;
        _state = state;
        _inbox = inbox;
        _emr = emr;
        _deadLetters = deadLetters;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Hl7Options hl7 = _options.Value.Hl7;

        if (!hl7.Enabled)
        {
            _logger.LogInformation("Gateway:Hl7:Enabled is false; the MLLP listener is not started.");
            return;
        }

        IReadOnlyList<string> problems = hl7.Validate();
        if (problems.Count > 0)
        {
            foreach (string problem in problems)
            {
                _logger.LogError("HL7 listener not started: {Problem}", problem);
            }

            _state.LastError = problems[0];
            return;
        }

        TcpListener? listener = null;
        try
        {
            listener = new TcpListener(IPAddress.Parse(hl7.BindAddress), hl7.Port);
            listener.Start();

            _state.Listening = true;
            _state.Port = hl7.Port;
            _state.BindAddress = hl7.BindAddress;

            _logger.LogInformation(
                "MLLP listener on {Address}:{Port}; staging under {Directory}; {SenderRule}.",
                hl7.BindAddress,
                hl7.Port,
                _inbox.Root,
                hl7.AllowedSenderAddresses.Length == 0
                    ? "loopback senders only"
                    : $"senders restricted to loopback and {string.Join(", ", hl7.AllowedSenderAddresses)}");

            while (!stoppingToken.IsCancellationRequested)
            {
                TcpClient client = await listener.AcceptTcpClientAsync(stoppingToken).ConfigureAwait(false);
                _ = HandleClientAsync(client, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
        catch (Exception ex)
        {
            // A listener that cannot bind must not take the health endpoint down with it.
            _state.Listening = false;
            _state.LastError = "HL7 listener failed: " + ex.Message;
            _logger.LogError(ex, "HL7 listener failed on {Address}:{Port}.", hl7.BindAddress, hl7.Port);
        }
        finally
        {
            _state.Listening = false;
            listener?.Stop();
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        Hl7Options hl7 = _options.Value.Hl7;
        IPAddress? peerAddress = (client.Client.RemoteEndPoint as IPEndPoint)?.Address;

        using (client)
        {
            if (!hl7.IsSenderAllowed(peerAddress))
            {
                // No ACK: an unapproved sender should not learn that the port speaks HL7.
                _logger.LogWarning("Refused an MLLP connection from unapproved address {Peer}.", peerAddress);
                return;
            }

            string peer = peerAddress?.ToString() ?? "unknown";

            try
            {
                using NetworkStream stream = client.GetStream();

                // One reader per connection: it keeps whatever it over-read from this socket, so a
                // sender that pipelines two messages into one segment does not lose the second.
                MllpReader reader = new MllpReader(stream, hl7.MaxMessageBytes);

                while (!cancellationToken.IsCancellationRequested)
                {
                    string? raw;
                    try
                    {
                        raw = await reader.ReadMessageAsync(cancellationToken).ConfigureAwait(false);
                    }
                    catch (MllpProtocolException ex)
                    {
                        _state.RecordNak(ex.Message);
                        _logger.LogWarning("MLLP framing failure from {Peer}: {Reason}", peer, ex.Message);
                        return;
                    }

                    if (raw is null)
                    {
                        return;
                    }

                    _state.RecordMessage();
                    string ack = await HandleMessageAsync(raw, peer, cancellationToken).ConfigureAwait(false);

                    await stream.WriteAsync(MllpFraming.Wrap(ack), cancellationToken).ConfigureAwait(false);
                    await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Shutdown.
            }
            catch (IOException ex)
            {
                _state.LastError = "HL7 connection ended: " + ex.Message;
                _logger.LogDebug(ex, "MLLP connection from {Peer} ended with an I/O error.", peer);
            }
            catch (SocketException ex)
            {
                _state.LastError = "HL7 connection ended: " + ex.Message;
                _logger.LogDebug(ex, "MLLP connection from {Peer} ended with a socket error.", peer);
            }
        }
    }

    /// <summary>Stages the message and returns the acknowledgement text to send.</summary>
    /// <remarks>Internal rather than private so the acknowledgement rules can be tested without a socket.</remarks>
    internal async Task<string> HandleMessageAsync(string raw, string peer, CancellationToken cancellationToken)
    {
        Hl7Options hl7 = _options.Value.Hl7;
        DateTime now = _clock.GetUtcNow().UtcDateTime;

        if (!Hl7Message.TryParse(raw, out Hl7Message? message, out string? error))
        {
            _state.RecordNak(error!);
            _logger.LogWarning("Refused an HL7 message from {Peer}: {Reason}", peer, error);
            await ParkAsync(raw, peer, error!, cancellationToken).ConfigureAwait(false);
            return Hl7Ack.BuildAck(null, Hl7Ack.ApplicationReject, error, hl7, now);
        }

        // A message type with no handler is refused, not stored-and-accepted.
        //
        // Until this check existed, an ORU^R01 was staged, acknowledged AA, and then marked IGNORED by
        // the registration sweep: the RIS was told its result had been accepted and was entitled to
        // forget it, while no report row was ever created. AE says "understood, not processed, keep it"
        // - which is true, and which is what makes the result survive until Phase 4b can act on it.
        // AR would be wrong here: it tells the sender to stop retrying.
        if (Hl7OruParser.IsOru(message!) && hl7.IntakeOru)
        {
            return await IntakeOruAsync(message!, raw, peer, hl7, now, cancellationToken).ConfigureAwait(false);
        }

        if (!Hl7AdtMapper.IsAdt(message!))
        {
            string reason = Hl7OruParser.IsOru(message!)
                ? "Message type " + message!.MessageType
                    + " is not accepted: ORU intake is disabled on this gateway (Gateway:Hl7:IntakeOru)."
                : "Message type " + message!.MessageType
                    + " is not accepted by this gateway yet; no handler exists for it.";

            _state.RecordNak(reason);
            _logger.LogWarning(
                "Refused HL7 {MessageType} control id {ControlId} from {Peer}: no handler for it yet.",
                message.MessageType,
                message.ControlId,
                peer);

            await ParkAsync(raw, peer, reason, cancellationToken).ConfigureAwait(false);
            return Hl7Ack.BuildAck(message, Hl7Ack.ApplicationError, reason, hl7, now);
        }

        try
        {
            // Persist before acknowledging: an AA tells the sender it may forget the message.
            await _inbox.SaveAsync(message!, peer, now, cancellationToken).ConfigureAwait(false);

            _state.RecordAck();
            _state.LastMessageType = message!.MessageType;
            _state.LastMessageUtc = now;

            _logger.LogInformation(
                "Accepted HL7 {MessageType} control id {ControlId} from {Peer}.",
                message.MessageType,
                message.ControlId,
                peer);

            return Hl7Ack.BuildAck(message, Hl7Ack.Accepted, null, hl7, now);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not stored means not accepted: AE, so the sender keeps and retries it.
            const string Reason = "The message could not be stored; it was not accepted.";
            _state.RecordNak(Reason + " " + ex.Message);
            _logger.LogError(ex, "Failed to stage an HL7 message from {Peer}.", peer);
            return Hl7Ack.BuildAck(message, Hl7Ack.ApplicationError, Reason, hl7, now);
        }
    }

    /// <summary>
    /// Records an inbound result through the EMR and returns the acknowledgement to send.
    /// </summary>
    /// <remarks>
    /// The three outcomes are deliberately different acknowledgements. A message this parser cannot read is
    /// rejected (<c>AR</c>): resending the same bytes cannot help. A message the EMR refuses on content
    /// (unknown order, empty body) is also <c>AR</c>, with the reason in MSA-3 so it is fixable. Everything
    /// else — flag off, EMR unreachable, timeout — is <c>AE</c>, because the message is fine and only the
    /// path is not, and the sender should keep it.
    /// </remarks>
    /// <summary>
    /// Keeps a refused message so an operator can replay it, without letting that attempt change the
    /// acknowledgement the sender already has coming.
    /// </summary>
    /// <remarks>
    /// Best effort by design. The message is already refused and the sender is owed a NAK; failing to file
    /// the copy is an operator-visibility problem, not a reason to drop the connection or alter the reply.
    /// The file lands first and the row second, so a dead EMR still leaves the message recoverable by hand.
    /// </remarks>
    private async Task ParkAsync(string raw, string peer, string reason, CancellationToken cancellationToken)
    {
        try
        {
            string reference = await _deadLetters.ParkAsync(raw, cancellationToken).ConfigureAwait(false);

            await _emr.RecordDeadLetterAsync(
                new DeadLetterDto
                {
                    Source = peer,
                    PayloadRef = reference,
                    Reason = reason
                },
                cancellationToken).ConfigureAwait(false);

            _logger.LogInformation("Parked a refused message from {Peer} as {Reference}.", peer, reference);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Could not park a refused message from {Peer}.", peer);
        }
    }
    private async Task<string> IntakeOruAsync(
        Hl7Message message,
        string raw,
        string peer,
        Hl7Options hl7,
        DateTime now,
        CancellationToken cancellationToken)
    {
        if (!Hl7OruParser.TryParse(message, out ReportIntakeDto? report, out string? parseError))
        {
            _state.RecordNak(parseError!);
            _logger.LogWarning("Refused ORU from {Peer}: {Reason}", peer, parseError);
            await ParkAsync(raw, peer, parseError!, cancellationToken).ConfigureAwait(false);
            return Hl7Ack.BuildAck(message, Hl7Ack.ApplicationReject, parseError, hl7, now);
        }

        try
        {
            ReportIntakeResultDto result = await _emr.RecordReportAsync(report!, cancellationToken).ConfigureAwait(false);

            _state.RecordAck();
            _state.LastMessageType = message.MessageType;
            _state.LastMessageUtc = now;

            _logger.LogInformation(
                "Recorded ORU control id {ControlId} from {Peer} as revision {Revision} of requisition {Requisition}.",
                message.ControlId,
                peer,
                result.RevisionNumber,
                result.ImagingRequisitionId);

            return Hl7Ack.BuildAck(message, Hl7Ack.Accepted, null, hl7, now);
        }
        catch (EmrIntegrationException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
        {
            _state.RecordNak(ex.Message);
            await ParkAsync(raw, peer, ex.Message, cancellationToken).ConfigureAwait(false);
            _logger.LogWarning(
                "The EMR rejected ORU control id {ControlId} from {Peer}: {Reason}",
                message.ControlId,
                peer,
                ex.Message);

            return Hl7Ack.BuildAck(message, Hl7Ack.ApplicationReject, ex.Message, hl7, now);
        }
        catch (EmrIntegrationException ex)
        {
            _state.RecordNak(ex.Message);
            _logger.LogWarning(
                "Could not record ORU control id {ControlId} from {Peer}: {Reason}",
                message.ControlId,
                peer,
                ex.Message);

            return Hl7Ack.BuildAck(
                message,
                Hl7Ack.ApplicationError,
                "The result could not be recorded; it was not accepted.",
                hl7,
                now);
        }
    }
}
