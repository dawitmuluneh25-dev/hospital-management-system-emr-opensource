using System.Security;
using System.Text;
using Danphe.RadiologyGateway.Configuration;
using FellowOakDicom;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>One <c>application/dicom</c> part lifted out of a STOW-RS request body.</summary>
/// <param name="ContentType">Part content type, kept verbatim for diagnostics.</param>
/// <param name="Bytes">The Part 10 object as received.</param>
public sealed record StowRsPart(string ContentType, byte[] Bytes);

/// <summary>An instance the receiver staged: the pair a sender needs echoed back.</summary>
public sealed record StowRsStored(string SopClassUid, string SopInstanceUid);

/// <summary>An instance the receiver refused, with the reason the sender will see.</summary>
public sealed record StowRsRejected(string SopClassUid, string SopInstanceUid, string Reason);

/// <summary>
/// The result of one STOW-RS request: what was stored, what was refused, and the status that
/// follows from those two facts.
/// </summary>
/// <remarks>
/// The status is derived, never passed in. A sender must not be able to conclude "some of this was
/// archived" unless at least one instance really was staged, and a request where everything failed
/// must not look like a partial success (PS3.18 F.2: 200 all stored, 202 partial, 409 none).
/// </remarks>
public sealed class StowRsOutcome
{
    /// <summary>Instances written to the inbox.</summary>
    public List<StowRsStored> Stored { get; } = new();

    /// <summary>Instances refused before being written.</summary>
    public List<StowRsRejected> Rejected { get; } = new();

    /// <summary>True when at least one instance reached the inbox.</summary>
    public bool AnyStored => Stored.Count > 0;

    /// <summary>True when at least one instance was refused.</summary>
    public bool AnyRejected => Rejected.Count > 0;

    /// <summary>HTTP status the sender should receive.</summary>
    public int StatusCode => AnyStored
        ? (AnyRejected ? StatusCodes.Status202Accepted : StatusCodes.Status200OK)
        : StatusCodes.Status409Conflict;

    internal void Store(string sopClassUid, string sopInstanceUid)
        => Stored.Add(new StowRsStored(sopClassUid, sopInstanceUid));

    internal void Reject(string sopClassUid, string sopInstanceUid, string reason)
        => Rejected.Add(new StowRsRejected(sopClassUid, sopInstanceUid, reason));
}

/// <summary>Counters and last-error state for the DICOMweb receiver, surfaced on <c>/health</c>.</summary>
public sealed class DicomWebState
{
    private long _requests;
    private long _instancesAccepted;
    private long _instancesRejected;

    /// <summary>Store requests received since start, including refused ones.</summary>
    public long Requests => Interlocked.Read(ref _requests);

    /// <summary>Instances staged since start.</summary>
    public long InstancesAccepted => Interlocked.Read(ref _instancesAccepted);

    /// <summary>Instances refused since start.</summary>
    public long InstancesRejected => Interlocked.Read(ref _instancesRejected);

    /// <summary>Most recent refusal or transport error, for the operator.</summary>
    public string? LastError { get; set; }

    /// <summary>UTC time of the most recent store request.</summary>
    public DateTime? LastRequestUtc { get; set; }

    internal void RecordRequest(DateTime now)
    {
        Interlocked.Increment(ref _requests);
        LastRequestUtc = now;
    }

    internal void RecordAccepted() => Interlocked.Increment(ref _instancesAccepted);

    internal void RecordRejected(string reason)
    {
        Interlocked.Increment(ref _instancesRejected);
        LastError = reason;
    }
}

/// <summary>
/// Turns STOW-RS parts into staged inbox instances.
/// </summary>
/// <remarks>
/// Deliberately the same pipeline as the C-STORE listener: <see cref="StudyDatasetMapper"/> for the
/// identity rules, then <see cref="DicomInbox.SaveAsync"/> so the object and its registration sidecar
/// land on disk before the sender is told anything. A second, parallel code path into the archive is
/// how two transports end up disagreeing about patient identity.
/// </remarks>
public sealed class StowRsReceiver
{
    /// <summary>Source label recorded for instances that arrived over DICOMweb rather than DIMSE.</summary>
    public const string SourceLabel = "STOW-RS";

