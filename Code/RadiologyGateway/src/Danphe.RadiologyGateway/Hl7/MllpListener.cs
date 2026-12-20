using System.Net;
using System.Net.Sockets;
using Danphe.RadiologyGateway.Configuration;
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
    private readonly TimeProvider _clock;
    private readonly ILogger<MllpListener> _logger;

    /// <summary>Creates the listener.</summary>
    public MllpListener(
        IOptions<GatewayOptions> options,
        Hl7State state,
        Hl7Inbox inbox,
        TimeProvider clock,
        ILogger<MllpListener> logger)
    {
        _options = options;
        _state = state;
        _inbox = inbox;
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
            return Hl7Ack.BuildAck(null, Hl7Ack.ApplicationReject, error, hl7, now);
        }

        // A message type with no handler is refused, not stored-and-accepted.
        //
        // Until this check existed, an ORU^R01 was staged, acknowledged AA, and then marked IGNORED by
        // the registration sweep: the RIS was told its result had been accepted and was entitled to
        // forget it, while no report row was ever created. AE says "understood, not processed, keep it"
        // - which is true, and which is what makes the result survive until Phase 4b can act on it.
        // AR would be wrong here: it tells the sender to stop retrying.
        if (!Hl7AdtMapper.IsAdt(message!))
        {
            string reason = "Message type " + message!.MessageType
                + " is not accepted by this gateway yet; no result path exists (Phase 4b).";

            _state.RecordNak(reason);
            _logger.LogWarning(
                "Refused HL7 {MessageType} control id {ControlId} from {Peer}: no handler for it yet.",
                message.MessageType,
                message.ControlId,
                peer);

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
}
