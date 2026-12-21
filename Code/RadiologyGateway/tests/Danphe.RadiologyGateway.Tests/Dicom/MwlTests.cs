using System.Net;
using System.Net.Sockets;
using System.Text;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Dicom;
using Danphe.RadiologyGateway.Emr;
using Danphe.RadiologyGateway.Security;
using DanpheEMR.Contracts.Radiology;
using FellowOakDicom;
using FellowOakDicom.Network;
using FellowOakDicom.Network.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Dicom;

/// <summary>
/// The worklist listener: field mapping first, then a real C-FIND over TCP.
/// </summary>
/// <remarks>
/// The mapping tests matter more than they look. A worklist response that puts the patient name in the
/// wrong component or the date in the wrong format does not fail — it prints the wrong thing on a
/// modality console, and the technologist works from it.
/// </remarks>
[Collection("dicom-scp")]
public sealed class MwlTests : IDisposable
{
    private readonly List<IDicomServer> _servers = new();

    public void Dispose()
    {
        foreach (IDicomServer server in _servers)
        {
            server.Dispose();
        }
    }

    private const string Key = "0123456789abcdef0123456789abcdef-integration";
    private const string StationAe = "CT_ROOM1";

    // ---------------------------------------------------------------------------------------------
    // Mapping
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void ToDataset_PutsEveryValueAtItsNumberedTag()
    {
        MwlWorklistService service = CreateService(new StubHandler(HttpStatusCode.OK, Envelope("[]")));

        WorklistItemDto item = Item();
        DicomDataset dataset = service.ToDataset(item, "CT", StationAe, "DANPHE");

        Assert.Equal("RAD-00000042", dataset.GetSingleValue<string>(DicomTag.AccessionNumber));
        Assert.Equal("CT", dataset.GetSingleValue<string>(DicomTag.Modality));
        Assert.Equal("2505000001", dataset.GetSingleValue<string>(DicomTag.PatientID));
        Assert.Equal("Friday^Test", dataset.GetSingleValue<string>(DicomTag.PatientName));
        Assert.Equal("19800101", dataset.GetSingleValue<string>(DicomTag.PatientBirthDate));
        Assert.Equal("M", dataset.GetSingleValue<string>(DicomTag.PatientSex));
        Assert.Equal("ROUTINE", dataset.GetSingleValue<string>(DicomTag.RequestedProcedurePriority));
        Assert.Equal("RAD-00000042", dataset.GetSingleValue<string>(DicomTag.RequestedProcedureID));

        DicomDataset step = dataset.GetSequence(DicomTag.ScheduledProcedureStepSequence).Items[0];
        Assert.Equal(StationAe, step.GetSingleValue<string>(DicomTag.ScheduledStationAETitle));
        Assert.Equal("20261221", step.GetSingleValue<string>(DicomTag.ScheduledProcedureStepStartDate));
        Assert.Equal("093000", step.GetSingleValue<string>(DicomTag.ScheduledProcedureStepStartTime));
        Assert.Equal("SCHEDULED", step.GetSingleValue<string>(DicomTag.ScheduledProcedureStepStatus));
        Assert.Equal("CT SCAN", step.GetSingleValue<string>(DicomTag.ScheduledProcedureStepDescription));
        Assert.Equal("RAD-00000042-1", step.GetSingleValue<string>(DicomTag.ScheduledProcedureStepID));

        DicomDataset protocol = step.GetSequence(DicomTag.ScheduledProtocolCodeSequence).Items[0];
        Assert.Equal("CT01", protocol.GetSingleValue<string>(DicomTag.CodeValue));
        Assert.Equal("L", protocol.GetSingleValue<string>(DicomTag.CodingSchemeDesignator));
    }

    [Fact]
    public void ToDataset_DoesNotWriteFieldsTheEmrDoesNotHave()
    {
        MwlWorklistService service = CreateService(new StubHandler(HttpStatusCode.OK, Envelope("[]")));

        WorklistItemDto item = Item();
        item.BirthDate = null;
        item.Sex = null;
        item.ProcedureCode = null;
        item.Location = null;

        DicomDataset dataset = service.ToDataset(item, "CT", StationAe, "DANPHE");

        // An empty (0010,0030) is a claim that the birth date is blank; an absent one is the truth.
        Assert.False(dataset.Contains(DicomTag.PatientBirthDate));
        Assert.False(dataset.Contains(DicomTag.PatientSex));

        DicomDataset step = dataset.GetSequence(DicomTag.ScheduledProcedureStepSequence).Items[0];
        Assert.False(step.Contains(DicomTag.ScheduledProtocolCodeSequence));
        Assert.False(step.Contains(DicomTag.ScheduledProcedureStepLocation));
    }