    private readonly DicomInbox _inbox;
    private readonly IOptions<GatewayOptions> _options;
    private readonly DicomWebState _state;
    private readonly ILogger<StowRsReceiver> _logger;

    /// <summary>Creates the receiver over the shared inbox.</summary>
    public StowRsReceiver(
        DicomInbox inbox,
        IOptions<GatewayOptions> options,
        DicomWebState state,
        ILogger<StowRsReceiver> logger)
    {
        _inbox = inbox;
        _options = options;
        _state = state;
        _logger = logger;
    }

    /// <summary>Stages every part it can read; refuses the rest with a reason.</summary>
    public async Task<StowRsOutcome> ReceiveAsync(
        IReadOnlyList<StowRsPart> parts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parts);

        StowRsOutcome outcome = new StowRsOutcome();
        string issuer = _options.Value.Dicom.PatientIdIssuer;

        foreach (StowRsPart part in parts)
        {
            DicomFile file;
            try
            {
                using MemoryStream buffer = new MemoryStream(part.Bytes, writable: false);
                file = await DicomFile.OpenAsync(buffer).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is DicomException or DicomFileException or IOException or InvalidOperationException)
            {
                // Not a Part 10 object. Refusing it is the only honest answer: guessing at the
                // encoding would mean archiving something whose identity we never established.
                Refuse(outcome, string.Empty, string.Empty, "Not a readable DICOM Part 10 object: " + ex.Message);
                continue;
            }

            MappedInstance? mapped = StudyDatasetMapper.Map(file.Dataset, SourceLabel, issuer);

            if (mapped is null)
            {
                Refuse(outcome, string.Empty, string.Empty, "Missing StudyInstanceUID (0020,000D).");
                continue;
            }

            if (!mapped.IsPlausibleStudyUid)
            {
                Refuse(outcome, mapped.SopClassUid, mapped.SopInstanceUid, "StudyInstanceUID is not a syntactically valid UID.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(mapped.SopInstanceUid))
            {
                Refuse(outcome, mapped.SopClassUid, string.Empty, "Missing SOPInstanceUID (0008,0018).");
                continue;
            }

            try
            {
                await _inbox.SaveAsync(mapped, file, cancellationToken).ConfigureAwait(false);
                outcome.Store(mapped.SopClassUid, mapped.SopInstanceUid);
                _state.RecordAccepted();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DicomException)
            {
                // A staging failure is not a delivery. Answering 200 here would tell the sender its
                // study is archived when nothing reached the disk.
                Refuse(outcome, mapped.SopClassUid, mapped.SopInstanceUid, "Could not stage the instance: " + ex.Message);
            }
        }

        _logger.LogInformation(
            "STOW-RS request staged {Stored} instance(s), refused {Rejected}.",
            outcome.Stored.Count,
            outcome.Rejected.Count);

        return outcome;
    }

    private void Refuse(StowRsOutcome outcome, string sopClassUid, string sopInstanceUid, string reason)
    {
        outcome.Reject(sopClassUid, sopInstanceUid, reason);
        _state.RecordRejected(reason);
        _logger.LogWarning("STOW-RS refused an instance: {Reason}", reason);
    }
}

/// <summary>Reads the multipart body of a STOW-RS store request.</summary>
public static class StowRsMultipart
{
    /// <summary>
    /// Extracts the <c>application/dicom</c> parts, enforcing the configured size and count limits.
    /// Returns an error string instead of throwing: a malformed body is a 400, not a crash.
    /// </summary>
    public static async Task<(IReadOnlyList<StowRsPart>? Parts, string? Error)> ReadAsync(
        HttpRequest request,
        DicomWebOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(options);

        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out MediaTypeHeaderValue? mediaType))
        {
            return (null, "Content-Type is missing or unreadable.");
        }

        if (!mediaType.MediaType.Equals("multipart/related", StringComparison.OrdinalIgnoreCase))
        {
            // PS3.18 F.2 requires multipart/related for a store. A single application/dicom body is a
            // different transaction and must not be accepted as if it were the same thing.
            return (null, "Content-Type must be multipart/related (PS3.18 F.2); 'application/dicom' alone is not a store request.");
        }

        string boundary = mediaType.Boundary.ToString();
        if (string.IsNullOrEmpty(boundary))
        {
            return (null, "multipart/related requires a boundary parameter.");
        }

