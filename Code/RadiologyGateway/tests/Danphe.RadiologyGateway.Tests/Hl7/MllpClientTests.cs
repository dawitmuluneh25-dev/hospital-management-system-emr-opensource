using System.Net;
using System.Net.Sockets;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Hl7;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Hl7;

/// <summary>
/// Outbound MLLP delivery against a real loopback peer. The point of every test here is the same: a
/// message is delivered only when the peer said <c>AA</c> about <em>this</em> message. Everything else —
/// a clean connection, a written frame, a refusal, a reply about some other message — is not delivery.
/// </summary>
public sealed class MllpClientTests
{
    private const string ControlId = "OUTBOX-123";

    [Fact]
    public async Task AA_for_this_control_id_is_a_delivery()
    {
        await using MllpTestPeer peer = MllpTestPeer.Start(_ => MllpTestPeer.Ack(ControlId));

        MllpSendResult result = await Send(peer.Port);

        Assert.True(result.Delivered);
        Assert.Equal("AA", result.AckCode);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task The_message_arrives_framed_and_intact()
    {
        await using MllpTestPeer peer = MllpTestPeer.Start(_ => MllpTestPeer.Ack(ControlId));

        await Send(peer.Port);
        await WaitForAsync(() => peer.Received.Count == 1);

        string received = peer.Received[0];

        Assert.StartsWith("MSH|^~\\&|", received, StringComparison.Ordinal);
        Assert.EndsWith("\r", received, StringComparison.Ordinal);
        // Framing bytes must not survive into the payload.
        Assert.DoesNotContain('\u000b', received);
        Assert.DoesNotContain('\u001c', received);
    }

    [Fact]
    public async Task AE_is_a_refusal_and_carries_the_reason()
    {
        await using MllpTestPeer peer = MllpTestPeer.Start(_ =>
            MllpTestPeer.Ack(ControlId, "AE", "OBR-4 unknown"));

        MllpSendResult result = await Send(peer.Port);

        Assert.False(result.Delivered);
        Assert.Equal("AE", result.AckCode);
        Assert.Contains("OBR-4 unknown", result.Error!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AR_is_a_refusal()
    {
        await using MllpTestPeer peer = MllpTestPeer.Start(_ => MllpTestPeer.Ack(ControlId, "AR", "unsupported"));

        MllpSendResult result = await Send(peer.Port);

        Assert.False(result.Delivered);
        Assert.Equal("AR", result.AckCode);
    }

    [Fact]
    public async Task An_acknowledgement_for_another_message_is_not_a_delivery()
    {
        // The classic defect: the peer is alive and answers, but about a different message. Counting
        // this as delivered marks a result sent that the RIS never filed.
        await using MllpTestPeer peer = MllpTestPeer.Start(_ => MllpTestPeer.Ack("SOMEONE-ELSE"));

        MllpSendResult result = await Send(peer.Port);

        Assert.False(result.Delivered);
        Assert.Contains("does not confirm this message", result.Error!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reply_without_MSA_is_not_an_acknowledgement()
    {
        await using MllpTestPeer peer = MllpTestPeer.Start(_ =>
            "MSH|^~\\&|RIS|RISFAC|RIG|DANPHE|20261220120000||ADT^A08|X1|P|2.5.1\r");

        MllpSendResult result = await Send(peer.Port);

        Assert.False(result.Delivered);
        Assert.Contains("no MSA", result.Error!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_peer_that_closes_without_answering_is_a_failure()
    {
        await using MllpTestPeer peer = MllpTestPeer.Start(_ => null);

        MllpSendResult result = await Send(peer.Port);

        Assert.False(result.Delivered);
        Assert.Contains("without acknowledging", result.Error!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Silence_is_a_timeout_not_an_acceptance()
    {
        await using MllpTestPeer peer = MllpTestPeer.Start(null);

        MllpSendResult result = await Send(peer.Port, ackTimeoutSeconds: 1);

        Assert.False(result.Delivered);
        Assert.Contains("No acknowledgement", result.Error!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_connection_is_reported_without_throwing()
    {
        int port;

        using (TcpListener probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
        }

        MllpSendResult result = await Send(port);

        Assert.False(result.Delivered);
        Assert.Contains("Could not connect", result.Error!, StringComparison.Ordinal);
    }

    [Fact]
    public void An_acknowledgement_with_no_echoed_control_id_is_still_readable()
    {
        // Some receivers omit MSA-2. That is a weaker answer, but it is not evidence of a different
        // message, so it is accepted rather than discarded.
        MllpSendResult result = MllpClient.Interpret(
            "MSH|^~\\&|RIS|RISFAC|RIG|DANPHE|20261220120000||ACK^R01|A1|P|2.5.1\rMSA|AA\r",
            ControlId);

        Assert.True(result.Delivered);
    }

    [Fact]
    public void An_unrecognised_acknowledgement_code_is_treated_as_a_refusal()
    {
        MllpSendResult result = MllpClient.Interpret(
            "MSH|^~\\&|RIS|RISFAC|RIG|DANPHE|20261220120000||ACK^R01|A1|P|2.5.1\rMSA|ZZ|OUTBOX-123\r",
            ControlId);

        Assert.False(result.Delivered);
        Assert.Equal("ZZ", result.AckCode);
    }

    // ------------------------------------------------------------------------------------

    private static Task<MllpSendResult> Send(int port, int ackTimeoutSeconds = 5)
    {
        MllpClient client = new MllpClient(NullLogger<MllpClient>.Instance);

        Hl7OutboundOptions options = new()
        {
            Enabled = true,
            Host = "127.0.0.1",
            Port = port,
            UseTls = false,
            ReceivingApplication = "RIS",
            ReceivingFacility = "RISFAC",
            ConnectTimeoutSeconds = 5,
            AckTimeoutSeconds = ackTimeoutSeconds
        };

        const string Message =
            "MSH|^~\\&|DANPHE_RIG|DANPHE|RIS|RISFAC|20261220214500||ORU^R01|OUTBOX-123|P|2.5.1\r" +
            "PID|1||P-1^^^DANPHE^MR||Doe^Jane\r" +
            "OBX|1|TX|IMPRESSION^Impression||No acute abnormality.||F\r";

        return client.SendAsync(Message, ControlId, options, CancellationToken.None);
    }

    /// <summary>Waits for a condition the peer records asynchronously, so the test is not timing-dependent.</summary>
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
}
