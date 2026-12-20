using System.Net.Security;
using System.Net.Sockets;
using Danphe.RadiologyGateway.Configuration;

namespace Danphe.RadiologyGateway.Hl7;

/// <summary>
/// What one delivery attempt achieved.
/// </summary>
/// <param name="Delivered">
/// True only when the peer answered <c>AA</c> for <em>this</em> control id. Anything else is not a
/// delivery, however successful the connection looked.
/// </param>
/// <param name="AckCode">MSA-1 as received, when there was a parseable acknowledgement.</param>
/// <param name="EchoedControlId">MSA-2 as received.</param>
/// <param name="Text">MSA-3 diagnostic, when the peer sent one.</param>
/// <param name="Error">Why the attempt did not result in a delivery.</param>
public sealed record MllpSendResult(
    bool Delivered,
    string? AckCode,
    string? EchoedControlId,
    string? Text,
    string? Error)
{
    /// <summary>The peer accepted the message.</summary>
    public static MllpSendResult Accepted(string ackCode, string echoedControlId, string? text)
        => new(true, ackCode, echoedControlId, text, null);

    /// <summary>The peer answered, but refused the message (AE/AR or an unrecognised code).</summary>
    public static MllpSendResult Refused(string ackCode, string? echoedControlId, string? text)
        => new(false, ackCode, echoedControlId, text,
            "The peer refused the message with " + ackCode + (string.IsNullOrWhiteSpace(text) ? "." : ": " + text));

    /// <summary>No usable answer: transport failure, timeout, or a reply that was not an acknowledgement.</summary>
    public static MllpSendResult Failed(string error)
        => new(false, null, null, null, error);
}

/// <summary>
/// Sends one HL7 message over MLLP and reads the acknowledgement.
/// </summary>
/// <remarks>
/// <para>
/// One connection per message. That is slower than holding a socket open and it is the right trade here:
/// a long-lived connection has to be re-established after every peer restart, and a half-open socket is
/// indistinguishable from a slow RIS. The volume is results, not telemetry.
/// </para>
/// <para>
/// The rule this class exists to enforce: <b>only <c>AA</c> for the control id we sent counts as
/// delivered.</b> A 200-style "the bytes left the building" verdict is how a gateway reports success for
/// results the RIS never received — and those are exactly the results nobody goes looking for.
/// </para>
/// </remarks>
public sealed class MllpClient
{
    private readonly ILogger<MllpClient> _logger;

    /// <summary>Creates the client.</summary>
    public MllpClient(ILogger<MllpClient> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Sends <paramref name="message"/> and waits for the acknowledgement.
    /// </summary>
    /// <param name="message">HL7 text, without MLLP framing.</param>
    /// <param name="controlId">MSH-10 of the message, used to verify the acknowledgement belongs to it.</param>
    /// <param name="options">Peer address, TLS mode and timeouts.</param>
    /// <param name="cancellationToken">Shutdown token.</param>
    public async Task<MllpSendResult> SendAsync(
        string message,
        string controlId,
        Hl7OutboundOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(controlId);

        using TcpClient client = new TcpClient();

        using (CancellationTokenSource connectTimeout =
               CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            connectTimeout.CancelAfter(TimeSpan.FromSeconds(options.ConnectTimeoutSeconds));

            try
            {
                await client.ConnectAsync(options.Host, options.Port, connectTimeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return MllpSendResult.Failed(FormattableString.Invariant(
                    $"Could not connect to {options.Host}:{options.Port} within {options.ConnectTimeoutSeconds}s."));
            }
            catch (SocketException ex)
            {
                // The socket error code is the diagnostic an operator needs: refused and unreachable
                // are different problems with different owners.
                return MllpSendResult.Failed(FormattableString.Invariant(
                    $"Could not connect to {options.Host}:{options.Port} ({ex.SocketErrorCode})."));
            }
        }

        Stream stream = client.GetStream();

        try
        {
            if (options.UseTls)
            {
                SslStream ssl = new SslStream(
                    stream,
                    leaveInnerStreamOpen: false,
                    (_, _, _, errors) => options.AllowUntrustedCertificate || errors == SslPolicyErrors.None);

                await ssl.AuthenticateAsClientAsync(
                    new SslClientAuthenticationOptions { TargetHost = options.Host },
                    cancellationToken).ConfigureAwait(false);

                stream = ssl;
            }

            byte[] framed = MllpFraming.Wrap(message);

            await stream.WriteAsync(framed, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);

            MllpReader reader = new MllpReader(stream, options.MaxAckBytes);

            string? reply;

            using CancellationTokenSource ackTimeout =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            ackTimeout.CancelAfter(TimeSpan.FromSeconds(options.AckTimeoutSeconds));

            try
            {
                reply = await reader.ReadMessageAsync(ackTimeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return MllpSendResult.Failed(FormattableString.Invariant(
                    $"No acknowledgement within {options.AckTimeoutSeconds}s."));
            }
            catch (MllpProtocolException ex)
            {
                return MllpSendResult.Failed("The acknowledgement was not valid MLLP: " + ex.Message);
            }
            catch (IOException ex)
            {
                return MllpSendResult.Failed("The connection failed while waiting for an acknowledgement: " + ex.Message);
            }

            if (reply is null)
            {
                return MllpSendResult.Failed("The peer closed the connection without acknowledging.");
            }

            return Interpret(reply, controlId);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or SocketException or System.Security.Authentication.AuthenticationException)
        {
            _logger.LogWarning(ex, "MLLP delivery to {Host}:{Port} failed.", options.Host, options.Port);
            return MllpSendResult.Failed("Transport failure: " + ex.Message);
        }
        finally
        {
            await stream.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Turns the peer's reply into a verdict, refusing anything that does not answer this message.
    /// </summary>
    /// <param name="reply">The reply payload, framing already stripped.</param>
    /// <param name="controlId">The control id we sent.</param>
    public static MllpSendResult Interpret(string reply, string controlId)
    {
        if (!Hl7Message.TryParse(reply, out Hl7Message? message, out string? parseError))
        {
            return MllpSendResult.Failed("The reply could not be read as HL7: " + parseError);
        }

        Hl7Segment? msa = message!.Segment("MSA");

        if (msa is null)
        {
            return MllpSendResult.Failed("The reply has no MSA segment, so it is not an acknowledgement.");
        }

        string code = msa.Field(1).Trim();
        string echoed = msa.Field(2).Trim();
        string? text = string.IsNullOrWhiteSpace(msa.Field(3)) ? null : msa.Field(3);

        if (echoed.Length > 0 && !string.Equals(echoed, controlId.Trim(), StringComparison.Ordinal))
        {
            // An acknowledgement for a different message proves the peer is alive and tells us nothing
            // about ours. Recording it as delivered is the defect this check exists to prevent.
            return MllpSendResult.Failed(
                "The acknowledgement echoed control id '" + echoed + "' instead of '" + controlId +
                "', so it does not confirm this message.");
        }

        return code switch
        {
            Hl7Ack.Accepted => MllpSendResult.Accepted(code, echoed, text),
            Hl7Ack.ApplicationError or Hl7Ack.ApplicationReject => MllpSendResult.Refused(code, echoed, text),
            _ => MllpSendResult.Refused(code, echoed,
                text ?? "the acknowledgement code is not one this gateway recognises")
        };
    }
}