        MultipartReader reader = new MultipartReader(boundary, request.Body);
        List<StowRsPart> parts = new List<StowRsPart>();
        long totalBytes = 0;

        MultipartSection? section;
        while ((section = await reader.ReadNextSectionAsync(cancellationToken).ConfigureAwait(false)) is not null)
        {
            string contentType = section.ContentType ?? string.Empty;

            // PS3.18 allows a metadata part alongside the objects. It carries no pixels, so it is
            // skipped rather than refused - but it must not count as an instance either.
            if (!contentType.StartsWith("application/dicom", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            using MemoryStream buffer = new MemoryStream();
            await section.Body.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);

            totalBytes += buffer.Length;
            if (totalBytes > options.MaxRequestBytes)
            {
                return (null, $"Request body exceeds Gateway:DicomWeb:MaxRequestBytes ({options.MaxRequestBytes} bytes).");
            }

            if (parts.Count >= options.MaxInstancesPerRequest)
            {
                return (null, $"Request carries more than Gateway:DicomWeb:MaxInstancesPerRequest ({options.MaxInstancesPerRequest}) instances.");
            }

            parts.Add(new StowRsPart(contentType, buffer.ToArray()));
        }

        if (parts.Count == 0)
        {
            return (null, "No application/dicom parts were found in the request body.");
        }

        return (parts, null);
    }
}

/// <summary>Renders a STOW-RS response body in the Native DICOM Model (PS3.18 F.2).</summary>
/// <remarks>
/// The shape matters as much as the status: a real sender reads
/// <c>ReferencedSOPSequence</c> to learn what was stored and <c>FailedSOPSequence</c> to learn what to
/// retry. Answering 200 with an empty body would leave the sender unable to distinguish "archived" from
/// "received and dropped".
/// </remarks>
public static class StowRsResponse
{
    /// <summary>Content type of a Native DICOM Model response.</summary>
    public const string ContentType = "application/dicom+xml";

    /// <summary>Builds the XML body for an outcome.</summary>
    public static string Write(StowRsOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);

        StringBuilder xml = new StringBuilder();
        xml.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        xml.Append("<NativeDicomModel>");

        if (outcome.AnyStored)
        {
            xml.Append("<DicomAttribute tag=\"00081199\" vr=\"SQ\" keyword=\"ReferencedSOPSequence\">");
            for (int i = 0; i < outcome.Stored.Count; i++)
            {
                xml.Append("<Item number=\"").Append(i + 1).Append("\">");
                AppendUid(xml, "00081150", "ReferencedSOPClassUID", outcome.Stored[i].SopClassUid);
                AppendUid(xml, "00081155", "ReferencedSOPInstanceUID", outcome.Stored[i].SopInstanceUid);
                xml.Append("</Item>");
            }

            xml.Append("</DicomAttribute>");
        }

        if (outcome.AnyRejected)
        {
            xml.Append("<DicomAttribute tag=\"00081198\" vr=\"SQ\" keyword=\"FailedSOPSequence\">");
            for (int i = 0; i < outcome.Rejected.Count; i++)
            {
                xml.Append("<Item number=\"").Append(i + 1).Append("\">");
                AppendUid(xml, "00081150", "ReferencedSOPClassUID", outcome.Rejected[i].SopClassUid);
                AppendUid(xml, "00081155", "ReferencedSOPInstanceUID", outcome.Rejected[i].SopInstanceUid);

                // 0x0110 Processing Failure: the object was understood and refused on its merits.
                xml.Append("<DicomAttribute tag=\"00081197\" vr=\"US\" keyword=\"FailureReason\">")
                   .Append("<Value number=\"1\">272</Value></DicomAttribute>");
                xml.Append("</Item>");
            }

            xml.Append("</DicomAttribute>");
        }

        xml.Append("</NativeDicomModel>");
        return xml.ToString();
    }

    private static void AppendUid(StringBuilder xml, string tag, string keyword, string value)
    {
        xml.Append("<DicomAttribute tag=\"").Append(tag).Append("\" vr=\"UI\" keyword=\"").Append(keyword).Append("\">");
        if (!string.IsNullOrEmpty(value))
        {
            xml.Append("<Value number=\"1\">").Append(SecurityElement.Escape(value)).Append("</Value>");
        }

        xml.Append("</DicomAttribute>");
    }
}
