using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Danphe.RadiologyGateway.Configuration;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>
/// Forwards a DICOMweb read to the archive and returns what the archive said.
/// </summary>
/// <remarks>
/// <para>
/// The proxy builds every upstream URL itself from validated segments; a caller never supplies a path or
/// a query string that is passed through unfiltered. That is the whole security model: the set of
/// expressible requests is fixed at compile time, so no amount of encoding trickery reaches a different
/// endpoint or a different host.
/// </para>
/// <para>
/// A search forwards only the DICOMweb query parameters a viewer legitimately needs, and clamps
/// <c>limit</c>. An unknown parameter is dropped rather than forwarded — a viewer that asks for
/// something this gateway does not offer should get the default answer, not an error, but it must not be
/// able to reach archive-specific extensions through this door.
/// </para>
/// <para>
/// Responses are read with a hard byte cap. A retrieve that would exceed it is refused instead of
/// buffered, because the alternative is one viewer request exhausting the gateway's memory.
/// </para>
/// </remarks>
public sealed class DicomWebProxy
{
    /// <summary>UIDs are digits and dots; anything else is refused before it becomes part of a URL.</summary>
    private static readonly Regex UidPattern = new("^[0-9]+(\\.[0-9]+)*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Frame lists are comma-separated frame numbers.</summary>
    private static readonly Regex FrameListPattern = new("^[0-9]+(,[0-9]+)*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Search parameters this proxy forwards, lowercase.</summary>
    private static readonly HashSet<string> AllowedQueryKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "patientid",
        "patientname",
        "accessionnumber",
        "studyinstanceuid",
        "studydate",
        "modality",
        "limit",
        "offset",
        "includefield"
    };

    private readonly HttpClient _http;
    private readonly IOptions<GatewayOptions> _options;
    private readonly ViewerState _state;

    /// <summary>Creates the proxy.</summary>
    public DicomWebProxy(HttpClient http, IOptions<GatewayOptions> options, ViewerState state)
    {
        ArgumentNullException.ThrowIfNull(http);
        _http = http;
        _options = options;
        _state = state;
    }

    /// <summary>Result of one proxied request.</summary>
    public sealed record ProxyResult(HttpStatusCode Status, string? ContentType, byte[] Body, bool Truncated);

    /// <summary>
    /// Builds the upstream URL for a search, applying the parameter allowlist and the limit clamp.
    /// </summary>
    /// <param name="segments">Path segments below the archive's DICOMweb base, already validated by the caller.</param>
    /// <param name="query">Caller query parameters.</param>
    /// <exception cref="ViewerProxyException">The path is not expressible through this proxy.</exception>
    public string BuildUrl(IReadOnlyList<string> segments, IEnumerable<KeyValuePair<string, string?>>? query)
    {
        ArgumentNullException.ThrowIfNull(segments);

        ViewerOptions viewer = _options.Value.Viewer;

        var builder = new StringBuilder(viewer.PacsDicomWebBaseUrl.TrimEnd('/'));

        foreach (string segment in segments)
        {
            if (!IsAllowedSegment(segment))
            {
                throw new ViewerProxyException(
                    "Refused a path segment that is not a UID, a fixed DICOMweb keyword or a frame list.");
            }

            builder.Append('/').Append(Uri.EscapeDataString(segment));
        }

        if (query is not null)
        {
            var forwarded = new List<string>();

            foreach (KeyValuePair<string, string?> pair in query)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || !AllowedQueryKeys.Contains(pair.Key))
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(pair.Value))
                {
                    continue;
                }

                string safe = pair.Value!.Length > 256 ? pair.Value[..256] : pair.Value;

                if (string.Equals(pair.Key, "limit", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(safe, NumberStyles.Integer, CultureInfo.InvariantCulture, out int limit))
                {
                    // A viewer asking for 5000 records gets the configured cap, not an error and not the
                    // archive's default: the cap is this gateway's policy, and it should be predictable.
                    safe = Math.Clamp(limit, 1, viewer.MaxResultsPerQuery).ToString(CultureInfo.InvariantCulture);
                }

                forwarded.Add(Uri.EscapeDataString(pair.Key) + "=" + Uri.EscapeDataString(safe));
            }

            if (forwarded.Count > 0)
            {
                builder.Append('?').Append(string.Join('&', forwarded));
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Performs the upstream read and returns its status, content type and body.
    /// </summary>
    /// <param name="url">URL produced by <see cref="BuildUrl"/>.</param>
    /// <param name="accept">Accept header to request; defaults to DICOM JSON.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<ProxyResult> GetAsync(string url, string? accept, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        ViewerOptions viewer = _options.Value.Viewer;

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("Accept", string.IsNullOrWhiteSpace(accept) ? "application/dicom+json" : accept);

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(viewer.TimeoutSeconds));

        try
        {
            using HttpResponseMessage response = await _http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                .ConfigureAwait(false);

            if (response.Content.Headers.ContentLength is long declared && declared > viewer.MaxResponseBytes)
            {
                throw new ViewerProxyException(FormattableString.Invariant(
                    $"The archive announced {declared} bytes, above the {viewer.MaxResponseBytes}-byte cap."));
            }

            using Stream upstream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            byte[] chunk = new byte[81920];
            int read;

            while ((read = await upstream.ReadAsync(chunk, timeout.Token).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > viewer.MaxResponseBytes)
                {
                    throw new ViewerProxyException(FormattableString.Invariant(
                        $"The response exceeded the {viewer.MaxResponseBytes}-byte cap while being read; it was refused rather than buffered."));
                }

                buffer.Write(chunk, 0, read);
            }

            string? contentType = response.Content.Headers.ContentType?.ToString();

            _state.RecordSuccess((int)Math.Min(buffer.Length, int.MaxValue), viewer.PacsDicomWebBaseUrl);

            return new ProxyResult(response.StatusCode, contentType, buffer.ToArray(), Truncated: false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            string reason = FormattableString.Invariant(
                $"The archive did not answer within {viewer.TimeoutSeconds} seconds.");
            _state.RecordFailure(reason);
            throw new ViewerProxyException(reason);
        }
        catch (HttpRequestException ex)
        {
            _state.RecordFailure(ex.Message);
            throw new ViewerProxyException("The archive could not be reached: " + ex.Message);
        }
    }

    /// <summary>Validates a DICOM UID (digits and dots, at most 64 characters).</summary>
    public static bool IsUid(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 64)
        {
            return false;
        }

        return UidPattern.IsMatch(value);
    }

