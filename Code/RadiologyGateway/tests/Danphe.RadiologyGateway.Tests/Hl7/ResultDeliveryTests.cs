using System.Net;
using System.Text;
using System.Text.Json;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Emr;
using Danphe.RadiologyGateway.Hl7;
using Danphe.RadiologyGateway.Security;
using DanpheEMR.Contracts.Radiology;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Hl7;

/// <summary>
/// The outbound sender end to end, minus the EMR: a real loopback MLLP peer on one side and an HTTP stub
/// standing in for the EMR on the other.
/// </summary>
/// <remarks>
/// The seam is deliberately the EMR's HTTP contract, not a mocked <see cref="EmrIntegrationClient"/>.
/// That way the tests exercise the real serialisation, the real envelope handling and the real verdict
/// vocabulary — the parts where the EMR and the gateway have to agree.
/// </remarks>
public sealed class ResultDeliveryTests
{
    [Fact]
    public async Task A_due_result_is_sent_and_reported_as_SENT()
    {
        await using MllpTestPeer peer = MllpTestPeer.Start(msg => MllpTestPeer.Ack(ControlIdOf(msg)));
        StubEmr emr = new(Items(Item()));

        int delivered = await RunAsync(peer, emr);

        Assert.Equal(1, delivered);
        Assert.Single(emr.OutcomeBodies);
        using JsonDocument outcome = JsonDocument.Parse(emr.OutcomeBodies[0]);
        Assert.Equal("SENT", outcome.RootElement.GetProperty("State").GetString());
        Assert.Equal(7, outcome.RootElement.GetProperty("OutboxId").GetInt64());
    }

