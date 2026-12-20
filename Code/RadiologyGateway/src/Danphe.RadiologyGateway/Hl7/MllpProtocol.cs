using System.Globalization;
using System.Text;
using Danphe.RadiologyGateway.Configuration;

namespace Danphe.RadiologyGateway.Hl7;

/// <summary>Raised when a peer breaks MLLP framing or exceeds the configured size.</summary>
public sealed class MllpProtocolException : Exception
{
    /// <summary>Creates the exception with the reason a caller will log.</summary>
    public MllpProtocolException(string message) : base(message)
    {
    }
}

/// <summary>MLLP constants and the outbound frame.</summary>
public static class MllpFraming
{
    /// <summary>Start block.</summary>
    public const byte StartBlock = 0x0B;

    /// <summary>End block.</summary>
    public const byte EndBlock = 0x1C;

    /// <summary>Carriage return that must follow <see cref="EndBlock"/>.</summary>
    public const byte CarriageReturn = 0x0D;

    /// <summary>Wraps a message in MLLP framing.</summary>
    public static byte[] Wrap(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        byte[] payload = Encoding.UTF8.GetBytes(message);
        byte[] framed = new byte[payload.Length + 3];
        framed[0] = StartBlock;
        payload.CopyTo(framed, 1);
        framed[^2] = EndBlock;
        framed[^1] = CarriageReturn;
        return framed;
    }
}

/// <summary>
/// Reads MLLP messages from one connection, keeping whatever it over-read for the next call.
/// </summary>
/// <remarks>
/// Two subtleties, both found by tests rather than by reading the spec:
/// <list type="number">
/// <item>a <c>0x1C</c> inside the payload is data until a <c>0x0D</c> follows it, so every
/// <c>0x1C</c> cannot be treated as a terminator;</item>
/// <item>a single socket read can contain the tail of one message and all of the next, so the bytes
/// after the terminator must be retained. Discarding them looks correct against a sender that opens a
/// connection per message — which is what the test tool does — and silently loses messages from any
/// sender that pipelines.</item>
/// </list>
/// A new instance belongs to one connection; the buffer is per-connection state, not global.
/// </remarks>
public sealed class MllpReader
{
    private readonly Stream _stream;
    private readonly int _maxBytes;
    private readonly byte[] _buffer;
    private int _offset;
    private int _count;

    /// <summary>Creates a reader over a connection stream.</summary>
    /// <param name="stream">The connection's stream.</param>
    /// <param name="maxBytes">Largest accepted payload, framing excluded.</param>
    /// <param name="bufferSize">Read buffer size; 8 KiB fits several typical HL7 messages.</param>
    public MllpReader(Stream stream, int maxBytes, int bufferSize = 8192)
    {
        ArgumentNullException.ThrowIfNull(stream);
        _stream = stream;
        _maxBytes = maxBytes;
        _buffer = new byte[Math.Max(bufferSize, 512)];
    }