    [Fact]
    public void ToDataset_ClipsValuesToTheirVrLength()
    {
        MwlWorklistService service = CreateService(new StubHandler(HttpStatusCode.OK, Envelope("[]")));

        WorklistItemDto item = Item();
        item.PatientId = new string('9', 200);
        item.RequestedProcedureDescription = new string('D', 200);

        DicomDataset dataset = service.ToDataset(item, "CT", StationAe, "DANPHE");

        Assert.Equal(64, dataset.GetSingleValue<string>(DicomTag.PatientID).Length);
        Assert.Equal(64, dataset.GetSingleValue<string>(DicomTag.RequestedProcedureDescription).Length);
    }

    [Fact]
    public void ToDataset_KeepsPriorityInsideTheValuesDicomAllows()
    {
        MwlWorklistService service = CreateService(new StubHandler(HttpStatusCode.OK, Envelope("[]")));

        WorklistItemDto item = Item();
        item.Priority = "screaming";

        DicomDataset dataset = service.ToDataset(item, "CT", StationAe, "DANPHE");

        Assert.Equal("ROUTINE", dataset.GetSingleValue<string>(DicomTag.RequestedProcedurePriority));
    }

    // ---------------------------------------------------------------------------------------------
    // Query keys
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void BuildQuery_ReadsModalityAndDateRangeFromTheStandardQueryModel()
    {
        MwlWorklistService service = CreateService(new StubHandler(HttpStatusCode.OK, Envelope("[]")));

        DicomCFindRequest request = WorklistRequest("CT", "20261201-20261231");

        WorklistQueryDto query = service.BuildQuery(request);

        Assert.Equal("CT", query.Modality);
        Assert.Equal(new DateTime(2026, 12, 1), query.FromDate);
        Assert.Equal(new DateTime(2026, 12, 31), query.ToDate);
        Assert.Equal(200, query.Take);
    }

    [Fact]
    public void BuildQuery_FallsBackToTheConfiguredWindowWhenNoDateIsAsked()
    {
        MwlWorklistService service = CreateService(new StubHandler(HttpStatusCode.OK, Envelope("[]")), new FixedClock(new DateTimeOffset(2026, 12, 21, 6, 0, 0, TimeSpan.Zero)));

        DicomCFindRequest request = WorklistRequest(null, null);

        WorklistQueryDto query = service.BuildQuery(request);

        Assert.Null(query.Modality);
        Assert.Equal(new DateTime(2026, 12, 21), query.FromDate);
        Assert.Equal(new DateTime(2026, 12, 28), query.ToDate);
    }

    // ---------------------------------------------------------------------------------------------
    // The listener, over a real association
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Cfind_ReturnsTheScheduledStepsAsMatchingResponses()
    {
        int port = FreePort();
        MwlState state = StartListener(port, new StubHandler(HttpStatusCode.OK, WorklistEnvelope()));

        List<DicomDataset> matches = await QueryAsync(port, WorklistRequest("CT", "20261221"));

        Assert.Equal(2, matches.Count);
        Assert.Equal("RAD-00000042", matches[0].GetSingleValue<string>(DicomTag.AccessionNumber));
        Assert.Equal("CT", matches[0].GetSingleValue<string>(DicomTag.Modality));
        Assert.Equal("RAD-00000043", matches[1].GetSingleValue<string>(DicomTag.AccessionNumber));

        Assert.Equal(1, state.Queries);
        Assert.Equal(2, state.ItemsReturned);
        Assert.Equal(0, state.Failures);
    }

    [Fact]
    public async Task Cfind_WhenTheEmrRefuses_AnswersFailureRatherThanAnEmptyList()
    {
        int port = FreePort();
        StartListener(port, new StubHandler(HttpStatusCode.ServiceUnavailable,
            "{\"Results\":null,\"Status\":\"Failed\",\"ErrorMessage\":\"Radiology integration is disabled by configuration flag 'Radiology.Integration.Worklist'.\"}"));

        DicomStatus status = await QueryStatusAsync(port, WorklistRequest("CT", "20261221"));

        // The distinction this asserts is the point of the whole class: an empty success would tell the
        // technologist the day is clear when the gateway could not ask.
        Assert.NotEqual(DicomStatus.Success, status);
        Assert.Equal(DicomStatus.ProcessingFailure, status);
    }

