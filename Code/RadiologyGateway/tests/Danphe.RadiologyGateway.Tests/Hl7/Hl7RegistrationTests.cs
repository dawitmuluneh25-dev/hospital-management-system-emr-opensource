using System.Net;
using System.Text;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Emr;
using Danphe.RadiologyGateway.Hl7;
using Danphe.RadiologyGateway.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Hl7;

/// <summary>
/// The RIG half of ADT: mapping HL7 fields onto the contracts DTO, and the sweep that propagates a
/// staged message to the EMR and marks it. The cases chosen are the ones where a mistake is invisible:
/// a mis-indexed PID component, a marker written for a failed post, and an unhandled message type
/// retried forever.
/// </summary>
public sealed class Hl7RegistrationTests : IDisposable
{
    private const string AdtA08 =
        "MSH|^~\\&|HIS|DANPHE_HOSPITAL|DANPHE_RIG|DANPHE|20261220101500||ADT^A08|MSG20001|P|2.5.1\r" +
        "EVN|A08|20261220101500\r" +
        "PID|1||PAT-0001^^^DANPHE^MR||DOE^JOHN||19800101|M\r";

    private const string OruR01 =
        "MSH|^~\\&|LIS|DANPHE_HOSPITAL|DANPHE_RIG|DANPHE|20261220101500||ORU^R01|ORU20001|P|2.5.1\r" +
        "PID|1||PAT-0001^^^DANPHE^MR\r" +
        "OBR|1|||CBC\r";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "hl7reg-" + Guid.NewGuid().ToString("N"));

    public Hl7RegistrationTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    // ---------------------------------------------------------------------------------------------
    // mapping
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void AnAdt_IsMappedWithPidComponentsInTheRightPlaces()
    {
        Assert.True(Hl7Message.TryParse(AdtA08, out Hl7Message? message, out string? error), error);

        DanpheEMR.Contracts.Radiology.AdtMessageDto dto = Hl7AdtMapper.ToDto(
            message!, "/staged/MSG20001.hl7", new DateTime(2026, 12, 20, 10, 15, 0, DateTimeKind.Utc));

        Assert.Equal("MSG20001", dto.ControlId);
        Assert.Equal("ADT^A08", dto.MessageType);
        Assert.Equal("HIS", dto.SendingApplication);
        Assert.Equal("DANPHE_HOSPITAL", dto.SendingFacility);

        // PID-3 is id^checkdigit^scheme^assigning authority^type.
        Assert.Equal("PAT-0001", dto.PatientId);
        Assert.Equal("DANPHE", dto.PatientIdIssuer);

        Assert.Equal("DOE^JOHN", dto.PatientName);
        // Verbatim, not converted: normalising here would put date handling in two places.
        Assert.Equal("19800101", dto.BirthDate);
        Assert.Equal("M", dto.Sex);
        Assert.Equal("/staged/MSG20001.hl7", dto.PayloadRef);
    }

    [Fact]
    public void AnAdtWithoutAPid_StillMaps_WithEmptyDemographics()
    {
        Assert.True(Hl7Message.TryParse(
            "MSH|^~\\&|HIS|FAC|DANPHE_RIG|DANPHE|20261220101500||ADT^A08|MSG20002|P|2.5.1\r", out Hl7Message? message, out _));

        DanpheEMR.Contracts.Radiology.AdtMessageDto dto = Hl7AdtMapper.ToDto(message!, string.Empty, DateTime.UtcNow);

        Assert.Equal("MSG20002", dto.ControlId);
        Assert.Equal(string.Empty, dto.PatientId);
        Assert.Equal(string.Empty, dto.PatientName);
    }

    [Fact]
    public void AnOru_IsNotTreatedAsAnAdt()
    {
        Assert.True(Hl7Message.TryParse(OruR01, out Hl7Message? message, out _));

        Assert.False(Hl7AdtMapper.IsAdt(message!));
    }

    // ---------------------------------------------------------------------------------------------
    // registration sweep
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task AStagedAdt_IsPostedOnce_AndMarked()
    {
        StubHandler handler = StubHandler.Ok();
        (Hl7RegistrationService service, Hl7State state, Hl7Inbox inbox) = Build(handler);
        string path = await StageAsync(inbox, AdtA08);

        int handled = await service.SweepAsync(CancellationToken.None);

        Assert.Equal(1, handled);
        Assert.Equal(1, handler.Calls);
        Assert.True(File.Exists(path + Hl7RegistrationService.MarkerSuffix), "a handled message must be marked");
        Assert.Equal(1, state.AdtRegistered);
        Assert.Contains("\"messageLogId\": 42", await File.ReadAllTextAsync(path + Hl7RegistrationService.MarkerSuffix));

        // The body is the contracts DTO, not raw HL7: the EMR must not be asked to parse HL7.
        Assert.Contains("\"ControlId\":\"MSG20001\"", handler.LastBody);
        Assert.DoesNotContain("MSH|", handler.LastBody);
    }

    [Fact]
    public async Task AMarkedMessage_IsNeverPostedAgain()
    {
        StubHandler handler = StubHandler.Ok();
        (Hl7RegistrationService service, _, Hl7Inbox inbox) = Build(handler);
        await StageAsync(inbox, AdtA08);

        await service.SweepAsync(CancellationToken.None);
        await service.SweepAsync(CancellationToken.None);

        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task WhenTheEmrRejects_NoMarkerIsWritten_AndTheCountIsRecorded()
    {
        StubHandler handler = StubHandler.Fail(HttpStatusCode.ServiceUnavailable);
        (Hl7RegistrationService service, Hl7State state, Hl7Inbox inbox) = Build(handler);
        string path = await StageAsync(inbox, AdtA08);

        int handled = await service.SweepAsync(CancellationToken.None);

        Assert.Equal(0, handled);
        Assert.False(File.Exists(path + Hl7RegistrationService.MarkerSuffix), "a failed post must stay retryable");
        Assert.Equal(1, state.RegistrationFailures);
        Assert.False(string.IsNullOrWhiteSpace(state.LastRegistrationError));
    }

    [Fact]
    public async Task AFailedMessage_IsNotRetriedInTheSameInstant()
    {
        // Retry spacing exists so a dead EMR is not hammered once per sweep tick.
        StubHandler handler = StubHandler.Fail(HttpStatusCode.ServiceUnavailable);
        (Hl7RegistrationService service, _, Hl7Inbox inbox) = Build(handler);
        await StageAsync(inbox, AdtA08);

        await service.SweepAsync(CancellationToken.None);
        await service.SweepAsync(CancellationToken.None);

        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task AnUnhandledMessageType_IsMarkedIgnored_WithoutPosting()
    {
        StubHandler handler = StubHandler.Ok();
        (Hl7RegistrationService service, _, Hl7Inbox inbox) = Build(handler);
        string path = await StageAsync(inbox, OruR01);

        await service.SweepAsync(CancellationToken.None);

        Assert.Equal(0, handler.Calls);
        string marker = await File.ReadAllTextAsync(path + Hl7RegistrationService.MarkerSuffix);
        Assert.Contains("IGNORED", marker);
        Assert.Contains("ORU^R01", marker);
    }

    // ---------------------------------------------------------------------------------------------
    // helpers
    // ---------------------------------------------------------------------------------------------

    private (Hl7RegistrationService Service, Hl7State State, Hl7Inbox Inbox) Build(HttpMessageHandler handler)
    {
        GatewayOptions gateway = new GatewayOptions();
        gateway.Hl7.StorageDirectory = _root;
        gateway.Hl7.Enabled = true;
        gateway.Hl7.RegisterAdt = true;
        gateway.Hl7.RegistrationPollSeconds = 5;
        gateway.Emr.BaseUrl = "http://emr.test/";
        gateway.IntegrationToken.SigningKey = new string('k', 40);

        IOptions<GatewayOptions> options = Options.Create(gateway);
        Hl7Inbox inbox = new Hl7Inbox(options);
        Hl7State state = new Hl7State();

        HttpClient http = new HttpClient(handler) { BaseAddress = new Uri(gateway.Emr.BaseUrl) };
        ServiceTokenProvider tokens = new ServiceTokenProvider(options, TimeProvider.System);
        EmrIntegrationClient client = new EmrIntegrationClient(
            http, tokens, options, NullLogger<EmrIntegrationClient>.Instance);

        Hl7RegistrationService service = new Hl7RegistrationService(
            options, inbox, client, state, TimeProvider.System, NullLogger<Hl7RegistrationService>.Instance);

        return (service, state, inbox);
    }

    private static async Task<string> StageAsync(Hl7Inbox inbox, string raw)
    {
        Assert.True(Hl7Message.TryParse(raw, out Hl7Message? message, out _));
        return await inbox.SaveAsync(message!, "127.0.0.1", DateTime.UtcNow, CancellationToken.None);
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;

        private StubHandler(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        public int Calls { get; private set; }

        public string? LastBody { get; private set; }

        public static StubHandler Ok() => new StubHandler(
            HttpStatusCode.OK,
            "{\"Status\":\"OK\",\"Results\":{\"Accepted\":true,\"Duplicate\":false,\"MessageLogId\":42," +
            "\"Status\":\"RECEIVED\",\"Message\":\"Recorded.\"}}");

        public static StubHandler Fail(HttpStatusCode status) => new StubHandler(
            status,
            "{\"Status\":\"FAILED\",\"ErrorMessage\":\"the integration is flagged off\"}");

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Calls++;

            if (request.Content is not null)
            {
                LastBody = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            return new HttpResponseMessage(_status)
            {
                Content = new StringContent(_body, Encoding.UTF8, "application/json")
            };
        }
    }
}
