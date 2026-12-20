using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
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
/// Two-hop proof of the outbound path with no vendor PACS: a synthetic modality stores into the
/// gateway's real SCP, the real queue records the debt, and the real forwarder pushes it to a stub
/// archive over a second TCP association.
/// </summary>
/// <remarks>
/// Both hops are real associations because the failure modes that matter — presentation-context
/// negotiation, the C-STORE response status, and a queue entry surviving a refused connection — only
/// exist on the wire.
/// </remarks>
[Collection("dicom-scp")]
public sealed class ForwardLoopbackTests : IDisposable
{
    private readonly string _storage = Path.Combine(Path.GetTempPath(), "rig-fwd-" + Guid.NewGuid().ToString("N"));
    private readonly DicomScpState _scpState = new();
    private IDicomServer? _gatewayServer;
    private IDicomServer? _pacsServer;

    public void Dispose()
    {
        _gatewayServer?.Dispose();
        _pacsServer?.Dispose();
        PacsStubScp.Reset();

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
    public async Task Store_ThenForward_ReachesTheArchiveWithTheSameInstance()
    {
        (DicomInbox inbox, DicomForwardQueue queue, GatewayOptions options) = CreateConfiguration();
        BuildContainer(options, inbox);

        int pacsPort = FreePort();
        options.Pacs.Port = pacsPort;
        StartPacs(pacsPort, accept: true);
        StartGateway(options);

        await StoreInstanceAsync(options.Dicom.Port);

        // The modality was told Success, so the debt to the archive must exist on disk.
        ForwardItem queued = Assert.Single(queue.EnumerateDue(DateTime.UtcNow));
        Assert.EndsWith(".dcm", queued.InstancePath);

        var forwarder = new DicomForwarder(Options.Create(options));
        await forwarder.SendAsync(queued.InstancePath, CancellationToken.None);
        queue.Complete(queued);

        DicomDataset received = Assert.Single(PacsStubScp.Received);
        Assert.Equal(SyntheticInstance.SopInstanceUid, received.GetSingleValue<string>(DicomTag.SOPInstanceUID));
        Assert.Equal(SyntheticInstance.StudyInstanceUid, received.GetSingleValue<string>(DicomTag.StudyInstanceUID));
        Assert.Equal("RAD-00000042", received.GetSingleValue<string>(DicomTag.AccessionNumber));

        Assert.Equal(0, queue.PendingCount());
        Assert.Equal(1, _scpState.InstancesReceived);
        _ = inbox;
    }

    [Fact]
    public async Task StudySurvivesARestartAndIsForwardedAfterwards()
    {
        (DicomInbox inbox, DicomForwardQueue queue, GatewayOptions options) = CreateConfiguration();
        BuildContainer(options, inbox);

        int pacsPort = FreePort();
        options.Pacs.Port = pacsPort;
        StartPacs(pacsPort, accept: true);
        StartGateway(options);

        await StoreInstanceAsync(options.Dicom.Port);
        Assert.Equal(1, queue.PendingCount());

        // Nothing was delivered yet, and then the process goes away. A new queue over the same
        // directory is what a restart looks like from the queue's point of view.
        _gatewayServer?.Dispose();
        _gatewayServer = null;

        var restartedQueue = new DicomForwardQueue(Options.Create(options), TimeProvider.System);
        ForwardItem survivor = Assert.Single(restartedQueue.EnumerateDue(DateTime.UtcNow));

        var forwarder = new DicomForwarder(Options.Create(options));
        await forwarder.SendAsync(survivor.InstancePath, CancellationToken.None);
        restartedQueue.Complete(survivor);

        Assert.Single(PacsStubScp.Received);
        Assert.Equal(0, restartedQueue.PendingCount());
    }

    [Fact]
    public async Task ArchiveRefusingTheInstance_IsAFailureNotADelivery()
    {
        (DicomInbox inbox, DicomForwardQueue queue, GatewayOptions options) = CreateConfiguration();
        BuildContainer(options, inbox);

        int pacsPort = FreePort();
        options.Pacs.Port = pacsPort;
        StartPacs(pacsPort, accept: false);
        StartGateway(options);

        await StoreInstanceAsync(options.Dicom.Port);

        ForwardItem queued = Assert.Single(queue.EnumerateDue(DateTime.UtcNow));
        var forwarder = new DicomForwarder(Options.Create(options));

        var failure = await Assert.ThrowsAsync<DicomForwardException>(
            () => forwarder.SendAsync(queued.InstancePath, CancellationToken.None));

        // 0x0110 is C-STORE "Processing Failure": the archive did not store the object, so Success is
        // the only status that may be reported as delivered.
        Assert.Contains("0x0110", failure.Message, StringComparison.OrdinalIgnoreCase);

        ForwardItem retried = queue.RecordFailure(queued, failure.Message, TimeSpan.Zero);
        Assert.Equal(1, retried.Attempts);
        Assert.Equal(1, queue.PendingCount());
    }

    [Fact]
    public async Task UnreachableArchive_KeepsTheStudyQueuedAndBacksOff()
    {
        (DicomInbox inbox, DicomForwardQueue queue, GatewayOptions options) = CreateConfiguration();
        BuildContainer(options, inbox);

        // Nothing listens here on purpose: this is the "PACS is down" case, not a stub refusal.
        options.Pacs.Port = FreePort();
        options.Pacs.Host = "127.0.0.1";
        StartGateway(options);

        await StoreInstanceAsync(options.Dicom.Port);
        ForwardItem queued = Assert.Single(queue.EnumerateDue(DateTime.UtcNow));

        var forwarder = new DicomForwarder(Options.Create(options));
        await Assert.ThrowsAnyAsync<Exception>(
            () => forwarder.SendAsync(queued.InstancePath, CancellationToken.None));

        ForwardItem retried = queue.RecordFailure(queued, "connection refused", TimeSpan.FromMinutes(5));

        // Nothing is lost: the pixels are still staged and the debt is still recorded.
        Assert.True(File.Exists(retried.InstancePath));
        Assert.Equal(1, retried.Attempts);
        Assert.Equal(1, queue.PendingCount());
        Assert.Empty(queue.EnumerateDue(DateTime.UtcNow));
        _ = inbox;
    }

    [Fact]
    public void ExhaustedAttempts_DeadLetterWithoutDeletingTheStudy()
    {
        var options = new GatewayOptions();
        options.Dicom.StorageDirectory = _storage;
        options.Pacs.Enabled = true;
        options.Pacs.MaxAttempts = 3;
        options.Pacs.Host = "127.0.0.1";
        options.Pacs.CalledAeTitle = "PACS_A";

        IOptions<GatewayOptions> wrapped = Options.Create(options);
        var inbox = new DicomInbox(wrapped);
        var queue = new DicomForwardQueue(wrapped, TimeProvider.System);

        string directory = Path.Combine(inbox.Root, "1.2.3", "1.2.3.4");
        Directory.CreateDirectory(directory);
        string instance = Path.Combine(directory, "1.2.3.4.5.dcm");
        File.WriteAllBytes(instance, new byte[] { 0 });

        queue.Enqueue(instance);

        for (int attempt = 1; attempt <= options.Pacs.MaxAttempts; attempt++)
        {
            ForwardItem due = Assert.Single(queue.EnumerateDue(DateTime.UtcNow));

            if (attempt >= options.Pacs.MaxAttempts)
            {
                queue.DeadLetter(due, "attempts exhausted");
            }
            else
            {
                queue.RecordFailure(due, "attempt failed", TimeSpan.Zero);
            }
        }

        Assert.Equal(0, queue.PendingCount());
        Assert.Equal(1, queue.DeadLetterCount());
        Assert.True(File.Exists(instance));
    }

    [Fact]
    public async Task ForwardingToAPlaceholderAeTitle_IsRefusedByConfiguration()
    {
        var options = new GatewayOptions();
        options.Pacs.Enabled = true;
        options.Pacs.Host = "pacs.local";
        options.Pacs.CalledAeTitle = DicomForwardOptions.PlaceholderCalledAe;

        IReadOnlyList<string> problems = options.Validate();

        Assert.Contains(problems, problem => problem.Contains("placeholder", StringComparison.OrdinalIgnoreCase));

        // And the gateway still treats it as unhealthy rather than forwarding into the void.
        Assert.NotEmpty(problems);
        await Task.CompletedTask;
    }

    private (DicomInbox Inbox, DicomForwardQueue Queue, GatewayOptions Options) CreateConfiguration()
    {
        var options = new GatewayOptions();
        options.Dicom.Enabled = true;
        options.Dicom.Port = FreePort();
        options.Dicom.AeTitle = "DANPHE_RIG";
        options.Dicom.StorageDirectory = _storage;
        options.Dicom.PatientIdIssuer = "HOSP01";

        options.Pacs.Enabled = true;
        options.Pacs.Host = "127.0.0.1";
        options.Pacs.CallingAeTitle = "DANPHE_RIG";
        options.Pacs.CalledAeTitle = "PACS_STUB";

        IOptions<GatewayOptions> wrapped = Options.Create(options);
        var queue = new DicomForwardQueue(wrapped, TimeProvider.System);
        var inbox = new DicomInbox(wrapped, queue);

        return (inbox, queue, options);
    }

    /// <summary>
    /// fo-dicom resolves every service constructor from one process-wide container, so it is built
    /// once per test — before any server is created — or the servers instantiate against a container
    /// that is about to be replaced.
    /// </summary>
    private void BuildContainer(GatewayOptions options, DicomInbox inbox)
    {
        IOptions<GatewayOptions> wrapped = Options.Create(options);

        new DicomSetupBuilder()
            .RegisterServices(services => services
                .AddFellowOakDicom()
                .AddLogging()
                .AddSingleton(inbox)
                .AddSingleton(_scpState)
                .AddSingleton(wrapped))
            .SkipValidation()
            .Build();
    }

    private void StartGateway(GatewayOptions options)
    {
        _gatewayServer = DicomServerFactory.Create<CStoreScp>("DANPHE_RIG", options.Dicom.Port);
        WaitForListener(options.Dicom.Port);
    }

    /// <summary>Blocks until something accepts connections, so a slow bind is not read as "keep-alive failure".</summary>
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

    private void StartPacs(int port, bool accept)
    {
        PacsStubScp.Reset();
        PacsStubScp.AcceptStores = accept;
        _pacsServer = DicomServerFactory.Create<PacsStubScp>("PACS_STUB", port);
        WaitForListener(port);
    }

    private static async Task StoreInstanceAsync(int gatewayPort)
    {
        var file = new DicomFile(SyntheticInstance.Build());
        IDicomClient client = DicomClientFactory.Create("127.0.0.1", gatewayPort, false, "CT_SCU", "DANPHE_RIG");
        await client.AddRequestAsync(new DicomCStoreRequest(file));
        await client.SendAsync().WaitAsync(TimeSpan.FromSeconds(30));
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
/// Stand-in archive that can accept or refuse each instance, so both the success path and the
/// "archive said no" path run without a vendor PACS.
/// </summary>
internal sealed class PacsStubScp : DicomService, IDicomServiceProvider, IDicomCStoreProvider
{
    private static readonly ConcurrentQueue<DicomDataset> Stores = new();

    /// <summary>Datasets the stub accepted, in arrival order.</summary>
    internal static IReadOnlyCollection<DicomDataset> Received => Stores.ToArray();

    /// <summary>When false, every C-STORE is answered with ProcessingFailure.</summary>
    internal static bool AcceptStores { get; set; } = true;

    internal static void Reset() => Stores.Clear();

    public PacsStubScp(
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
            if (context.AbstractSyntax == DicomUID.Verification)
            {
                context.AcceptTransferSyntaxes(DicomTransferSyntax.ImplicitVRLittleEndian);
                continue;
            }

            if (context.AbstractSyntax.StorageCategory != DicomStorageCategory.None)
            {
                context.AcceptTransferSyntaxes(context.GetTransferSyntaxes().ToArray());
                continue;
            }

            context.SetResult(DicomPresentationContextResult.RejectAbstractSyntaxNotSupported);
        }

        return SendAssociationAcceptAsync(association);
    }

    public Task<DicomCStoreResponse> OnCStoreRequestAsync(DicomCStoreRequest request)
    {
        if (!AcceptStores)
        {
            return Task.FromResult(new DicomCStoreResponse(request, DicomStatus.ProcessingFailure));
        }

        Stores.Enqueue(request.Dataset);
        return Task.FromResult(new DicomCStoreResponse(request, DicomStatus.Success));
    }

    public Task OnCStoreRequestExceptionAsync(string tempFileName, Exception e) => Task.CompletedTask;

    public Task OnReceiveAssociationReleaseRequestAsync() => SendAssociationReleaseResponseAsync();

    public void OnReceiveAbort(DicomAbortSource source, DicomAbortReason reason)
    {
    }

    public void OnConnectionClosed(Exception? exception)
    {
    }
}
