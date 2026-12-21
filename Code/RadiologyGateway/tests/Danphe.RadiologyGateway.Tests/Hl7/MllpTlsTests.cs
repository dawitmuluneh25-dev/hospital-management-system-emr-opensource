using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Hl7;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Hl7;

/// <summary>
/// The TLS path for outbound MLLP, against a real handshake rather than a mocked stream.
/// </summary>
/// <remarks>
/// Two things are being pinned here, and the second matters more than the first. A certificate path that
/// only works because validation is switched off is not a certificate path: it is cleartext with extra
/// steps. So the tests check that a handshake succeeds when the caller has deliberately allowed an
/// untrusted certificate, and that it fails when it has not.
/// </remarks>
public sealed class MllpTlsTests
{
    private const string Ack =
        "MSH|^~\\&|RIS|RISFAC|DANPHE|DANPHE|20261221120000||ACK^R01|ACK-1|P|2.5.1\rMSA|AA|CTRL-1\r";

    [Fact]
    public async Task A_tls_peer_is_delivered_to_when_the_caller_allows_its_certificate()
    {
        using X509Certificate2 certificate = SelfSigned();

        await using TlsPeer peer = TlsPeer.Start(certificate);

        MllpClient client = new(NullLogger<MllpClient>.Instance);

        MllpSendResult result = await client.SendAsync(
            "MSH|^~\\&|DANPHE|DANPHE|RIS|RISFAC|20261221120000||ORU^R01|CTRL-1|P|2.5.1\r",
            "CTRL-1",
            Options(peer.Port, useTls: true, allowUntrusted: true),
            CancellationToken.None);

        Assert.True(result.Delivered, result.Error);
        Assert.Equal("AA", result.AckCode);
        Assert.Single(peer.Received);
    }

    [Fact]
    public async Task A_tls_peer_with_an_untrusted_certificate_is_refused_when_validation_is_on()
    {
        using X509Certificate2 certificate = SelfSigned();

        await using TlsPeer peer = TlsPeer.Start(certificate);

        MllpClient client = new(NullLogger<MllpClient>.Instance);

        MllpSendResult result = await client.SendAsync(
            "MSH|^~\\&|DANPHE|DANPHE|RIS|RISFAC|20261221120000||ORU^R01|CTRL-1|P|2.5.1\r",
            "CTRL-1",
            Options(peer.Port, useTls: true, allowUntrusted: false),
            CancellationToken.None);

        // Not delivered, and the message never reached the peer: the handshake stopped it.
        Assert.False(result.Delivered);
        Assert.NotNull(result.Error);
        Assert.Empty(peer.Received);
    }

    [Fact]
    public async Task A_tls_peer_is_not_reachable_in_cleartext()
    {
        using X509Certificate2 certificate = SelfSigned();

        await using TlsPeer peer = TlsPeer.Start(certificate);

        MllpClient client = new(NullLogger<MllpClient>.Instance);

        MllpSendResult result = await client.SendAsync(
            "MSH|^~\\&|DANPHE|DANPHE|RIS|RISFAC|20261221120000||ORU^R01|CTRL-1|P|2.5.1\r",
            "CTRL-1",
            Options(peer.Port, useTls: false, allowUntrusted: true),
            CancellationToken.None);

        Assert.False(result.Delivered);
        Assert.Empty(peer.Received);
    }

    private static Hl7OutboundOptions Options(int port, bool useTls, bool allowUntrusted)
    {
        return new Hl7OutboundOptions
        {
            Enabled = true,
            Host = "127.0.0.1",
            Port = port,
            UseTls = useTls,
            AllowUntrustedCertificate = allowUntrusted,
            ReceivingApplication = "RIS",
            ReceivingFacility = "RISFAC",
            ConnectTimeoutSeconds = 10,
            AckTimeoutSeconds = 10
        };
    }

    /// <summary>
    /// A self-signed certificate for the handshake. Exported and re-imported as PFX so the private key is
    /// usable by <see cref="SslStream"/>, which is the part that silently fails when done the obvious way.
    /// </summary>
    private static X509Certificate2 SelfSigned()
    {
        using RSA rsa = RSA.Create(2048);
        CertificateRequest request = new("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        using X509Certificate2 ephemeral = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(1));

        return new X509Certificate2(
            ephemeral.Export(X509ContentType.Pfx),
            (string?)null,
            X509KeyStorageFlags.Exportable);
    }

    /// <summary>An MLLP peer that speaks TLS, for the client to fail against honestly.</summary>
    private sealed class TlsPeer : IAsyncDisposable
    {
        private readonly TcpListener _listener;
        private readonly X509Certificate2 _certificate;
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _loop;
        private readonly List<string> _received = new();

        private TlsPeer(TcpListener listener, X509Certificate2 certificate)
        {
            _listener = listener;
            _certificate = certificate;
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            _loop = AcceptAsync();
        }

        public int Port { get; }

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

        public static TlsPeer Start(X509Certificate2 certificate)
        {
            TcpListener listener = new(IPAddress.Loopback, 0);
            listener.Start();

            return new TlsPeer(listener, certificate);
        }

        private async Task AcceptAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                TcpClient client;

                try
                {
                    client = await _listener.AcceptTcpClientAsync(_cts.Token);
                }
                catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
                {
                    return;
                }

                _ = HandleAsync(client);
            }
        }

        private async Task HandleAsync(TcpClient client)
        {
            using (client)
            {
                SslStream ssl = new(client.GetStream(), leaveInnerStreamOpen: false);

                try
                {
                    await ssl.AuthenticateAsServerAsync(_certificate, clientCertificateRequired: false, checkCertificateRevocation: false);

                    MllpReader reader = new(ssl, 1024 * 1024);
                    string? message = await reader.ReadMessageAsync(_cts.Token);

                    if (message is null)
                    {
                        return;
                    }

                    lock (_received)
                    {
                        _received.Add(message);
                    }

                    await ssl.WriteAsync(MllpFraming.Wrap(Ack), _cts.Token);
                    await ssl.FlushAsync(_cts.Token);
                }
                catch (Exception ex) when (ex is IOException or AuthenticationException or OperationCanceledException)
                {
                    // A refused handshake lands here, which is the point of one of the tests.
                }
                finally
                {
                    await ssl.DisposeAsync();
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            _cts.Cancel();
            _listener.Stop();

            try
            {
                await _loop;
            }
            catch (OperationCanceledException)
            {
                // Expected on shutdown.
            }

            _cts.Dispose();
        }
    }
}