    [Fact]
    public async Task Cfind_ForAnotherStation_ReturnsNothing()
    {
        int port = FreePort();
        StartListener(port, new StubHandler(HttpStatusCode.OK, WorklistEnvelope()));

        DicomCFindRequest request = WorklistRequest("CT", "20261221");
        DicomDataset step = request.Dataset.GetSequence(DicomTag.ScheduledProcedureStepSequence).Items[0];
        step.AddOrUpdate(DicomTag.ScheduledStationAETitle, "MR_ROOM9");

        List<DicomDataset> matches = await QueryAsync(port, request);

        Assert.Empty(matches);
    }

    [Fact]
    public async Task Cfind_SendsTheQueryWindowTheCallerAskedFor()
    {
        int port = FreePort();
        var handler = new StubHandler(HttpStatusCode.OK, WorklistEnvelope());
        StartListener(port, handler);

        await QueryAsync(port, WorklistRequest("CT", "20261201-20261205"));

        string query = handler.LastRequest!.RequestUri!.Query;
        Assert.Contains("modality=CT", query);
        Assert.Contains("from=2026-12-01", query);
        Assert.Contains("to=2026-12-05", query);
    }

    [Fact]
    public async Task Echo_SucceedsWithoutAskingTheEmr()
    {
        int port = FreePort();
        var handler = new StubHandler(HttpStatusCode.OK, WorklistEnvelope());
        StartListener(port, handler);

        IDicomClient client = DicomClientFactory.Create("127.0.0.1", port, false, StationAe, "DANPHE_MWL");
        await client.AddRequestAsync(new DicomCEchoRequest());
        await client.SendAsync().WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Null(handler.LastRequest);
    }

    // ---------------------------------------------------------------------------------------------
    // Fixtures
    // ---------------------------------------------------------------------------------------------

    private static WorklistItemDto Item()
    {
        return new WorklistItemDto
        {
            ImagingRequisitionId = 42,
            AccessionNumber = "RAD-00000042",
            ScheduledProcedureStepId = "RAD-00000042-1",
            PatientId = "2505000001",
            PatientName = "Friday^Test",
            BirthDate = "19800101",
            Sex = "M",
            Modality = "CT",
            ImagingTypeName = "CT-Sacan",
            ScheduledStart = new DateTime(2026, 12, 21, 9, 30, 0),
            RequestedProcedureDescription = "CT SCAN",
            RequestedProcedureId = "RAD-00000042",
            ProcedureCode = "CT01",
            ReferringPhysicianName = "House^Gregory",
            Priority = "ROUTINE",
            Location = "OPD",
            AdmissionId = "17"
        };
    }

    private static DicomCFindRequest WorklistRequest(string? modality, string? dateRange)
    {
        var request = new DicomCFindRequest(DicomUID.ModalityWorklistInformationModelFind, DicomPriority.Medium);

        var step = new DicomDataset();
        if (dateRange is not null)
        {
            step.Add(DicomTag.ScheduledProcedureStepStartDate, dateRange);
        }

        request.Dataset.AddOrUpdate(new DicomSequence(DicomTag.ScheduledProcedureStepSequence, step));

        if (modality is not null)
        {
            request.Dataset.Add(DicomTag.Modality, modality);
        }

        return request;
    }

    private static async Task<List<DicomDataset>> QueryAsync(int port, DicomCFindRequest request)
    {
        var matches = new List<DicomDataset>();
        DicomStatus? final = null;

        request.OnResponseReceived += (_, response) =>
        {
            if (response.Status == DicomStatus.Pending)
            {
                matches.Add(response.Dataset);
            }
            else
            {
                final = response.Status;
            }
        };

        IDicomClient client = DicomClientFactory.Create("127.0.0.1", port, false, StationAe, "DANPHE_MWL");
        await client.AddRequestAsync(request);
        await client.SendAsync().WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(DicomStatus.Success, final);
        return matches;
    }

    private static async Task<DicomStatus> QueryStatusAsync(int port, DicomCFindRequest request)
    {
        DicomStatus? final = null;

        request.OnResponseReceived += (_, response) =>
        {
            if (response.Status != DicomStatus.Pending)
            {
                final = response.Status;
            }
        };

        IDicomClient client = DicomClientFactory.Create("127.0.0.1", port, false, StationAe, "DANPHE_MWL");
        await client.AddRequestAsync(request);
        await client.SendAsync().WaitAsync(TimeSpan.FromSeconds(30));

        return final ?? DicomStatus.ProcessingFailure;
    }

    private MwlWorklistService CreateService(StubHandler handler, TimeProvider? clock = null)
    {
        MwlState state = new();
        GatewayOptions options = BuildOptions();

        return new MwlWorklistService(
            CreateClient(handler, options),
            Microsoft.Extensions.Options.Options.Create(options),
            state,
            NullLogger<MwlWorklistService>.Instance,
            clock ?? TimeProvider.System);
    }

