using System.Text;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Hl7;
using Microsoft.Extensions.Options;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Hl7;

/// <summary>
/// Phase 4's transport layer: MLLP framing, the MSH field offset, the ACK contract, and durable staging.
/// The cases chosen are the ones that fail silently in production — a terminator byte inside a payload,
/// an off-by-one on MSH field numbers, and an ACK that does not echo the control id the sender waits for.
/// </summary>
public sealed class Hl7Tests : IDisposable
{
    private const string AdtA08 =
        "MSH|^~\\&|HIS|DANPHE_HOSPITAL|DANPHE_RIG|DANPHE|20261220101500||ADT^A08|MSG00001|P|2.5.1\r" +
        "EVN|A08|20261220101500\r" +
        "PID|1||PAT-0001^^^DANPHE^MR||DOE^JOHN||19800101|M\r" +
        "PV1|1|O|RAD^ROOM1\r";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "hl7-" + Guid.NewGuid().ToString("N"));

    public Hl7Tests()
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
    // framing
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task ATwoMessageStream_ReadsEachMessageThenEnds()
    {
        byte[] two = MllpFraming.Wrap(AdtA08).Concat(MllpFraming.Wrap(AdtA08.Replace("MSG00001", "MSG00002"))).ToArray();
        using MemoryStream stream = new MemoryStream(two);

        // One reader for the connection, as the listener does: the second message may already be in
        // its buffer by the time the first is returned.
        MllpReader reader = new MllpReader(stream, 1024 * 1024);
        string? first = await reader.ReadMessageAsync(CancellationToken.None);
        string? second = await reader.ReadMessageAsync(CancellationToken.None);
        string? third = await reader.ReadMessageAsync(CancellationToken.None);

        Assert.Contains("MSG00001", first);
        Assert.Contains("MSG00002", second);
        Assert.Null(third);
    }

    [Fact]
    public async Task AnEndBlockByteInsideThePayload_IsNotATerminator()
    {
        // The failure this guards: treating every 0x1C as the end of the message truncates it, and the
        // sender sees a parse error it cannot reproduce.
        byte[] payload = { 0x41, 0x42, MllpFraming.EndBlock, 0x43 };
        byte[] framed = new byte[payload.Length + 3];
        framed[0] = MllpFraming.StartBlock;
        payload.CopyTo(framed, 1);
        framed[^2] = MllpFraming.EndBlock;
        framed[^1] = MllpFraming.CarriageReturn;

        using MemoryStream stream = new MemoryStream(framed);
        string? message = await new MllpReader(stream, 1024).ReadMessageAsync(CancellationToken.None);

        Assert.Equal("AB" + (char)MllpFraming.EndBlock + "C", message);
    }

    [Fact]
    public async Task ATruncatedMessage_ThrowsRatherThanReturningNull()
    {
        // Null means "peer closed cleanly between messages". A half message must not look like that.
        byte[] framed = MllpFraming.Wrap(AdtA08);
        using MemoryStream stream = new MemoryStream(framed[..^2]);

        await Assert.ThrowsAsync<MllpProtocolException>(
            () => new MllpReader(stream, 1024 * 1024).ReadMessageAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AnOversizeMessage_IsRefused()
    {
        using MemoryStream stream = new MemoryStream(MllpFraming.Wrap(new string('X', 5000)));

        await Assert.ThrowsAsync<MllpProtocolException>(
            () => new MllpReader(stream, 1024).ReadMessageAsync(CancellationToken.None));
    }

    // ---------------------------------------------------------------------------------------------
    // parsing
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void AnAdtA08_ExposesTheHeaderFieldsTheGatewayActsOn()
    {
        Assert.True(Hl7Message.TryParse(AdtA08, out Hl7Message? message, out string? error), error);

        Assert.Equal("ADT", message!.MessageCode);
        Assert.Equal("A08", message.TriggerEvent);
        Assert.Equal("ADT^A08", message.MessageType);
        Assert.Equal("MSG00001", message.ControlId);
        Assert.Equal("2.5.1", message.VersionId);
        Assert.Equal("HIS", message.SendingApplication);
        Assert.Equal("DANPHE_RIG", message.ReceivingApplication);
    }

    [Fact]
    public void MshFieldNumbers_AreOffsetByOne_AndOtherSegmentsAreNot()
    {
        // MSH-1 is the separator itself, so MSH-9 is the ninth field but the ninth token is MSH-10.
        // Getting this wrong reads the control id as the version and every ACK is uncorrelated.
        Assert.True(Hl7Message.TryParse(AdtA08, out Hl7Message? message, out _));

        Assert.Equal("ADT^A08", message!.Header("MSH", 9));
        Assert.Equal("MSG00001", message.Header("MSH", 10));
        Assert.Equal("PAT-0001^^^DANPHE^MR", message.Header("PID", 3));
        Assert.Equal("PAT-0001", message.Segment("PID")!.Component(3, 1));
        Assert.Equal("19800101", message.Header("PID", 7));
    }

    [Fact]
    public void AMessageWithoutAControlId_IsRefused()
    {
        string noControlId = AdtA08.Replace("|MSG00001|", "||");

        Assert.False(Hl7Message.TryParse(noControlId, out _, out string? error));
        Assert.Contains("MSH-10", error);
    }

    [Fact]
    public void AMessageWithoutMsh_IsRefused()
    {
        Assert.False(Hl7Message.TryParse("PID|1||PAT-1", out _, out string? error));
        Assert.Contains("MSH", error);
    }

    [Fact]
    public void UnixLineEndings_ParseTheSameWay()
    {
        Assert.True(Hl7Message.TryParse(AdtA08.Replace("\r", "\n"), out Hl7Message? message, out _));
        Assert.Equal("MSG00001", message!.ControlId);
    }

    // ---------------------------------------------------------------------------------------------
    // acknowledgement
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void AnAccept_EchoesTheControlId_AndSwapsSenderAndReceiver()
    {
        Assert.True(Hl7Message.TryParse(AdtA08, out Hl7Message? request, out _));
        Hl7Options options = AckOptions();

        string ack = Hl7Ack.BuildAck(request, Hl7Ack.Accepted, null, options, new DateTime(2026, 12, 20, 10, 15, 0, DateTimeKind.Utc));

        // The ACK must itself be parseable: a sender that cannot read our answer has not been answered.
        Assert.True(Hl7Message.TryParse(ack, out Hl7Message? parsed, out string? error), error);

        Assert.Equal("ACK", parsed!.MessageCode);
        Assert.Equal("A08", parsed.TriggerEvent);
        Assert.Equal(Hl7Ack.Accepted, parsed.Header("MSA", 1));
        Assert.Equal("MSG00001", parsed.Header("MSA", 2));

        // Its receiver is the sender of the original, and the other way round.
        Assert.Equal("HIS", parsed.ReceivingApplication);
        Assert.Equal("DANPHE_RIG", parsed.SendingApplication);
    }

    [Fact]
    public void ARejection_CarriesTheReason_WithoutBreakingTheFrame()
    {
        Assert.True(Hl7Message.TryParse(AdtA08, out Hl7Message? request, out _));

        string ack = Hl7Ack.BuildAck(
            request,
            Hl7Ack.ApplicationReject,
            "MSH-10 missing | cannot correlate\rsecond line",
            AckOptions(),
            DateTime.UtcNow);

        Assert.DoesNotContain("\r\r", ack);
        Assert.True(Hl7Message.TryParse(ack, out Hl7Message? parsed, out string? error), error);
        Assert.Equal(Hl7Ack.ApplicationReject, parsed!.Header("MSA", 1));
        Assert.Contains("cannot correlate", parsed.Header("MSA", 3));
        // The separator inside the text was neutralised, so MSA still has exactly three fields.
        Assert.Equal(string.Empty, parsed.Header("MSA", 4));
    }

    [Fact]
    public void AnUnparseableRequest_StillGetsAnAck()
    {
        // A sender waiting for MSA must get one even when we could not read a single field.
        string ack = Hl7Ack.BuildAck(null, Hl7Ack.ApplicationReject, "not HL7", AckOptions(), DateTime.UtcNow);

        Assert.True(Hl7Message.TryParse(ack, out Hl7Message? parsed, out _));
        Assert.Equal(Hl7Ack.ApplicationReject, parsed!.Header("MSA", 1));
        Assert.Equal("DANPHE_RIG", parsed.SendingApplication);
    }

    // ---------------------------------------------------------------------------------------------
    // staging
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task AStagedMessage_IsOnDiskBeforeItIsAcknowledged_AndIsIdempotentByControlId()
    {
        Hl7Inbox inbox = Inbox();
        Assert.True(Hl7Message.TryParse(AdtA08, out Hl7Message? message, out _));

        DateTime received = new DateTime(2026, 12, 20, 10, 15, 0, DateTimeKind.Utc);
        string first = await inbox.SaveAsync(message!, "127.0.0.1", received, CancellationToken.None);
        string second = await inbox.SaveAsync(message!, "127.0.0.1", received, CancellationToken.None);

        Assert.Equal(first, second);
        Assert.True(File.Exists(first));
        Assert.True(File.Exists(first + ".meta.json"));
        Assert.Single(Directory.GetFiles(_root, "*.hl7", SearchOption.AllDirectories));
        Assert.Contains("MSG00001", await File.ReadAllTextAsync(first));
    }

    // ---------------------------------------------------------------------------------------------
    // options
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void BindingOffLoopback_IsRefused_WhileTlsIsUnimplemented()
    {
        Hl7Options options = new Hl7Options { Enabled = true, BindAddress = "0.0.0.0" };

        IReadOnlyList<string> problems = options.Validate();

        Assert.Contains(problems, p => p.Contains("loopback", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void AnEmptySenderList_MeansLoopbackOnly()
    {
        Hl7Options options = new Hl7Options();

        Assert.True(options.IsSenderAllowed(System.Net.IPAddress.Loopback));
        Assert.False(options.IsSenderAllowed(System.Net.IPAddress.Parse("10.0.0.5")));

        options.AllowedSenderAddresses = new[] { "10.0.0.5" };
        Assert.True(options.IsSenderAllowed(System.Net.IPAddress.Parse("10.0.0.5")));
        Assert.False(options.IsSenderAllowed(System.Net.IPAddress.Parse("10.0.0.6")));
    }

    // ---------------------------------------------------------------------------------------------
    // helpers
    // ---------------------------------------------------------------------------------------------

    private Hl7Inbox Inbox()
    {
        GatewayOptions gateway = new GatewayOptions();
        gateway.Hl7.StorageDirectory = _root;
        return new Hl7Inbox(Options.Create(gateway));
    }

    private static Hl7Options AckOptions() => new Hl7Options
    {
        SendingApplication = "DANPHE_RIG",
        SendingFacility = "DANPHE"
    };
}
