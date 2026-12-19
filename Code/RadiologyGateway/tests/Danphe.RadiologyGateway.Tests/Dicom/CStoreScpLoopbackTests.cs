using System.Net;
using System.Net.Sockets;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Dicom;
using FellowOakDicom;
using FellowOakDicom.Network;
using FellowOakDicom.Network.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Dicom;

/// <summary>
/// End-to-end proof of the inbound DIMSE path with no PACS involved: a fo-dicom SCU stores one
/// instance into the gateway's own SCP over a real TCP association.
/// </summary>
/// <remarks>
/// This is deliberately a network test, not a unit test around the SCP class. The parts that fail in
/// production are association negotiation, presentation-context acceptance and the write-before-ack
/// ordering — none of which a direct method call exercises.
/// </remarks>
[Collection("dicom-scp")]
public sealed class CStoreScpLoopbackTests : IDisposable
{
    private readonly string _storage = Path.Combine(Path.GetTempPath(), "rig-scp-" + Guid.NewGuid().ToString("N"));
    private readonly DicomScpState _state = new();
    private IDicomServer? _server;

    public void Dispose()
    {
        _server?.Dispose();

        try
        {
            if (Directory.Exists(_storage))
            {
                Directory.Delete(_storage, recursive: true);
            }
        }
        catch (IOException)
        {
            // A leftover temp directory is not a test failure.
        }
    }

    [Fact]
    public async Task Store_WritesTheInstanceAndQueuesItsRegistration()
    {
        int port = FreePort();
        DicomInbox inbox = StartServer(port, allowedCallingAe: Array.Empty<string>());

        await SendInstanceAsync(port, "CT_SCU");

        Assert.Equal(1, _state.InstancesReceived);
        Assert.Equal(0, _state.InstancesRejected);

        // The object is on disk...
        string[] instances = Directory.GetFiles(_storage, "*.dcm", SearchOption.AllDirectories);
        Assert.Single(instances);

        // ...and the registration is queued, not assumed.
        PendingRegistration pending = Assert.Single(inbox.EnumeratePending());
        Assert.Equal(SyntheticInstance.StudyInstanceUid, pending.Registration.StudyInstanceUID);
        Assert.Equal("RAD-00000042", pending.Registration.AccessionNumber);
        Assert.Equal("CT", pending.Registration.Modality);

        // Dropping the marker is what records a successful registration.
        inbox.MarkRegistered(pending);
        Assert.Empty(inbox.EnumeratePending());
    }

    [Fact]
    public async Task Store_FromAnUnlistedCallingAe_IsRejected()
    {
        int port = FreePort();
        DicomInbox inbox = StartServer(port, allowedCallingAe: new[] { "MR_SCU" });

        await Assert.ThrowsAnyAsync<DicomException>(() => SendInstanceAsync(port, "CT_SCU"));

        Assert.Equal(0, _state.InstancesReceived);
        Assert.Equal(1, _state.InstancesRejected);
        Assert.Empty(inbox.EnumeratePending());
    }

    [Fact]
    public async Task Echo_SucceedsWithoutStoringAnything()
    {
        int port = FreePort();
        DicomInbox inbox = StartServer(port, allowedCallingAe: Array.Empty<string>());

        IDicomClient client = DicomClientFactory.Create("127.0.0.1", port, false, "NETCHECK", "DANPHE_RIG");
        await client.AddRequestAsync(new DicomCEchoRequest());
        await client.SendAsync().WaitAsync(Timeout());

        Assert.Equal(0, _state.InstancesReceived);
        Assert.Empty(inbox.EnumeratePending());
    }

    private DicomInbox StartServer(int port, string[] allowedCallingAe)
    {
        var options = new GatewayOptions();
        options.Dicom.Enabled = true;
        options.Dicom.Port = port;
        options.Dicom.AeTitle = "DANPHE_RIG";
        options.Dicom.StorageDirectory = _storage;
        options.Dicom.AllowedCallingAeTitles = allowedCallingAe;
        options.Dicom.PatientIdIssuer = "HOSP01";

        var inbox = new DicomInbox(Options.Create(options));

        // fo-dicom resolves the SCP constructor from its own container, so the same instances the
        // app would share are registered here by identity.
        new DicomSetupBuilder()
            .RegisterServices(services => services
                .AddFellowOakDicom()
                .AddLogging()
                .AddSingleton(inbox)
                .AddSingleton(_state)
                .AddSingleton<IOptions<GatewayOptions>>(Options.Create(options)))
            .SkipValidation()
            .Build();

        _server = DicomServerFactory.Create<CStoreScp>("DANPHE_RIG", port);
        return inbox;
    }

    private static async Task SendInstanceAsync(int port, string callingAe)
    {
        var file = new DicomFile(SyntheticInstance.Build());
        IDicomClient client = DicomClientFactory.Create("127.0.0.1", port, false, callingAe, "DANPHE_RIG");
        await client.AddRequestAsync(new DicomCStoreRequest(file));
        await client.SendAsync().WaitAsync(Timeout());
    }

    private static TimeSpan Timeout() => TimeSpan.FromSeconds(30);

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}

/// <summary>Serialises the loopback tests: fo-dicom's service container is process-wide.</summary>
[CollectionDefinition("dicom-scp", DisableParallelization = true)]
public sealed class DicomScpCollection
{
}
