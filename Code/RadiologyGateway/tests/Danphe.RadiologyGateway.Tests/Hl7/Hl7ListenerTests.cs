using System.Net;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Emr;
using Danphe.RadiologyGateway.Security;
using Danphe.RadiologyGateway.Hl7;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Hl7;

/// <summary>
/// What the listener tells a sender about message types it cannot act on.
/// </summary>
/// <remarks>
/// The distinction under test is the one that lost results before Phase 4 closure: an accepted message is
/// one the sender may forget. An ORU acknowledged <c>AA</c> and then ignored satisfies no one — the RIS
/// stops retrying and the report never exists. These tests pin the refusal open.
/// </remarks>
public sealed class Hl7ListenerTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "rig-hl7-listener-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
            // A leftover temp directory is not worth failing a test over.
        }
    }

    [Fact]
    public async Task An_ORU_is_refused_with_AE_and_leaves_nothing_staged()
    {
        (MllpListener listener, Hl7State state, Hl7Inbox inbox) = Build();

        string ack = await listener.HandleMessageAsync(Oru(), "127.0.0.1", CancellationToken.None);

        Assert.True(Hl7Message.TryParse(ack, out Hl7Message? parsed, out string? error), error);
        Assert.Equal(Hl7Ack.ApplicationError, parsed!.Header("MSA", 1));
        Assert.Equal("ORU-1", parsed.Header("MSA", 2));
        Assert.Contains("ORU^R01", parsed.Header("MSA", 3), StringComparison.Ordinal);
        Assert.Equal(0, Staged(inbox));
        Assert.Equal(0, state.AcksSent);
        Assert.Equal(1, state.NaksSent);
    }

    [Fact]
    public async Task An_ORM_is_refused_with_AE()
    {
        (MllpListener listener, Hl7State state, Hl7Inbox inbox) = Build();

        string ack = await listener.HandleMessageAsync(Orm(), "127.0.0.1", CancellationToken.None);

        Assert.True(Hl7Message.TryParse(ack, out Hl7Message? parsed, out string? error), error);
        Assert.Equal(Hl7Ack.ApplicationError, parsed!.Header("MSA", 1));
        Assert.Contains("ORM^O01", parsed.Header("MSA", 3), StringComparison.Ordinal);
        Assert.Equal(0, Staged(inbox));
        Assert.Equal(1, state.NaksSent);
    }

    [Fact]
    public async Task An_ADT_is_still_accepted_with_AA_and_staged()
    {
        (MllpListener listener, Hl7State state, Hl7Inbox inbox) = Build();

        string ack = await listener.HandleMessageAsync(Adt(), "127.0.0.1", CancellationToken.None);

        Assert.True(Hl7Message.TryParse(ack, out Hl7Message? parsed, out string? error), error);
        Assert.Equal(Hl7Ack.Accepted, parsed!.Header("MSA", 1));
        Assert.Equal("ADT-1", parsed.Header("MSA", 2));
        Assert.Equal(1, Staged(inbox));
        Assert.Equal(1, state.AcksSent);
        Assert.Equal(0, state.NaksSent);
    }

    [Fact]
    public async Task A_refused_message_is_parked_so_it_can_be_replayed()
    {
        (MllpListener listener, _, _) = Build();

        await listener.HandleMessageAsync(Oru(), "127.0.0.1", CancellationToken.None);

        string deadLetters = Path.Combine(_root, Hl7DeadLetterStore.FolderName);
        Assert.True(Directory.Exists(deadLetters), "no dead-letter directory was created");

        string[] parked = Directory.GetFiles(deadLetters, "*.hl7");
        Assert.Single(parked);

        // The parked copy must be the message itself, byte for byte, or a replay would send something else.
        Assert.Equal(Oru(), await File.ReadAllTextAsync(parked[0]));
    }

    [Fact]
    public async Task Parking_the_same_refusal_twice_keeps_one_file()
    {
        (MllpListener listener, _, _) = Build();

        await listener.HandleMessageAsync(Oru(), "127.0.0.1", CancellationToken.None);
        await listener.HandleMessageAsync(Oru(), "127.0.0.1", CancellationToken.None);

        string deadLetters = Path.Combine(_root, Hl7DeadLetterStore.FolderName);
        Assert.Single(Directory.GetFiles(deadLetters, "*.hl7"));
    }
    [Fact]
    public async Task An_ORU_is_recorded_and_accepted_when_intake_is_enabled()
    {
        (MllpListener listener, Hl7State state, Hl7Inbox inbox) = Build(intakeOru: true);

        string ack = await listener.HandleMessageAsync(Oru(), "127.0.0.1", CancellationToken.None);

        Assert.True(Hl7Message.TryParse(ack, out Hl7Message? parsed, out string? error), error);
        Assert.Equal(Hl7Ack.Accepted, parsed!.Header("MSA", 1));
        Assert.Equal("ORU-1", parsed.Header("MSA", 2));
        Assert.Equal(1, state.AcksSent);

        // Recorded synchronously through the EMR, so persistence still precedes the AA; nothing needs to
        // be staged for a later sweep because nothing is deferred.
        Assert.Equal(0, Staged(inbox));
    }

    [Fact]
    public async Task An_ORU_the_EMR_refuses_is_answered_AR_with_the_reason()
    {
        (MllpListener listener, Hl7State state, _) = Build(intakeOru: true, handler: new RejectingHandler());

        string ack = await listener.HandleMessageAsync(Oru(), "127.0.0.1", CancellationToken.None);

        Assert.True(Hl7Message.TryParse(ack, out Hl7Message? parsed, out _));
        Assert.Equal(Hl7Ack.ApplicationReject, parsed!.Header("MSA", 1));
        Assert.Contains("does not name an existing requisition", parsed.Header("MSA", 3), StringComparison.Ordinal);
        Assert.Equal(0, state.AcksSent);
    }
    [Fact]
    public async Task A_refusal_says_why_so_the_sender_is_not_left_guessing()
    {
        (MllpListener listener, _, _) = Build();

        string ack = await listener.HandleMessageAsync(Oru(), "127.0.0.1", CancellationToken.None);

        Assert.True(Hl7Message.TryParse(ack, out Hl7Message? parsed, out _));
        string text = parsed!.Header("MSA", 3) ?? string.Empty;

        // The reason has to name the type and say it is a missing capability, not a bad message:
        // a sender operator reading this should know to keep the result, not to fix its formatting.
        Assert.Contains("ORU^R01", text, StringComparison.Ordinal);
        Assert.Contains("not accepted", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// Counts staged message files, not their sibling metadata: staging writes both, and the assertion
    /// that matters is whether the message itself was persisted. A refused message must leave none.
    /// </summary>
    private static int Staged(Hl7Inbox inbox)
        => Directory.Exists(inbox.Root)
            // The inbox stages into date subdirectories, so the search must recurse; parked refusals live
            // in their own subdirectory and are not staged messages, so they are excluded by path.
            ? Directory.GetFiles(inbox.Root, "*.hl7", SearchOption.AllDirectories)
                .Count(path => !path.Contains(Hl7DeadLetterStore.FolderName, StringComparison.OrdinalIgnoreCase))
            : 0;

    private (MllpListener Listener, Hl7State State, Hl7Inbox Inbox) Build(
        bool intakeOru = false,
        HttpMessageHandler? handler = null)
    {
        GatewayOptions gateway = new GatewayOptions();
        gateway.Hl7.Enabled = true;
        gateway.Hl7.StorageDirectory = _root;
        gateway.Hl7.AllowedSenderAddresses = Array.Empty<string>();
        gateway.Hl7.IntakeOru = intakeOru;
        gateway.Emr.BaseUrl = "http://emr.test/";
        gateway.IntegrationToken.SigningKey = new string('k', 40);

        IOptions<GatewayOptions> options = Options.Create(gateway);
        Hl7Inbox inbox = new Hl7Inbox(options);
        Hl7State state = new Hl7State();

        HttpClient http = new HttpClient(handler ?? new AcceptingHandler()) { BaseAddress = new Uri(gateway.Emr.BaseUrl) };
        ServiceTokenProvider tokens = new ServiceTokenProvider(options, TimeProvider.System);
        EmrIntegrationClient emr = new EmrIntegrationClient(
            http, tokens, options, NullLogger<EmrIntegrationClient>.Instance);

        MllpListener listener = new MllpListener(
            options, state, inbox, emr, new Hl7DeadLetterStore(options), TimeProvider.System,
            NullLogger<MllpListener>.Instance);

        return (listener, state, inbox);
    }

    /// <summary>Answers the intake endpoint as a working EMR would.</summary>
    private sealed class AcceptingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"Status\":\"OK\",\"Results\":{\"InboundReportId\":7,\"ImagingRequisitionId\":1," +
                    "\"RevisionNumber\":1,\"Duplicate\":false,\"Status\":\"P\",\"Message\":\"recorded\"}}",
                    System.Text.Encoding.UTF8,
                    "application/json")
            });
    }

    /// <summary>Answers as an EMR does when it refuses the content: 400 with a reason.</summary>
    private sealed class RejectingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent(
                    "{\"Status\":\"FAIL\",\"ErrorMessage\":\"Accession 'RAD-00099999' does not name an existing requisition.\"}",
                    System.Text.Encoding.UTF8,
                    "application/json")
            });
    }

    private static string Adt() =>
        "MSH|^~\\&|RIS|RISFAC|DANPHE|DANPHE|20261221100000||ADT^A08|ADT-1|P|2.5.1\r"
        + "PID|1||P-1^^^HOSP^MR||Doe^Jane||19800101|F\r";

    private static string Oru() =>
        "MSH|^~\\&|RIS|RISFAC|DANPHE|DANPHE|20261221100000||ORU^R01|ORU-1|P|2.5.1\r"
        + "PID|1||P-1^^^HOSP^MR||Doe^Jane||19800101|F\r"
        + "OBR|1|ACC-1|ACC-1|CT^CT Abdomen\r"
        + "OBX|1|TX|IMP^Impression||No acute abnormality\r";

    private static string Orm() =>
        "MSH|^~\\&|RIS|RISFAC|DANPHE|DANPHE|20261221100000||ORM^O01|ORM-1|P|2.5.1\r"
        + "ORC|NW|ORD-1\r";
}
