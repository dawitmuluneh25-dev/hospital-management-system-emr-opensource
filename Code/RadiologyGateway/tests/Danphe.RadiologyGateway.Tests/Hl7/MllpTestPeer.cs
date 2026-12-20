using System.Net;
using System.Net.Sockets;
using Danphe.RadiologyGateway.Hl7;

namespace Danphe.RadiologyGateway.Tests.Hl7;

/// <summary>
/// A loopback MLLP peer for the sender's tests: it accepts one connection at a time, reads one message,
/// and answers with whatever the test says.
/// </summary>
/// <remarks>
/// A real socket rather than a mocked stream, because the behaviour that matters here — framing, a peer
/// that closes early, a peer that never answers — only exists at the socket level. The peer is a test
/// double for a RIS, and it is written with the same <see cref="MllpReader"/> the gateway uses, which is
/// a real limitation worth stating: it cannot catch a bug that is symmetric in both directions. The
/// third-party proof of that is the dcm4che <c>hl7rcv</c> run, not this.
/// </remarks>
internal sealed class MllpTestPeer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly Func<string, string?>? _respond;
    private readonly CancellationTokenSource _cts = new();
    private readonly List<string> _received = new();
    private readonly Task _acceptLoop;

    private MllpTestPeer(TcpListener listener, Func<string, string?>? respond)
    {
        _listener = listener;
        _respond = respond;
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    /// <summary>Port the peer is listening on.</summary>
    public int Port { get; }

    /// <summary>Messages the peer received, in order.</summary>
    public IReadOnlyList<string> Received
    {
        get
        {
            lock (_received)
            {
                return _received.ToList();
            }
        }
    }

    /// <summary>
    /// Starts a peer that answers each message with <paramref name="respond"/>.
    /// </summary>
    /// <param name="respond">
    /// Returns the reply payload, or null to close without answering. Pass null for the whole delegate
    /// to accept and read the message but never reply, which is what a hung RIS looks like.
    /// </param>
    public static MllpTestPeer Start(Func<string, string?>? respond)
    {
        TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return new MllpTestPeer(listener, respond);
    }

    /// <summary>Builds an acknowledgement the way a well-behaved receiver would.</summary>
    public static string Ack(string controlId, string code = "AA", string? text = null)
    {
        string message =
            "MSH|^~\\&|RIS|RISFAC|DANPHE_RIG|DANPHE|20261220120000||ACK^R01|ACK" + Guid.NewGuid().ToString("N")[..8] +
            "|P|2.5.1\rMSA|" + code + "|" + controlId;

        if (!string.IsNullOrWhiteSpace(text))
        {
            message += "|" + text;
        }

        return message + "\r";
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;

            try
            {
                client = await _listener.AcceptTcpClientAsync(_cts.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }

            _ = Task.Run(() => HandleAsync(client));
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                MllpReader reader = new MllpReader(stream, 4 * 1024 * 1024);

                string? message = await reader.ReadMessageAsync(_cts.Token).ConfigureAwait(false);

                if (message is null)
                {
                    return;
                }

                lock (_received)
                {
                    _received.Add(message);
                }

                if (_respond is null)
                {
                    // Read it, answer nothing, hold the socket open: the sender must time out rather
                    // than decide the silence was consent.
                    await Task.Delay(Timeout.Infinite, _cts.Token).ConfigureAwait(false);
                    return;
                }

                string? reply = _respond(message);

                if (reply is null)
                {
                    return;
                }

                await stream.WriteAsync(MllpFraming.Wrap(reply), _cts.Token).ConfigureAwait(false);
                await stream.FlushAsync(_cts.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException)
            {
                // The test finished first; nothing to report.
            }
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _listener.Stop();

        try
        {
            await _acceptLoop.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }

        _cts.Dispose();
    }
}
