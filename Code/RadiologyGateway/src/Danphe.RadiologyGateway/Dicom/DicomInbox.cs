using System.Text.Json;
using Danphe.RadiologyGateway.Configuration;
using DanpheEMR.Contracts.Radiology;
using FellowOakDicom;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>Counters and last-error state for the inbound DICOM listener, surfaced on <c>/health</c>.</summary>
public sealed class DicomScpState
{
    private long _instancesReceived;
    private long _instancesRejected;
    private long _registrationsSucceeded;
    private long _registrationFailures;

    /// <summary>Instances written to the inbox since start.</summary>
    public long InstancesReceived => Interlocked.Read(ref _instancesReceived);

    /// <summary>Instances refused before being written (no study UID, bad context, unknown AE).</summary>
    public long InstancesRejected => Interlocked.Read(ref _instancesRejected);

    /// <summary>Registrations the EMR accepted (including idempotent replays).</summary>
    public long RegistrationsSucceeded => Interlocked.Read(ref _registrationsSucceeded);

    /// <summary>Registration attempts that failed and are still pending retry.</summary>
    public long RegistrationFailures => Interlocked.Read(ref _registrationFailures);

    /// <summary>True once the listener is bound and accepting associations.</summary>
    public bool Listening { get; set; }

    /// <summary>Port the listener bound to, when listening.</summary>
    public int Port { get; set; }

    /// <summary>AE title the listener answers to, when listening.</summary>
    public string AeTitle { get; set; } = string.Empty;

    /// <summary>Most recent rejection or registration failure, for the operator.</summary>
    public string? LastError { get; set; }

    /// <summary>UTC time of the most recent accepted instance.</summary>
    public DateTime? LastInstanceUtc { get; set; }

    internal void RecordReceived() => Interlocked.Increment(ref _instancesReceived);

    internal void RecordRejected(string reason)
    {
        Interlocked.Increment(ref _instancesRejected);
        LastError = reason;
    }

    internal void RecordRegistered()
    {
        Interlocked.Increment(ref _registrationsSucceeded);
    }

    internal void RecordRegistrationFailure(string reason)
    {
        Interlocked.Increment(ref _registrationFailures);
        LastError = reason;
    }
}

/// <summary>A staged instance that still owes the EMR a registration call.</summary>
/// <param name="MarkerPath">Sidecar file holding the registration payload.</param>
/// <param name="Registration">Payload read back from the sidecar.</param>
public sealed record PendingRegistration(string MarkerPath, StudyRegistrationDto Registration);

/// <summary>
/// Durable staging area for received instances: pixels land here first, the index call happens
/// afterwards, and a failed index call is retried from the sidecar rather than lost.
/// </summary>
/// <remarks>
/// Ordering is the contract (plan §8, "persist before acknowledging"): the instance is on disk before
/// the C-STORE response is Success, and the registration sidecar is written in the same step, so a
/// crash between the two leaves a pending marker instead of an orphaned file.
/// </remarks>
public sealed class DicomInbox
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = null
    };

    private readonly string _root;
    private readonly DicomForwardQueue? _forwardQueue;

    /// <summary>Creates the inbox under the configured storage directory.</summary>
    /// <param name="options">Gateway configuration.</param>
    /// <param name="forwardQueue">
    /// Outbound queue, when forwarding is configured. Null means "stage only", which is what a lab or
    /// a test run wants and what the shipped configuration does.
    /// </param>
    public DicomInbox(IOptions<GatewayOptions> options, DicomForwardQueue? forwardQueue = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        _forwardQueue = forwardQueue;

        _root = ResolveRoot(options.Value.Dicom.StorageDirectory);
        Directory.CreateDirectory(_root);
    }

    /// <summary>
    /// Resolves the staging directory the same way for the inbox and the outbound queue, so the two
    /// can never disagree about where a study lives.
    /// </summary>
    /// <remarks>
    /// A relative path must not resolve against the working directory: a Windows Service and a console
    /// launch have different working directories, and the failure mode is patient data written
    /// somewhere nobody chose. Relative paths are anchored to the application directory.
    /// </remarks>
    public static string ResolveRoot(string configured)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configured);

        return Path.GetFullPath(
            Path.IsPathRooted(configured)
                ? configured
                : Path.Combine(AppContext.BaseDirectory, configured));
    }

    /// <summary>Root directory of the staging area.</summary>
    public string Root => _root;

    /// <summary>Writes the instance and its registration sidecar; returns the instance path.</summary>
    public async Task<string> SaveAsync(MappedInstance mapped, DicomFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mapped);
        ArgumentNullException.ThrowIfNull(file);

        string directory = Path.Combine(_root, Segment(mapped.StudyInstanceUid), Segment(mapped.SeriesInstanceUid));
        Directory.CreateDirectory(directory);

        string instancePath = Path.Combine(directory, Segment(mapped.SopInstanceUid) + ".dcm");
        // fo-dicom's overload takes DicomWriteOptions, not a token; the write is short and the
        // association's own timeout bounds it.
        await file.SaveAsync(instancePath).ConfigureAwait(false);

        // Sidecar first-class, not a log line: it is what the retry loop reads.
        string markerPath = instancePath + ".pending.json";
        string payload = JsonSerializer.Serialize(mapped.Registration, JsonOptions);
        await File.WriteAllTextAsync(markerPath, payload, cancellationToken).ConfigureAwait(false);

        // The intent to archive is recorded here, before the modality is told Success. If this throws,
        // the caller answers ProcessingFailure and the modality retries — which is the correct outcome,
        // because an instance the archive will never see is not successfully received.
        _forwardQueue?.Enqueue(instancePath);

        return instancePath;
    }

    /// <summary>Enumerates sidecars still awaiting a successful registration.</summary>
    public IReadOnlyList<PendingRegistration> EnumeratePending()
    {
        var pending = new List<PendingRegistration>();

        foreach (string markerPath in Directory.EnumerateFiles(_root, "*.pending.json", SearchOption.AllDirectories))
        {
            StudyRegistrationDto? registration;
            try
            {
                registration = JsonSerializer.Deserialize<StudyRegistrationDto>(File.ReadAllText(markerPath), JsonOptions);
            }
            catch (JsonException)
            {
                // A truncated sidecar cannot be retried; drop it and let the file stay visible.
                File.Delete(markerPath);
                continue;
            }

            if (registration?.StudyInstanceUID is { Length: > 0 })
            {
                pending.Add(new PendingRegistration(markerPath, registration));
            }
        }

        return pending;
    }

    /// <summary>Removes the sidecar once the EMR has accepted the registration.</summary>
    public void MarkRegistered(PendingRegistration pending)
    {
        ArgumentNullException.ThrowIfNull(pending);
        if (File.Exists(pending.MarkerPath))
        {
            File.Delete(pending.MarkerPath);
        }
    }

    private static string Segment(string value)
    {
        // UIDs are digits and dots. Anything else is untrusted input from the network and must not
        // be allowed to steer the write path.
        if (string.IsNullOrWhiteSpace(value))
        {
            return "_unknown";
        }

        Span<char> buffer = stackalloc char[Math.Min(value.Length, 64)];
        int length = 0;
        foreach (char c in value)
        {
            if (length == buffer.Length)
            {
                break;
            }

            buffer[length++] = char.IsAsciiDigit(c) || c == '.' ? c : '_';
        }

        string sanitized = new string(buffer[..length]);
        return sanitized.Trim('.') is { Length: > 0 } trimmed ? trimmed : "_unknown";
    }
}
