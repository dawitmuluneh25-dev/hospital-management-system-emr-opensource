using System.Net;
using System.Net.Sockets;

namespace Danphe.RadiologyGateway.Configuration;

/// <summary>
/// Inbound HL7 v2 listener settings (<c>Gateway:Hl7</c>). Disabled by default: the RIS/HIS host is
/// equipment we do not own, and opening an MLLP port without an approved sender is a port nobody asked for.
/// </summary>
/// <remarks>
/// MLLP carries no authentication — there is no AE title and no credential, only a TCP connection. The
/// two controls that replace it are a bind address and a sender allowlist, which is why binding off
/// loopback is refused outright while TLS is unimplemented: "come from an approved IP over cleartext"
/// is not a security posture, it is a hope.
/// </remarks>
public sealed class Hl7Options
{
    /// <summary>Enables the MLLP listener. Default false.</summary>
    public bool Enabled { get; set; }

    /// <summary>Local address to bind. Loopback by default.</summary>
    public string BindAddress { get; set; } = "127.0.0.1";

    /// <summary>TCP port for MLLP. The plan reserves 2575.</summary>
    public int Port { get; set; } = 2575;

    /// <summary>
    /// Peer addresses allowed to send. Empty means **loopback only** — the opposite of the DICOM
    /// listener's empty-means-any, because here there is no AE title to fall back on.
    /// </summary>
    public string[] AllowedSenderAddresses { get; set; } = Array.Empty<string>();

    /// <summary>Largest accepted message, framing excluded.</summary>
    public int MaxMessageBytes { get; set; } = 1024 * 1024;

    /// <summary>Where received messages and their metadata are staged.</summary>
    public string StorageDirectory { get; set; } = "hl7-inbox";

    /// <summary>
    /// Propagate staged ADT messages to the EMR. Off means messages are staged and acknowledged but
    /// never leave the gateway, which is a diagnostic setting rather than a deployment one.
    /// </summary>
    public bool RegisterAdt { get; set; } = true;

    /// <summary>
    /// Accept inbound ORU^R01 as a report revision. Default false: until an operator turns it on, an ORU is
    /// answered AE, which is the safe answer for a site that has no report path wired to its EMR yet.
    /// </summary>
    public bool IntakeOru { get; set; }

    /// <summary>How often the registration sweep looks for unmarked messages.</summary>
    public int RegistrationPollSeconds { get; set; } = 15;

    /// <summary>Application name this gateway asserts in outbound MSH-3 / ACK MSH-5.</summary>
    public string SendingApplication { get; set; } = "DANPHE_RIG";

    /// <summary>Facility this gateway asserts in outbound MSH-4 / ACK MSH-6.</summary>
    public string SendingFacility { get; set; } = "DANPHE";

    /// <summary>True when <paramref name="address"/> may send, honouring the loopback default.</summary>
    public bool IsSenderAllowed(IPAddress? address)
    {
        if (address is null)
        {
            return false;
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        return AllowedSenderAddresses.Any(allowed =>
            IPAddress.TryParse(allowed?.Trim(), out IPAddress? parsed) && parsed.Equals(address));
    }

    /// <summary>Returns human-readable problems; empty means the listener can be started.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();

        if (!Enabled)
        {
            return problems;
        }

        if (!IPAddress.TryParse(BindAddress, out IPAddress? bind))
        {
            problems.Add("Gateway:Hl7:BindAddress must be a literal IP address (for example 127.0.0.1).");
        }
        else if (bind.AddressFamily is not (AddressFamily.InterNetwork or AddressFamily.InterNetworkV6))
        {
            problems.Add("Gateway:Hl7:BindAddress must be an IPv4 or IPv6 address.");
        }
        else if (!IPAddress.IsLoopback(bind))
        {
            // MLLP over TLS is the production requirement; until it exists, refuse rather than ship a
            // cleartext clinical feed that looks approved because it started.
            problems.Add("Gateway:Hl7:BindAddress must be loopback until MLLP over TLS is implemented: an off-host cleartext feed carries patient data in the clear.");
        }

        if (Port is < 1 or > 65535)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Hl7:Port must be between 1 and 65535 (found {Port})."));
        }

        if (MaxMessageBytes is < 4096 or > 16 * 1024 * 1024)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Hl7:MaxMessageBytes must be between 4096 and 16777216 (found {MaxMessageBytes})."));
        }

        if (string.IsNullOrWhiteSpace(StorageDirectory))
        {
            problems.Add("Gateway:Hl7:StorageDirectory is required when the listener is enabled.");
        }

        if (RegistrationPollSeconds < 5)
        {
            // A tighter loop than this is a busy-wait against the EMR for no clinical benefit.
            problems.Add(FormattableString.Invariant(
                $"Gateway:Hl7:RegistrationPollSeconds must be at least 5 (found {RegistrationPollSeconds})."));
        }

        return problems;
    }
}
