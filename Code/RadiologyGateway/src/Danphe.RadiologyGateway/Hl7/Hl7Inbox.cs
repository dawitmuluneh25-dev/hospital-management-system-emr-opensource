using System.Text;
using System.Text.Json;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Dicom;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Hl7;

/// <summary>Counters and last-error state for the MLLP listener, surfaced on <c>/health</c>.</summary>
public sealed class Hl7State
{
    private long _messagesReceived;
    private long _acksSent;
    private long _naksSent;
    private long _registered;
    private long _registrationFailures;

    /// <summary>Messages that framed and parsed, whether or not they were accepted.</summary>
    public long MessagesReceived => Interlocked.Read(ref _messagesReceived);

    /// <summary>AA acknowledgements sent.</summary>
    public long AcksSent => Interlocked.Read(ref _acksSent);

    /// <summary>AE/AR acknowledgements sent.</summary>
    public long NaksSent => Interlocked.Read(ref _naksSent);

    /// <summary>True once the socket is bound and accepting connections.</summary>
    public bool Listening { get; set; }

    /// <summary>Port the listener bound to, when listening.</summary>
    public int Port { get; set; }

    /// <summary>Local address the listener bound to, when listening.</summary>
    public string BindAddress { get; set; } = string.Empty;

    /// <summary>Type of the most recent accepted message, for example <c>ADT^A08</c>.</summary>
    public string? LastMessageType { get; set; }

    /// <summary>UTC time of the most recent accepted message.</summary>
    public DateTime? LastMessageUtc { get; set; }

    /// <summary>Most recent rejection or connection error, for the operator.</summary>
    public string? LastError { get; set; }

    /// <summary>Messages recorded in the EMR by the registration sweep.</summary>
    public long AdtRegistered => Interlocked.Read(ref _registered);

    /// <summary>Registration attempts that failed; the message stays staged and is retried.</summary>
    public long RegistrationFailures => Interlocked.Read(ref _registrationFailures);

    /// <summary>UTC time of the most recent successful registration.</summary>
    public DateTime? LastRegistrationUtc { get; set; }

    /// <summary>Most recent registration failure, for the operator.</summary>
    public string? LastRegistrationError { get; set; }

    internal void RecordMessage()
    {
        Interlocked.Increment(ref _messagesReceived);
    }

    internal void RecordRegistered()
    {
        Interlocked.Increment(ref _registered);
        LastRegistrationUtc = DateTime.UtcNow;
    }

    internal void RecordRegistrationFailure(string reason)
    {
        Interlocked.Increment(ref _registrationFailures);
        LastRegistrationError = reason;
    }

    internal void RecordAck()
    {
        Interlocked.Increment(ref _acksSent);
    }

    internal void RecordNak(string reason)
    {
        Interlocked.Increment(ref _naksSent);
        LastError = reason;
    }
}

/// <summary>Sidecar facts kept next to a staged message, so a replay needs no re-parsing.</summary>
/// <param name="ControlId">MSH-10 as received.</param>
/// <param name="MessageType">Message code and trigger, for example <c>ADT^A08</c>.</param>
/// <param name="VersionId">MSH-12 as received.</param>
/// <param name="PeerAddress">Remote address the message arrived from.</param>
/// <param name="ReceivedUtc">When it arrived.</param>
/// <param name="RawLength">Payload length, framing excluded.</param>
public sealed record Hl7MessageMetadata(
    string ControlId,
    string MessageType,
    string VersionId,
    string PeerAddress,
    DateTime ReceivedUtc,
    int RawLength);

/// <summary>
/// Durable staging for received HL7 messages: the message lands on disk before an AA is returned.
/// </summary>
/// <remarks>
/// Same ordering rule as the DICOM inbox (plan §8, "persist before acknowledging"): an AA tells the
/// sender it can forget the message, so acknowledging first and writing second would lose exactly the
/// messages that mattered. Files are keyed by control id, which makes a sender's retransmission after a
/// timeout idempotent instead of duplicating the message.
/// </remarks>
public sealed class Hl7Inbox
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _root;

    /// <summary>Creates the inbox under the configured storage directory.</summary>
    public Hl7Inbox(IOptions<GatewayOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        // Anchored the same way as the DICOM staging area: never the process working directory, because
        // a service and a console launch disagree about what that is.
        _root = DicomInbox.ResolveRoot(options.Value.Hl7.StorageDirectory);
        Directory.CreateDirectory(_root);
    }

    /// <summary>Root directory of the staging area.</summary>
    public string Root => _root;

    /// <summary>Writes the message and its metadata; returns the message path.</summary>
    public async Task<string> SaveAsync(
        Hl7Message message,
        string peerAddress,
        DateTime receivedUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        string directory = Path.Combine(_root, receivedUtc.ToString("yyyyMMdd"));
        Directory.CreateDirectory(directory);

        string path = Path.Combine(directory, FileName(message.ControlId) + ".hl7");
        await File.WriteAllTextAsync(path, message.Raw, Encoding.UTF8, cancellationToken).ConfigureAwait(false);

        Hl7MessageMetadata metadata = new Hl7MessageMetadata(
            message.ControlId,
            message.MessageType,
            message.VersionId,
            peerAddress,
            receivedUtc,
            message.Raw.Length);

        await File.WriteAllTextAsync(
            path + ".meta.json",
            JsonSerializer.Serialize(metadata, JsonOptions),
            Encoding.UTF8,
            cancellationToken).ConfigureAwait(false);

        return path;
    }

    private static string FileName(string controlId)
    {
        if (string.IsNullOrWhiteSpace(controlId))
        {
            return "unidentified";
        }

        Span<char> buffer = stackalloc char[Math.Min(controlId.Length, 64)];
        int length = 0;
        foreach (char c in controlId)
        {
            if (length == buffer.Length)
            {
                break;
            }

            buffer[length++] = char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_';
        }

        string sanitized = new string(buffer[..length]).Trim('_');
        return sanitized.Length > 0 ? sanitized : "unidentified";
    }
}
