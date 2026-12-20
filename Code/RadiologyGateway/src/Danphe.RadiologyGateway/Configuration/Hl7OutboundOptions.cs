using System.Net;

namespace Danphe.RadiologyGateway.Configuration;

/// <summary>
/// Outbound HL7 v2 delivery settings (<c>Gateway:Hl7Outbound</c>). Disabled by default.
/// </summary>
/// <remarks>
/// <para>
/// This is the sending half of the MLLP pair: the gateway opens a connection to the RIS/HIS, frames one
/// message, and waits for the acknowledgement. The receiving half (<see cref="Hl7Options"/>) is a
/// separate switch on purpose — a site can accept ADT before it is allowed to emit results, and the
/// failure modes of the two directions have nothing in common.
/// </para>
/// <para>
/// <b>Cleartext is refused off the loopback.</b> MLLP carries no authentication and no encryption of its
/// own; a result message contains a patient's name, date of birth, accession and report text. Sending
/// that across a network in the clear because "the RIS is on the clinical VLAN" is how a hospital ends
/// up in a breach report. Loopback is allowed without TLS because a lab bench is not a network.
/// </para>
/// </remarks>
public sealed class Hl7OutboundOptions
{
    /// <summary>Configuration section name, relative to <c>Gateway</c>.</summary>
    public const string SectionName = "Hl7Outbound";

    /// <summary>Enables outbound result delivery. Default false.</summary>
    public bool Enabled { get; set; }

    /// <summary>RIS/HIS host name or address.</summary>
    public string Host { get; set; } = "127.0.0.1";

    /// <summary>MLLP port on the peer. The plan reserves 2575.</summary>
    public int Port { get; set; } = 2575;

    /// <summary>
    /// Wrap the connection in TLS. Required for any host that is not loopback.
    /// </summary>
    public bool UseTls { get; set; }

    /// <summary>
    /// Accept a peer certificate that does not validate. Only for a lab with a self-signed test peer:
    /// enabling this in production turns TLS into obfuscation.
    /// </summary>
    public bool AllowUntrustedCertificate { get; set; }

    /// <summary>Application this gateway asserts in MSH-3.</summary>
    public string SendingApplication { get; set; } = "DANPHE_RIG";

    /// <summary>Facility this gateway asserts in MSH-4.</summary>
    public string SendingFacility { get; set; } = "DANPHE";

    /// <summary>
    /// Application the peer expects in MSH-5. Required when enabled: a message addressed to nobody is
    /// refused by well-behaved interfaces, and the failure looks like a network fault.
    /// </summary>
    public string ReceivingApplication { get; set; } = string.Empty;

    /// <summary>Facility the peer expects in MSH-6. Required when enabled.</summary>
    public string ReceivingFacility { get; set; } = string.Empty;

    /// <summary>HL7 version asserted in MSH-12. The plan fixes 2.5.1.</summary>
    public string VersionId { get; set; } = "2.5.1";

    /// <summary>How often the outbox is polled.</summary>
    public int PollSeconds { get; set; } = 15;

    /// <summary>Maximum rows claimed per poll.</summary>
    public int MaxBatch { get; set; } = 20;

    /// <summary>TCP connect timeout.</summary>
    public int ConnectTimeoutSeconds { get; set; } = 10;

    /// <summary>How long to wait for the acknowledgement before treating the attempt as failed.</summary>
    public int AckTimeoutSeconds { get; set; } = 15;

    /// <summary>Largest accepted acknowledgement, framing excluded.</summary>
    public int MaxAckBytes { get; set; } = 64 * 1024;

    /// <summary>
    /// Attempts after which a row is dead-lettered instead of retried. Counted across restarts, because
    /// the count lives on the row rather than in the process.
    /// </summary>
    public int MaxAttempts { get; set; } = 10;

    /// <summary>Returns human-readable problems; empty means delivery can be attempted.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();

        if (!Enabled)
        {
            return problems;
        }

        if (string.IsNullOrWhiteSpace(Host))
        {
            problems.Add("Gateway:Hl7Outbound:Host is required when outbound delivery is enabled.");
        }
        else if (!UseTls && !IsLoopbackHost(Host))
        {
            problems.Add(
                "Gateway:Hl7Outbound:UseTls must be true for a non-loopback host: MLLP over cleartext carries patient demographics and report text across the network.");
        }

        if (Port is < 1 or > 65535)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Hl7Outbound:Port must be between 1 and 65535 (found {Port})."));
        }

        if (string.IsNullOrWhiteSpace(ReceivingApplication))
        {
            problems.Add("Gateway:Hl7Outbound:ReceivingApplication is required (MSH-5): the peer's interface will not route a message addressed to nobody.");
        }

        if (string.IsNullOrWhiteSpace(ReceivingFacility))
        {
            problems.Add("Gateway:Hl7Outbound:ReceivingFacility is required (MSH-6).");
        }

        if (PollSeconds < 5)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Hl7Outbound:PollSeconds must be at least 5 (found {PollSeconds})."));
        }

        if (MaxBatch is < 1 or > 100)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Hl7Outbound:MaxBatch must be between 1 and 100 (found {MaxBatch})."));
        }

        if (ConnectTimeoutSeconds is < 1 or > 120)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Hl7Outbound:ConnectTimeoutSeconds must be between 1 and 120 (found {ConnectTimeoutSeconds})."));
        }

        if (AckTimeoutSeconds is < 1 or > 300)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Hl7Outbound:AckTimeoutSeconds must be between 1 and 300 (found {AckTimeoutSeconds})."));
        }

        if (MaxAttempts is < 1 or > 50)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Hl7Outbound:MaxAttempts must be between 1 and 50 (found {MaxAttempts})."));
        }

        if (string.IsNullOrWhiteSpace(VersionId))
        {
            problems.Add("Gateway:Hl7Outbound:VersionId is required (MSH-12).");
        }

        return problems;
    }

    /// <summary>True when <paramref name="host"/> is a loopback literal, where cleartext is acceptable.</summary>
    /// <param name="host">Configured host name or address.</param>
    public static bool IsLoopbackHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        string trimmed = host.Trim();

        if (string.Equals(trimmed, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return IPAddress.TryParse(trimmed, out IPAddress? address) && IPAddress.IsLoopback(address);
    }
}
