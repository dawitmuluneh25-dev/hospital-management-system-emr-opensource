using System.Net.Security;
using System.Net.Sockets;
using System.Text;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>One proposed presentation context and what the archive did with it.</summary>
/// <param name="SopClassUid">Abstract syntax that was proposed.</param>
/// <param name="TransferSyntaxUid">Transfer syntax that was proposed.</param>
/// <param name="Result">0 accepted, 1 user rejection, 2 no reason, 3 abstract syntax unsupported, 4 transfer syntax unsupported.</param>
public sealed record ContextProbe(string SopClassUid, string TransferSyntaxUid, byte Result)
{
    /// <summary>True when the archive accepted the proposed context.</summary>
    public bool Accepted => Result == 0;

    /// <summary>Human-readable reason, for the report.</summary>
    public string Reason => Result switch
    {
        0 => "accepted",
        1 => "user rejection",
        2 => "no reason given",
        3 => "abstract syntax not supported",
        4 => "transfer syntax not supported",
        _ => "unknown result " + Result
    };
}

/// <summary>Outcome of one association attempt.</summary>
/// <param name="Associated">True when the archive accepted the association.</param>
/// <param name="Failure">Why it did not, when <paramref name="Associated"/> is false.</param>
/// <param name="Contexts">Per-context results, empty when the association itself failed.</param>
public sealed record AssociationProbe(bool Associated, string? Failure, IReadOnlyList<ContextProbe> Contexts);

/// <summary>
/// Negotiates a DICOM association and reports which presentation contexts the peer accepts,
/// <b>without transmitting any object</b>.
/// </summary>
/// <remarks>
/// <para>
/// This exists because of a specific gap: Santesoft publishes no conformance statement for its PACS,
/// so which SOP classes and transfer syntaxes it accepts is unknown until an installed system is
/// asked. A C-STORE would answer that question by writing test images into a clinical archive — so
/// the probe stops at association acceptance, reads the per-context results, and releases.
/// </para>
/// <para>
/// The UL PDUs are written by hand rather than through fo-dicom's client, because that client only
/// builds presentation contexts from requests it is going to send. There is no way to ask it
/// "negotiate but do not transfer", and adding a request means the dataset goes with it.
/// </para>
/// <para>
/// Only the A-ASSOCIATE-RQ/AC/RJ and A-RELEASE PDUs are implemented, which is the whole surface a
/// negotiation probe needs. Nothing here parses or stores DICOM objects.
/// </para>
/// </remarks>
public sealed class DicomAssociationProbe
{
    private const byte PduAssociateRequest = 0x01;
    private const byte PduAssociateAccept = 0x02;
    private const byte PduAssociateReject = 0x03;
    private const byte PduReleaseRequest = 0x05;
    private const byte PduReleaseResponse = 0x06;

    private const byte ItemApplicationContext = 0x10;
    private const byte ItemPresentationContextRequest = 0x20;
    private const byte ItemPresentationContextResult = 0x21;
    private const byte ItemAbstractSyntax = 0x30;
    private const byte ItemTransferSyntax = 0x40;
    private const byte ItemUserInformation = 0x50;
    private const byte ItemMaxLength = 0x51;
    private const byte ItemImplementationClassUid = 0x52;
    private const byte ItemImplementationVersion = 0x55;

    private const string ApplicationContextUid = "1.2.840.10008.3.1.1.1";
    private const string ImplementationClassUid = "1.2.826.0.1.3680043.10.99.2";

    /// <summary>Maximum contexts a peer must accept per association (PS3.8 allows more; this is polite).</summary>
    public const int MaxContextsPerAssociation = 32;

