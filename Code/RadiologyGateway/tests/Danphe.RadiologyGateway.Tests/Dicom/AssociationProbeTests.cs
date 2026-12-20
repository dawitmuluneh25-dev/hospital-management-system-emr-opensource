using System.Net;
using System.Net.Sockets;
using System.Text;
using Danphe.RadiologyGateway.Dicom;
using FellowOakDicom;
using FellowOakDicom.Network;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Dicom;

/// <summary>
/// Validates the hand-written UL PDUs against a real fo-dicom peer: the stub accepts a configured set
/// of abstract syntaxes and rejects the rest, so a parser bug shows up as a wrong verdict.
/// </summary>
[Collection("dicom-scp")]
public sealed class AssociationProbeTests : IDisposable
{
    private IDicomServer? _server;

    public void Dispose() => _server?.Dispose();

    [Fact]
    public async Task Probe_ReportsWhatTheArchiveAcceptsAndRejects()
    {
        int port = StartArchive(new[]
        {
            DicomUID.Verification.UID,
            DicomUID.CTImageStorage.UID
        });

        var probe = new DicomAssociationProbe();

        AssociationProbe result = await probe.ProbeAsync(
            "127.0.0.1",
            port,
            "DANPHE_RIG_QR",
            "PACS_STUB",
            useTls: false,
            new[]
            {
                (DicomUID.Verification.UID, DicomTransferSyntax.ImplicitVRLittleEndian.UID.UID),
                (DicomUID.CTImageStorage.UID, DicomTransferSyntax.ImplicitVRLittleEndian.UID.UID),
                (DicomUID.MRImageStorage.UID, DicomTransferSyntax.ImplicitVRLittleEndian.UID.UID)
            },
            timeoutMs: 15000,
            CancellationToken.None);

        Assert.True(result.Associated, result.Failure);

        ContextProbe verification = result.Contexts.Single(c => c.SopClassUid == DicomUID.Verification.UID);
        ContextProbe ct = result.Contexts.Single(c => c.SopClassUid == DicomUID.CTImageStorage.UID);
        ContextProbe mr = result.Contexts.Single(c => c.SopClassUid == DicomUID.MRImageStorage.UID);

        Assert.True(verification.Accepted);
        Assert.True(ct.Accepted);

        // The important half: a rejected abstract syntax must be reported as "not supported", not as a
        // silent success. 3 is the PS3.8 code the archive sends back.
        Assert.False(mr.Accepted);
        Assert.Equal(3, mr.Result);
        Assert.Equal("abstract syntax not supported", mr.Reason);
    }

    [Fact]
    public async Task Probe_ReportsAnUnreachableArchiveWithoutThrowing()
    {
        int closedPort = FreePort();
        var probe = new DicomAssociationProbe();

        AssociationProbe result = await probe.ProbeAsync(
            "127.0.0.1",
            closedPort,
            "DANPHE_RIG_QR",
            "PACS_STUB",
            useTls: false,
            new[] { (DicomUID.Verification.UID, DicomTransferSyntax.ImplicitVRLittleEndian.UID.UID) },
            timeoutMs: 5000,
            CancellationToken.None);

        Assert.False(result.Associated);
        Assert.False(string.IsNullOrWhiteSpace(result.Failure));
        Assert.Empty(result.Contexts);
    }

    [Fact]
    public async Task Probe_RefusesMoreContextsThanOneAssociationShouldPropose()
    {
        var probe = new DicomAssociationProbe();
        var contexts = Enumerable
            .Range(0, DicomAssociationProbe.MaxContextsPerAssociation + 1)
            .Select(_ => (DicomUID.Verification.UID, DicomTransferSyntax.ImplicitVRLittleEndian.UID.UID))
            .ToArray();

        await Assert.ThrowsAsync<ArgumentException>(() => probe.ProbeAsync(
            "127.0.0.1",
            1,
            "DANPHE_RIG_QR",
            "PACS_STUB",
            useTls: false,
            contexts,
            timeoutMs: 1000,
            CancellationToken.None));
    }

    private int StartArchive(string[] acceptedAbstractSyntaxes)
    {
        int port = FreePort();
        NegotiationStubScp.Accepted = acceptedAbstractSyntaxes;

        new DicomSetupBuilder()
            .RegisterServices(services => services.AddFellowOakDicom().AddLogging())
            .SkipValidation()
            .Build();

        _server = DicomServerFactory.Create<NegotiationStubScp>("PACS_STUB", port);
        WaitForListener(port);
        return port;
    }

    private static void WaitForListener(int port)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);

        while (DateTime.UtcNow < deadline)
        {
            try
            {
                using var probe = new TcpClient();
                probe.Connect(IPAddress.Loopback, port);
                return;
            }
            catch (SocketException)
            {
                Thread.Sleep(100);
            }
        }

        throw new InvalidOperationException($"Nothing is listening on port {port}.");
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}

/// <summary>
/// Archive stand-in that accepts only the abstract syntaxes it was told to accept. Sending nothing is
/// part of the contract: the probe must never transmit an object.
/// </summary>
internal sealed class NegotiationStubScp : DicomService, IDicomServiceProvider
{
    internal static IReadOnlyList<string> Accepted { get; set; } = Array.Empty<string>();

    /// <summary>Counts C-STORE requests, which a negotiation probe must leave at zero.</summary>
    internal static int StoresReceived { get; set; }

    public NegotiationStubScp(
        INetworkStream stream,
        Encoding fallbackEncoding,
        ILogger log,
        DicomServiceDependencies dependencies)
        : base(stream, fallbackEncoding, log, dependencies)
    {
    }

    public Task OnReceiveAssociationRequestAsync(DicomAssociation association)
    {
        foreach (DicomPresentationContext context in association.PresentationContexts)
        {
            if (Accepted.Contains(context.AbstractSyntax.UID, StringComparer.Ordinal))
            {
                context.AcceptTransferSyntaxes(context.GetTransferSyntaxes().ToArray());
                continue;
            }

            // Rejecting with "abstract syntax not supported" is what a real archive does for a SOP
            // class it does not implement; the probe has to read that back correctly.
            context.SetResult(DicomPresentationContextResult.RejectAbstractSyntaxNotSupported);
        }

        return SendAssociationAcceptAsync(association);
    }

    public Task OnReceiveAssociationReleaseRequestAsync() => SendAssociationReleaseResponseAsync();

    public void OnReceiveAbort(DicomAbortSource source, DicomAbortReason reason)
    {
    }

    public void OnConnectionClosed(Exception? exception)
    {
    }
}