    /// <summary>
    /// Starts the listener the way the host does, with a stubbed EMR behind it. The container is
    /// process-wide (fo-dicom's design), which is why this class shares the serialised collection.
    /// </summary>
    private MwlState StartListener(int port, StubHandler handler)
    {
        var state = new MwlState();
        GatewayOptions options = BuildOptions();
        MwlWorklistService worklist = new MwlWorklistService(
            CreateClient(handler, options),
            Microsoft.Extensions.Options.Options.Create(options),
            state,
            NullLogger<MwlWorklistService>.Instance,
            TimeProvider.System);

        new DicomSetupBuilder()
            .RegisterServices(services => services
                .AddFellowOakDicom()
                .AddLogging()
                .AddSingleton(worklist)
                .AddSingleton(state)
                .AddSingleton<IOptions<GatewayOptions>>(Microsoft.Extensions.Options.Options.Create(options)))
            .SkipValidation()
            .Build();

        _servers.Add(DicomServerFactory.Create<MwlScp>("DANPHE_MWL", port));
        return state;
    }

    private static GatewayOptions BuildOptions()
    {
        return new GatewayOptions
        {
            ServiceName = "radiology-gateway",
            Emr = new GatewayOptions.EmrOptions
            {
                BaseUrl = "https://emr.example.test/",
                WorklistPath = "api/Integration/Radiology/worklist"
            },
            IntegrationToken = new GatewayOptions.IntegrationTokenOptions
            {
                Issuer = "danphe-radiology-gateway",
                Audience = "danphe-emr-integration",
                SigningKey = Key,
                LifetimeMinutes = 5
            },
            Mwl = new MwlOptions
            {
                Enabled = true,
                AeTitle = "DANPHE_MWL",
                Port = 4242,
                ScheduledStationName = "DANPHE",
                LookBackDays = 0,
                LookAheadDays = 7,
                MaxResults = 200
            }
        };
    }

    private static EmrIntegrationClient CreateClient(StubHandler handler, GatewayOptions options)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://emr.example.test/") };

        return new EmrIntegrationClient(
            http,
            new ServiceTokenProvider(Microsoft.Extensions.Options.Options.Create(options), TimeProvider.System),
            Microsoft.Extensions.Options.Options.Create(options),
            NullLogger<EmrIntegrationClient>.Instance);
    }

    private static string Envelope(string items)
    {
        return "{\"Results\":{\"Items\":" + items
               + ",\"Truncated\":false,\"UnmappedModalityCount\":0},"
               + "\"Status\":\"OK\",\"ErrorMessage\":\"\"}";
    }

    private static string WorklistEnvelope()
    {
        return Envelope(
            "[" + ItemJson("RAD-00000042", "2026-12-21T09:30:00") + ","
            + ItemJson("RAD-00000043", "2026-12-21T10:15:00") + "]");
    }

    private static string ItemJson(string accession, string start)
    {
        return "{\"ImagingRequisitionId\":42,"
               + "\"AccessionNumber\":\"" + accession + "\","
               + "\"ScheduledProcedureStepId\":\"" + accession + "-1\","
               + "\"PatientId\":\"2505000001\","
               + "\"PatientName\":\"Friday^Test\","
               + "\"BirthDate\":\"19800101\","
               + "\"Sex\":\"M\","
               + "\"Modality\":\"CT\","
               + "\"ImagingTypeName\":\"CT-Sacan\","
               + "\"ScheduledStart\":\"" + start + "\","
               + "\"RequestedProcedureDescription\":\"CT SCAN\","
               + "\"RequestedProcedureId\":\"" + accession + "\","
               + "\"ProcedureCode\":\"CT01\","
               + "\"ReferringPhysicianName\":\"House^Gregory\","
               + "\"Priority\":\"ROUTINE\","
               + "\"Location\":\"OPD\","
               + "\"AdmissionId\":\"17\"}";
    }

    private static int FreePort()
    {
        var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>Captures the outgoing worklist request and answers with a canned response.</summary>
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;

        public StubHandler(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;

            return Task.FromResult(new HttpResponseMessage(_status)
            {
                Content = new StringContent(_body, Encoding.UTF8, "application/json")
            });
        }
    }

    /// <summary>A clock pinned to one instant, so a window default is assertable.</summary>
    private sealed class FixedClock : TimeProvider
    {
        private readonly DateTimeOffset _now;

        public FixedClock(DateTimeOffset now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
