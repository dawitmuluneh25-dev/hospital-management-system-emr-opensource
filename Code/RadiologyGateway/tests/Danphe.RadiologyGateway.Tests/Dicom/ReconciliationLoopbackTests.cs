using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Dicom;
using Danphe.RadiologyGateway.Emr;
using Danphe.RadiologyGateway.Reconciliation;
using Danphe.RadiologyGateway.Security;
using DanpheEMR.Contracts.Radiology;
using FellowOakDicom;
using FellowOakDicom.Network;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Dicom;

/// <summary>
/// Proves the reconciliation path against a C-FIND responder and a stubbed EMR: the archive query is a
/// real association, the index read is a real HTTP envelope, and the report lands on disk.
/// </summary>
[Collection("dicom-scp")]
public sealed class ReconciliationLoopbackTests : IDisposable
{
    private readonly string _reports = Path.Combine(Path.GetTempPath(), "rig-rec-" + Guid.NewGuid().ToString("N"));
    private IDicomServer? _archiveServer;

    public void Dispose()
    {
        _archiveServer?.Dispose();
        CfindStubScp.Studies = Array.Empty<string>();

        try
        {
            if (Directory.Exists(_reports))
            {
                Directory.Delete(_reports, recursive: true);
            }
        }
        catch (IOException)
        {
            // A leftover temp directory is not a test failure.
        }
    }

    [Fact]
    public async Task CFind_ReturnsTheArchiveStudyList()
    {
        GatewayOptions options = ConfigureArchive(port: FreePort(), new[] { "1.2.1", "1.2.2" });

        var query = new DicomQueryClient(Options.Create(options));
        await query.EchoAsync(CancellationToken.None);
        ArchiveQueryResult result = await query.ListStudyUidsAsync(100, CancellationToken.None);

        Assert.False(result.Truncated);
        Assert.Equal(new[] { "1.2.1", "1.2.2" }, result.StudyInstanceUids.OrderBy(uid => uid));
    }

    [Fact]
    public async Task CFind_StopsAtTheCapAndSaysSo()
    {
        GatewayOptions options = ConfigureArchive(port: FreePort(), new[] { "1.2.1", "1.2.2", "1.2.3" });

        var query = new DicomQueryClient(Options.Create(options));
        ArchiveQueryResult result = await query.ListStudyUidsAsync(2, CancellationToken.None);

        // A capped sweep must never be mistaken for a complete one: it is reported as truncated.
        Assert.True(result.Truncated);
        Assert.Equal(2, result.StudyInstanceUids.Count);
    }