    [Fact]
    public async Task A_refusal_is_reported_as_RETRY_with_the_peer_code()
    {
        await using MllpTestPeer peer = MllpTestPeer.Start(msg =>
            MllpTestPeer.Ack(ControlIdOf(msg), "AE", "unknown accession"));
        StubEmr emr = new(Items(Item()));

        int delivered = await RunAsync(peer, emr);

        Assert.Equal(0, delivered);
        using JsonDocument outcome = JsonDocument.Parse(emr.OutcomeBodies[0]);
        Assert.Equal("RETRY", outcome.RootElement.GetProperty("State").GetString());
        Assert.Equal("AE", outcome.RootElement.GetProperty("AckCode").GetString());
        Assert.Contains("unknown accession", outcome.RootElement.GetProperty("Error").GetString()!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_last_permitted_attempt_is_reported_as_DEAD_LETTER()
    {
        await using MllpTestPeer peer = MllpTestPeer.Start(msg =>
            MllpTestPeer.Ack(ControlIdOf(msg), "AE", "still not accepted"));

        // MaxAttempts is 3, and the row already carries 2 failed attempts: this one exhausts it.
        StubEmr emr = new(Items(Item(attemptCount: 2)));

        await RunAsync(peer, emr);

        using JsonDocument outcome = JsonDocument.Parse(emr.OutcomeBodies[0]);
        Assert.Equal("DEAD_LETTER", outcome.RootElement.GetProperty("State").GetString());
    }

    [Fact]
    public async Task An_earlier_attempt_is_reported_as_RETRY_rather_than_dead_lettered()
    {
        await using MllpTestPeer peer = MllpTestPeer.Start(msg =>
            MllpTestPeer.Ack(ControlIdOf(msg), "AE", "still not accepted"));

        StubEmr emr = new(Items(Item(attemptCount: 0)));

        await RunAsync(peer, emr);

        using JsonDocument outcome = JsonDocument.Parse(emr.OutcomeBodies[0]);
        Assert.Equal("RETRY", outcome.RootElement.GetProperty("State").GetString());
    }

    [Fact]
    public async Task A_retry_carries_the_same_control_id_so_the_receiver_can_dedupe()
    {
        await using MllpTestPeer peer = MllpTestPeer.Start(msg =>
            MllpTestPeer.Ack(ControlIdOf(msg), "AE", "busy"));
        StubEmr emr = new(Items(Item()));

        await RunAsync(peer, emr);
        await RunAsync(peer, emr);

        await WaitForAsync(() => peer.Received.Count == 2);

        Assert.Equal(2, peer.Received.Count);
        Assert.Equal(ControlIdOf(peer.Received[0]), ControlIdOf(peer.Received[1]));
        Assert.Equal("ORU_R01-RAD-00000042-1.2.826.0.1.3680043.10.9991.7-F-20261220214500", ControlIdOf(peer.Received[0]));
    }

    [Fact]
    public async Task A_key_with_characters_sanitised_out_of_the_header_is_still_delivered()
    {
        // Regression: the peer echoes the control id it received, which is the sanitised one. Comparing
        // it against the raw key made every such acknowledgement look like it belonged to another
        // message, so a delivered result was reported as not delivered. dcm4che's hl7rcv found this.
        await using MllpTestPeer peer = MllpTestPeer.Start(msg => MllpTestPeer.Ack(ControlIdOf(msg)));

        OutboxItemDto item = Item();
        item.IdempotencyKey = "ORU_R01:RAD-00000042:1.2.826.0.1.3680043.10.9991.7:F:20261220214500";

        StubEmr emr = new(Items(item));

        int delivered = await RunAsync(peer, emr);

        Assert.Equal(1, delivered);
        Assert.Equal("ORU_R01_RAD-00000042_1.2.826.0.1.3680043.10.9991.7_F_20261220214500", ControlIdOf(peer.Received[0]));

        using JsonDocument outcome = JsonDocument.Parse(emr.OutcomeBodies[0]);
        Assert.Equal("SENT", outcome.RootElement.GetProperty("State").GetString());
    }

    [Fact]
    public async Task An_unsupported_payload_type_is_parked_instead_of_retried()
    {
        await using MllpTestPeer peer = MllpTestPeer.Start(msg => MllpTestPeer.Ack(ControlIdOf(msg)));
        StubEmr emr = new(Items(Item(payloadType: "ORM_O01")));

        int delivered = await RunAsync(peer, emr);

        Assert.Equal(0, delivered);
        Assert.Empty(peer.Received);
        using JsonDocument outcome = JsonDocument.Parse(emr.OutcomeBodies[0]);
        Assert.Equal("DEAD_LETTER", outcome.RootElement.GetProperty("State").GetString());
    }

    [Fact]
    public async Task An_unreadable_payload_is_parked()
    {
        await using MllpTestPeer peer = MllpTestPeer.Start(msg => MllpTestPeer.Ack(ControlIdOf(msg)));
        StubEmr emr = new(Items(Item(payloadJson: "{ this is not json")));

        await RunAsync(peer, emr);

        Assert.Empty(peer.Received);
        using JsonDocument outcome = JsonDocument.Parse(emr.OutcomeBodies[0]);
        Assert.Equal("DEAD_LETTER", outcome.RootElement.GetProperty("State").GetString());
    }

    [Fact]
    public async Task A_result_that_cannot_be_rendered_is_parked_rather_than_retried_forever()
    {
        await using MllpTestPeer peer = MllpTestPeer.Start(msg => MllpTestPeer.Ack(ControlIdOf(msg)));
        StubEmr emr = new(Items(Item(reportStatus: "Z")));

        await RunAsync(peer, emr);

        Assert.Empty(peer.Received);
        using JsonDocument outcome = JsonDocument.Parse(emr.OutcomeBodies[0]);
        Assert.Equal("DEAD_LETTER", outcome.RootElement.GetProperty("State").GetString());
        Assert.Contains("F, P or C", outcome.RootElement.GetProperty("Error").GetString()!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nothing_due_sends_nothing()
    {
        await using MllpTestPeer peer = MllpTestPeer.Start(msg => MllpTestPeer.Ack(ControlIdOf(msg)));
        StubEmr emr = new(Items());

        int delivered = await RunAsync(peer, emr);

        Assert.Equal(0, delivered);
        Assert.Empty(peer.Received);
        Assert.Empty(emr.OutcomeBodies);
        Assert.Single(emr.ListRequests); // the poll still happened
    }

    [Fact]
    public async Task A_failure_to_report_the_outcome_does_not_crash_the_poll()
    {
        await using MllpTestPeer peer = MllpTestPeer.Start(msg => MllpTestPeer.Ack(ControlIdOf(msg)));

        StubEmr emr = new(Items(Item()))
        {
            FailOutcomeReports = true
        };

        // The result was delivered; only the bookkeeping failed. The service must survive, because the
        // alternative is a gateway that stops delivering results whenever the EMR is briefly down.
        int delivered = await RunAsync(peer, emr);

        Assert.Equal(1, delivered);
        Assert.Single(peer.Received);
    }

    [Fact]
    public void Outbound_cleartext_off_the_loopback_is_a_configuration_problem()
    {
        Hl7OutboundOptions options = new()
        {
            Enabled = true,
            Host = "10.20.30.40",
            UseTls = false,
            ReceivingApplication = "RIS",
            ReceivingFacility = "RISFAC"
        };

        IReadOnlyList<string> problems = options.Validate();

        Assert.Contains(problems, p => p.Contains("UseTls must be true", StringComparison.Ordinal));
    }

    [Fact]
    public void Outbound_without_a_receiving_application_is_a_configuration_problem()
    {
        Hl7OutboundOptions options = new()
        {
            Enabled = true,
            Host = "127.0.0.1",
            ReceivingApplication = "",
            ReceivingFacility = "RISFAC"
        };

        Assert.Contains(options.Validate(), p => p.Contains("ReceivingApplication", StringComparison.Ordinal));
    }

    [Fact]
    public void A_disabled_sender_validates_clean_whatever_its_other_fields_say()
    {
        Hl7OutboundOptions options = new()
        {
            Enabled = false,
            Host = "",
            ReceivingApplication = ""
        };

        Assert.Empty(options.Validate());
    }

    // ------------------------------------------------------------------------------------
    // Fixtures
    // ------------------------------------------------------------------------------------

    private const string ControlId = "ORU_R01-RAD-00000042-1.2.826.0.1.3680043.10.9991.7-F-20261220214500";

    private static async Task<int> RunAsync(MllpTestPeer peer, StubEmr emr)
    {
        GatewayOptions gateway = new()
        {
            Emr = new GatewayOptions.EmrOptions
            {
                BaseUrl = "http://127.0.0.1:5099/",
                AllowInsecureHttp = true,
                OutboxPath = "api/Integration/Radiology/outbox",
                RequestTimeoutSeconds = 10
            },
            Hl7Outbound = new Hl7OutboundOptions
            {
                Enabled = true,
                Host = "127.0.0.1",
                Port = peer.Port,
                UseTls = false,
                ReceivingApplication = "RIS",
                ReceivingFacility = "RISFAC",
                VersionId = "2.5.1",
                ConnectTimeoutSeconds = 5,
                AckTimeoutSeconds = 5,
                MaxAttempts = 3
            },
            IntegrationToken = new GatewayOptions.IntegrationTokenOptions
            {
                Issuer = "danphe-radiology-gateway",
                Audience = "danphe-emr-integration",
                SigningKey = new string('k', 40)
            }
        };

        IOptions<GatewayOptions> options = Options.Create(gateway);

        using HttpClient http = new(emr) { BaseAddress = new Uri("http://127.0.0.1:5099/") };

        EmrIntegrationClient client = new(
            http,
            new ServiceTokenProvider(options, TimeProvider.System),
            options,
            NullLogger<EmrIntegrationClient>.Instance);

        ResultDeliveryService service = new(
            options,
            client,
            new MllpClient(NullLogger<MllpClient>.Instance),
            new ResultDeliveryState(),
            TimeProvider.System,
            NullLogger<ResultDeliveryService>.Instance);

        return await service.RunOnceAsync(CancellationToken.None);
    }

    private static string ControlIdOf(string message)
    {
        string msh = message.Split('\r', StringSplitOptions.RemoveEmptyEntries)[0];
        return msh.Split('|')[9];
    }

    private static OutboxItemDto Item(
        int attemptCount = 0,
        string payloadType = "ORU_R01",
        string? payloadJson = null,
        string reportStatus = "F")
    {
        ResultDeliveryDto payload = new()
        {
            AccessionNumber = "RAD-00000042",
            StudyInstanceUID = "1.2.826.0.1.3680043.10.9991.7",
            PatientId = "P-1001",
            PatientIdIssuer = "DANPHE",
            PatientFamilyName = "Doe",
            PatientGivenName = "Jane",
            BirthDate = "19800101",
            Sex = "F",
            ProcedureCode = "CT",
            ProcedureName = "CT Abdomen",
            ObservationDateTime = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc),
            ReportStatus = reportStatus,
            SignedOn = new DateTime(2026, 12, 20, 21, 45, 0, DateTimeKind.Utc),
            Observations = new List<ResultObservationDto>
            {
                new() { Identifier = "IMPRESSION", Text = "Impression", ValueType = "TX", Value = "No acute abnormality." }
            }
        };

        return new OutboxItemDto
        {
            OutboxId = 7,
            Destination = "RIS",
            PayloadType = payloadType,
            PayloadJson = payloadJson ?? JsonSerializer.Serialize(payload),
            IdempotencyKey = ControlId,
            AttemptCount = attemptCount,
            NextAttemptOn = DateTime.UtcNow.AddMinutes(-1)
        };
    }

    private static string Items(params OutboxItemDto[] items)
        => JsonSerializer.Serialize(new
        {
            Results = items,
            Status = "OK",
            ErrorMessage = (string?)null
        });

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (int attempt = 0; attempt < 100; attempt++)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(20);
        }
    }

    /// <summary>
    /// Stands in for the EMR's integration endpoints: it answers the outbox list and records the
    /// outcomes the sender reports.
    /// </summary>
    private sealed class StubEmr : HttpMessageHandler
    {
        private readonly string _listResponse;

        public StubEmr(string listResponse)
        {
            _listResponse = listResponse;
        }

        public List<string> ListRequests { get; } = new();

        public List<string> OutcomeBodies { get; } = new();

        public bool FailOutcomeReports { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get)
            {
                ListRequests.Add(request.RequestUri!.PathAndQuery);
                return Json(_listResponse);
            }

            string body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);

            if (FailOutcomeReports)
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                {
                    Content = new StringContent(
                        "{\"Results\":null,\"Status\":\"Failed\",\"ErrorMessage\":\"integration is off\"}",
                        Encoding.UTF8,
                        "application/json")
                };
            }

            OutcomeBodies.Add(body);

            return Json("{\"Results\":{\"OutboxId\":7,\"State\":\"PENDING\",\"AttemptCount\":1,\"Message\":\"stored\"},\"Status\":\"OK\",\"ErrorMessage\":null}");
        }

        private static HttpResponseMessage Json(string json)
            => new(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
    }
}