    /// <summary>Validates a frame list such as <c>1</c> or <c>1,2,3</c>.</summary>
    public static bool IsFrameList(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 256)
        {
            return false;
        }

        return FrameListPattern.IsMatch(value);
    }

    /// <summary>
    /// A segment is allowed when it is a UID, a frame list, or one of the fixed DICOMweb keywords used by
    /// the routes this proxy exposes. Nothing else — no dots except in a UID, no slashes, no percent
    /// escapes.
    /// </summary>
    private static bool IsAllowedSegment(string segment)
    {
        if (string.IsNullOrWhiteSpace(segment) || segment.Length > 512)
        {
            return false;
        }

        if (IsUid(segment) || IsFrameList(segment))
        {
            return true;
        }

        return segment switch
        {
            "studies" => true,
            "metadata" => true,
            "series" => true,
            "instances" => true,
            "frames" => true,
            "rendered" => true,
            _ => false
        };
    }
}

/// <summary>Counters and last-error state for the read proxy, surfaced on <c>/health</c>.</summary>
public sealed class ViewerState
{
    private long _requests;
    private long _failures;
    private long _bytes;

    /// <summary>Requests answered (any status, including 4xx from the archive).</summary>
    public long Requests => Interlocked.Read(ref _requests);

    /// <summary>Requests that could not be answered because the archive failed.</summary>
    public long Failures => Interlocked.Read(ref _failures);

    /// <summary>Response bytes forwarded to clients.</summary>
    public long BytesForwarded => Interlocked.Read(ref _bytes);

    /// <summary>Last failure text, cleared on the next success.</summary>
    public string? LastError { get; private set; }

    /// <summary>When the last successful read happened (UTC).</summary>
    public DateTime? LastSuccessUtc { get; private set; }

    /// <summary>Archive base URL the proxy last answered from, for <c>/health</c>.</summary>
    public string? Upstream { get; private set; }

    internal void RecordSuccess(int bytes, string upstream)
    {
        Interlocked.Increment(ref _requests);
        Interlocked.Add(ref _bytes, bytes);
        LastSuccessUtc = DateTime.UtcNow;
        Upstream = upstream;
        LastError = null;
    }

    internal void RecordFailure(string reason)
    {
        Interlocked.Increment(ref _requests);
        Interlocked.Increment(ref _failures);
        LastError = reason;
    }
}

/// <summary>A request this proxy will not express, or an upstream failure it will not paper over.</summary>
public sealed class ViewerProxyException : Exception
{
    /// <summary>Creates the exception.</summary>
    public ViewerProxyException(string message) : base(message) { }
}