    /// <summary>Probes up to <see cref="MaxContextsPerAssociation"/> contexts in a single association.</summary>
    public async Task<AssociationProbe> ProbeAsync(
        string host,
        int port,
        string callingAe,
        string calledAe,
        bool useTls,
        IReadOnlyList<(string SopClassUid, string TransferSyntaxUid)> contexts,
        int timeoutMs,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        ArgumentNullException.ThrowIfNull(contexts);

        if (contexts.Count == 0)
        {
            throw new ArgumentException("At least one presentation context is required.", nameof(contexts));
        }

        if (contexts.Count > MaxContextsPerAssociation)
        {
            throw new ArgumentException(
                FormattableString.Invariant(
                    $"A single association may probe at most {MaxContextsPerAssociation} contexts (asked for {contexts.Count})."),
                nameof(contexts));
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(timeoutMs);

        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host.Replace("[", string.Empty).Replace("]", string.Empty), port, timeout.Token)
                .ConfigureAwait(false);

            Stream stream = client.GetStream();

            if (useTls)
            {
                // DICOM TLS secures the port itself, not an inner protocol: there is no STARTTLS.
                var ssl = new SslStream(stream, leaveInnerStreamOpen: false);
                await ssl.AuthenticateAsClientAsync(
                        new SslClientAuthenticationOptions { TargetHost = host },
                        timeout.Token)
                    .ConfigureAwait(false);

                stream = ssl;
            }

            (byte[] request, Dictionary<byte, (string SopClass, string TransferSyntax)> proposed) =
                BuildAssociateRequest(callingAe, calledAe, contexts);

            await stream.WriteAsync(request, timeout.Token).ConfigureAwait(false);

            (byte type, byte[] payload) = await ReadPduAsync(stream, timeout.Token).ConfigureAwait(false);

            if (type == PduAssociateReject)
            {
                return new AssociationProbe(false, DescribeReject(payload), Array.Empty<ContextProbe>());
            }

            if (type != PduAssociateAccept)
            {
                return new AssociationProbe(
                    false,
                    FormattableString.Invariant($"Unexpected PDU type 0x{type:X2} in response to the association request."),
                    Array.Empty<ContextProbe>());
            }

            IReadOnlyList<ContextProbe> results = ParseAccept(payload, proposed);

            // Release rather than abort: a clean release is what an archive's audit log expects to see.
            await TryReleaseAsync(stream, timeout.Token).ConfigureAwait(false);

            return new AssociationProbe(true, null, results);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new AssociationProbe(
                false,
                FormattableString.Invariant($"Timed out after {timeoutMs} ms."),
                Array.Empty<ContextProbe>());
        }
        catch (SocketException ex)
        {
            return new AssociationProbe(false, "Connection failed: " + ex.Message, Array.Empty<ContextProbe>());
        }
        catch (IOException ex)
        {
            return new AssociationProbe(false, "Transport failed: " + ex.Message, Array.Empty<ContextProbe>());
        }
    }

    private static (byte[] Request, Dictionary<byte, (string SopClass, string TransferSyntax)> Proposed)
        BuildAssociateRequest(
            string callingAe,
            string calledAe,
            IReadOnlyList<(string SopClassUid, string TransferSyntaxUid)> contexts)
    {
        var proposed = new Dictionary<byte, (string, string)>();
        using var body = new MemoryStream();

        body.WriteByte(0x00);
        body.WriteByte(0x01);                 // protocol version 1
        body.Write(new byte[2], 0, 2);        // reserved
        WriteAe(body, calledAe);
        WriteAe(body, callingAe);
        body.Write(new byte[32], 0, 32);      // reserved

        WriteItem(body, ItemApplicationContext, Ascii(ApplicationContextUid));

        byte contextId = 1;
        foreach ((string sopClass, string transferSyntax) in contexts)
        {
            using var context = new MemoryStream();
            context.WriteByte(contextId);
            context.WriteByte(0x00);
            context.WriteByte(0x00);
            context.WriteByte(0x00);
            WriteItem(context, ItemAbstractSyntax, Ascii(sopClass));
            WriteItem(context, ItemTransferSyntax, Ascii(transferSyntax));

            WriteItem(body, ItemPresentationContextRequest, context.ToArray());
            proposed[contextId] = (sopClass, transferSyntax);

            // Presentation context IDs are odd and increment by two (PS3.8 §9.3.2.2).
            contextId += 2;
        }

        using var userInfo = new MemoryStream();
        WriteItem(userInfo, ItemMaxLength, new byte[] { 0x00, 0x00, 0x40, 0x00 }); // 16384
        WriteItem(userInfo, ItemImplementationClassUid, Ascii(ImplementationClassUid));

        // DICOM string values must have an even length; an odd one makes a strict peer drop the
        // association before it answers (found by this failing against fo-dicom itself).
        WriteItem(userInfo, ItemImplementationVersion, AsciiEven("DANPHE_RIG_1"));

        WriteItem(body, ItemUserInformation, userInfo.ToArray());

        return (WrapPdu(PduAssociateRequest, body.ToArray()), proposed);
    }

    private static IReadOnlyList<ContextProbe> ParseAccept(
        byte[] payload,
        Dictionary<byte, (string SopClass, string TransferSyntax)> proposed)
    {
        // Fixed part: protocol(2) reserved(2) calledAe(16) callingAe(16) reserved(32).
        const int fixedLength = 68;
        var results = new List<ContextProbe>();

        if (payload.Length < fixedLength)
        {
            return results;
        }

        int offset = fixedLength;

        while (offset + 4 <= payload.Length)
        {
            byte itemType = payload[offset];

            // Big-endian, matching the writer: see WriteItem.
            int length = (payload[offset + 2] << 8) | payload[offset + 3];
            int itemStart = offset + 4;

            if (itemStart + length > payload.Length)
            {
                break;
            }

            if (itemType == ItemPresentationContextResult && length >= 4)
            {
                // Keyed by the presentation context ID we proposed, not by position: a peer is free to
                // answer in any order, and matching positionally would silently attribute one SOP
                // class's verdict to another (which is exactly how the verification row came back
                // "rejected" while every storage class looked accepted).
                byte id = payload[itemStart];
                byte result = payload[itemStart + 2];

                if (proposed.TryGetValue(id, out (string SopClass, string TransferSyntax) requested))
                {
                    results.Add(new ContextProbe(requested.SopClass, requested.TransferSyntax, result));
                }
            }

            offset = itemStart + length;
        }

        return results;
    }

    private static string DescribeReject(byte[] payload)
    {
        if (payload.Length < 4)
        {
            return "Association rejected (no detail).";
        }

        // reserved(1) result(1) source(1) reason(1)
        byte result = payload[1];
        byte source = payload[2];
        byte reason = payload[3];

        string resultText = result switch
        {
            1 => "rejected-permanent",
            2 => "rejected-transient",
            _ => "rejected-" + result
        };

        return FormattableString.Invariant(
            $"Association {resultText} (source {source}, reason {reason}).");
    }

    private static async Task TryReleaseAsync(Stream stream, CancellationToken cancellationToken)
    {
        try
        {
            byte[] release = WrapPdu(PduReleaseRequest, new byte[4]);
            await stream.WriteAsync(release, cancellationToken).ConfigureAwait(false);

            // The response is optional for our purposes; do not fail a successful probe over it.
            await ReadPduAsync(stream, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // Releasing is hygiene, not evidence.
        }
    }

    private static async Task<(byte Type, byte[] Payload)> ReadPduAsync(Stream stream, CancellationToken cancellationToken)
    {
        byte[] header = new byte[6];
        await ReadExactlyAsync(stream, header, cancellationToken).ConfigureAwait(false);

        int length = (header[2] << 24) | (header[3] << 16) | (header[4] << 8) | header[5];

        if (length is < 0 or > 1024 * 1024)
        {
            throw new IOException(FormattableString.Invariant($"Refusing a PDU of {length} bytes."));
        }

        byte[] payload = new byte[length];
        await ReadExactlyAsync(stream, payload, cancellationToken).ConfigureAwait(false);

        return (header[0], payload);
    }

    private static async Task ReadExactlyAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        int read = 0;

        while (read < buffer.Length)
        {
            int chunk = await stream.ReadAsync(buffer.AsMemory(read), cancellationToken).ConfigureAwait(false);
            if (chunk == 0)
            {
                throw new IOException("Connection closed while a PDU was still being read.");
            }

            read += chunk;
        }
    }

    private static byte[] WrapPdu(byte type, byte[] payload)
    {
        var pdu = new byte[6 + payload.Length];
        pdu[0] = type;
        pdu[1] = 0x00;
        pdu[2] = (byte)(payload.Length >> 24);
        pdu[3] = (byte)(payload.Length >> 16);
        pdu[4] = (byte)(payload.Length >> 8);
        pdu[5] = (byte)payload.Length;
        Buffer.BlockCopy(payload, 0, pdu, 6, payload.Length);
        return pdu;
    }

    private static void WriteItem(Stream stream, byte type, byte[] body)
    {
        // Item lengths are 16-bit BIG-endian, unlike everything in the dataset that follows. This was
        // the first bug in this probe: written little-endian, fo-dicom read a 21-byte UID as 5376 and
        // dropped the association before answering.
        stream.WriteByte(type);
        stream.WriteByte(0x00);
        stream.WriteByte((byte)((body.Length >> 8) & 0xFF));
        stream.WriteByte((byte)(body.Length & 0xFF));
        stream.Write(body, 0, body.Length);
    }

    private static void WriteAe(Stream stream, string aeTitle)
    {
        // AE titles are space-padded to 16 bytes (PS3.5 §6.2). Truncation is a configuration error
        // caught by Validate(); here the value is only ever reported back to the operator.
        string padded = (aeTitle ?? string.Empty).PadRight(16, ' ');
        byte[] bytes = Encoding.ASCII.GetBytes(padded[..16]);
        stream.Write(bytes, 0, 16);
    }

    private static byte[] Ascii(string value) => Encoding.ASCII.GetBytes(value);

    /// <summary>ASCII bytes padded to an even length, as PS3.5 requires for string values.</summary>
    private static byte[] AsciiEven(string value)
        => Encoding.ASCII.GetBytes(value.Length % 2 == 0 ? value : value + " ");
}