    [Fact]
    public async Task RunOnce_ComparesIndexWithArchiveAndWritesAReport()
    {
        GatewayOptions options = ConfigureArchive(port: FreePort(), new[] { "1.2.1", "9.9.9" });
        options.Reconciliation.Enabled = true;
        options.Reconciliation.ReportDirectory = _reports;

        // The index knows 1.2.1 and 1.2.2; the archive holds 1.2.1 and 9.9.9.
        var http = new StubEmrHandler(new[] { "1.2.1", "1.2.2" });
        var emr = new EmrIntegrationClient(
            new HttpClient(http) { BaseAddress = new Uri("https://emr.test/") },
            new ServiceTokenProvider(Options.Create(options), TimeProvider.System),
            Options.Create(options),
            NullLogger<EmrIntegrationClient>.Instance);

        var service = new ReconciliationService(
            Options.Create(options),
            emr,
            new DicomQueryClient(Options.Create(options)),
            new ReconciliationState(),
            TimeProvider.System,
            NullLogger<ReconciliationService>.Instance);

        ReconciliationResult result = await service.RunOnceAsync(CancellationToken.None);

        Assert.Equal(2, result.IndexCount);
        Assert.Equal(2, result.ArchiveCount);
        Assert.Equal(1, result.Matched);
        Assert.Equal(new[] { "1.2.2" }, result.MissingInArchive);
        Assert.Equal(new[] { "9.9.9" }, result.MissingInIndex);
        Assert.False(result.Clean);

        string report = Assert.Single(Directory.GetFiles(_reports, "reconciliation-*.json"));
        string json = await File.ReadAllTextAsync(report);
        Assert.Contains("1.2.2", json, StringComparison.Ordinal);
        Assert.Contains("9.9.9", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunOnce_PagesThroughEveryIndexRow()
    {
        GatewayOptions options = ConfigureArchive(port: FreePort(), new[] { "1.1", "1.2", "1.3", "1.4", "1.5" });
        options.Reconciliation.Enabled = true;
        options.Reconciliation.ReportDirectory = _reports;
        options.Reconciliation.PageSize = 2;

        var http = new StubEmrHandler(new[] { "1.1", "1.2", "1.3", "1.4", "1.5" });
        var emr = new EmrIntegrationClient(
            new HttpClient(http) { BaseAddress = new Uri("https://emr.test/") },
            new ServiceTokenProvider(Options.Create(options), TimeProvider.System),
            Options.Create(options),
            NullLogger<EmrIntegrationClient>.Instance);

        var service = new ReconciliationService(
            Options.Create(options),
            emr,
            new DicomQueryClient(Options.Create(options)),
            new ReconciliationState(),
            TimeProvider.System,
            NullLogger<ReconciliationService>.Instance);

        ReconciliationResult result = await service.RunOnceAsync(CancellationToken.None);

        // A paging bug would show up here as MissingInArchive entries.
        Assert.True(result.Clean);
        Assert.Equal(5, result.IndexCount);
        Assert.Equal(3, http.Requests);
    }

    private GatewayOptions ConfigureArchive(int port, string[] studies)
    {
        CfindStubScp.Studies = studies;

        new DicomSetupBuilder()
            .RegisterServices(services => services.AddFellowOakDicom().AddLogging())
            .SkipValidation()
            .Build();

        _archiveServer = DicomServerFactory.Create<CfindStubScp>("PACS_STUB", port);
        WaitForListener(port);

        var options = new GatewayOptions();

        // The stubbed EMR ignores the token, but the client refuses to build a request without a
        // usable key — which is the behaviour worth keeping.
        options.IntegrationToken.SigningKey = "test-signing-key-that-is-32-characters-long";
        options.Dicom.StorageDirectory = Path.Combine(_reports, "inbox");
        options.Pacs.Enabled = true;
        options.Pacs.Host = "127.0.0.1";
        options.Pacs.Port = port;
        options.Pacs.CallingAeTitle = "DANPHE_RIG";
        options.Pacs.CalledAeTitle = "PACS_STUB";
        return options;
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

    /// <summary>Serves the index page as the EMR would: a DanpheHTTPResponse envelope, keyset-paged.</summary>
    private sealed class StubEmrHandler : HttpMessageHandler
    {
        private readonly string[] _uids;

        public StubEmrHandler(string[] uids) => _uids = uids;

        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests++;

            string query = request.RequestUri?.Query ?? string.Empty;
            long after = ReadLong(query, "afterId");
            int take = (int)ReadLong(query, "take", 200);

            List<StudyIndexDto> rows = _uids
                .Select((uid, index) => new StudyIndexDto { StudyIndexId = index + 1, StudyInstanceUID = uid })
                .Where(row => row.StudyIndexId > after)
                .Take(take)
                .ToList();

            var envelope = new RadiologyResponseEnvelope<IList<StudyIndexDto>>
            {
                Status = "OK",
                Results = rows
            };

            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(envelope), Encoding.UTF8, "application/json")
            };

            return Task.FromResult(response);
        }

        private static long ReadLong(string query, string key, long fallback = 0)
        {
            foreach (string part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] pair = part.Split('=', 2);
                if (pair.Length == 2 && string.Equals(pair[0], key, StringComparison.OrdinalIgnoreCase))
                {
                    return long.TryParse(pair[1], out long value) ? value : fallback;
                }
            }

            return fallback;
        }
    }
}

/// <summary>Minimal archive that answers C-ECHO and a study-level C-FIND from a fixed list.</summary>
internal sealed class CfindStubScp : DicomService, IDicomServiceProvider, IDicomCFindProvider, IDicomCEchoProvider
{
    internal static IReadOnlyList<string> Studies { get; set; } = Array.Empty<string>();

    public CfindStubScp(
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
            if (context.AbstractSyntax == DicomUID.Verification
                || context.AbstractSyntax == DicomUID.StudyRootQueryRetrieveInformationModelFind)
            {
                context.AcceptTransferSyntaxes(DicomTransferSyntax.ImplicitVRLittleEndian);
                continue;
            }

            context.SetResult(DicomPresentationContextResult.RejectAbstractSyntaxNotSupported);
        }

        return SendAssociationAcceptAsync(association);
    }

    public async IAsyncEnumerable<DicomCFindResponse> OnCFindRequestAsync(DicomCFindRequest request)
    {
        foreach (string uid in Studies)
        {
            var dataset = new DicomDataset
            {
                { DicomTag.StudyInstanceUID, uid }
            };

            yield return new DicomCFindResponse(request, DicomStatus.Pending) { Dataset = dataset };
        }

        yield return new DicomCFindResponse(request, DicomStatus.Success);
        await Task.CompletedTask;
    }

    public Task<DicomCEchoResponse> OnCEchoRequestAsync(DicomCEchoRequest request)
        => Task.FromResult(new DicomCEchoResponse(request, DicomStatus.Success));

    public Task OnReceiveAssociationReleaseRequestAsync() => SendAssociationReleaseResponseAsync();

    public void OnReceiveAbort(DicomAbortSource source, DicomAbortReason reason)
    {
    }

    public void OnConnectionClosed(Exception? exception)
    {
    }
}