    /// <summary>
    /// Returns the next message, or null when the peer closed the connection cleanly between messages.
    /// </summary>
    /// <exception cref="MllpProtocolException">
    /// Framing broke, the message was truncated, or it exceeded the size limit.
    /// </exception>
    public async Task<string?> ReadMessageAsync(CancellationToken cancellationToken)
    {
        using MemoryStream payload = new MemoryStream();
        bool inMessage = false;
        bool pendingEndBlock = false;

        while (true)
        {
            if (_offset >= _count)
            {
                _count = await _stream.ReadAsync(_buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
                _offset = 0;

                if (_count == 0)
                {
                    if (inMessage)
                    {
                        throw new MllpProtocolException("Connection closed before the end block: the message is truncated.");
                    }

                    return null;
                }
            }

            byte current = _buffer[_offset];
            _offset++;

            if (!inMessage)
            {
                // Bytes before a start block are ignored: some senders emit a stray CR or a keep-alive
                // between messages on a long-lived connection.
                if (current == MllpFraming.StartBlock)
                {
                    inMessage = true;
                    pendingEndBlock = false;
                    payload.SetLength(0);
                }

                continue;
            }

            if (pendingEndBlock)
            {
                if (current == MllpFraming.CarriageReturn)
                {
                    return Encoding.UTF8.GetString(payload.ToArray());
                }

                // The 0x1C was data after all; keep it and treat this byte normally.
                payload.WriteByte(MllpFraming.EndBlock);
                pendingEndBlock = false;
            }

            if (current == MllpFraming.EndBlock)
            {
                pendingEndBlock = true;
                continue;
            }

            payload.WriteByte(current);

            if (payload.Length > _maxBytes)
            {
                throw new MllpProtocolException($"Message exceeds Gateway:Hl7:MaxMessageBytes ({_maxBytes} bytes).");
            }
        }
    }
}

/// <summary>Builds the acknowledgement for a received message.</summary>
/// <remarks>
/// The acknowledgement is the contract with the sender: AA means "I have it and it is mine to act on",
/// AE means "understood but refused, here is why", and the echoed MSH-10 in MSA-2 is what lets the sender
/// tie the answer to its request. Returning AA for a message that was not persisted is the defect this
/// class exists to prevent.
/// </remarks>
public static class Hl7Ack
{
    /// <summary>Application accept.</summary>
    public const string Accepted = "AA";

    /// <summary>Application error: understood, refused, retryable or not.</summary>
    public const string ApplicationError = "AE";

    /// <summary>Application reject: not understood.</summary>
    public const string ApplicationReject = "AR";

    /// <summary>
    /// Builds an ACK, echoing the request's sender and receiver the right way round.
    /// </summary>
    /// <param name="request">The received message, or null when it could not be parsed.</param>
    /// <param name="code">AA, AE or AR.</param>
    /// <param name="text">Optional diagnostic, surfaced in MSA-3.</param>
    /// <param name="options">Supplies this gateway's own identity for an unparseable request.</param>
    /// <param name="nowUtc">Timestamp for MSH-7.</param>
    public static string BuildAck(
        Hl7Message? request,
        string code,
        string? text,
        Hl7Options options,
        DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(options);

        string timestamp = nowUtc.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);

        // An ACK travels back the way the message came: its receiver is the original sender.
        string receivingApp = Clean(Value(request?.SendingApplication, options.SendingApplication));
        string receivingFacility = Clean(Value(request?.SendingFacility, options.SendingFacility));
        string sendingApp = Clean(Value(request?.ReceivingApplication, options.SendingApplication));
        string sendingFacility = Clean(Value(request?.ReceivingFacility, options.SendingFacility));

        string ackType = string.IsNullOrWhiteSpace(request?.TriggerEvent)
            ? "ACK"
            : "ACK^" + Clean(request!.TriggerEvent);

        string version = Clean(Value(request?.VersionId, "2.5.1"));
        string controlId = Guid.NewGuid().ToString("N");

        StringBuilder ack = new StringBuilder();
        ack.Append("MSH|^~\\&|")
           .Append(sendingApp).Append('|')
           .Append(sendingFacility).Append('|')
           .Append(receivingApp).Append('|')
           .Append(receivingFacility).Append('|')
           .Append(timestamp).Append("||")
           .Append(ackType).Append('|')
           .Append(controlId).Append("|P|")
           .Append(version);

        ack.Append('\r').Append("MSA|").Append(code).Append('|').Append(Clean(request?.ControlId ?? string.Empty));

        if (!string.IsNullOrWhiteSpace(text))
        {
            // A separator or a line break inside MSA-3 would break the frame it travels in.
            ack.Append('|').Append(Clean(text!));
        }

        ack.Append('\r');
        return ack.ToString();
    }

    private static string Value(string? preferred, string fallback)
        => string.IsNullOrWhiteSpace(preferred) ? fallback : preferred!;

    private static string Clean(string value)
        => value.Replace("|", "/", StringComparison.Ordinal)
                .Replace("\r", " ", StringComparison.Ordinal)
                .Replace("\n", " ", StringComparison.Ordinal)
                .Trim();
}
