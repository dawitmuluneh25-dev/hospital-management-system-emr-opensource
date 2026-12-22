namespace Danphe.RadiologyGateway.Configuration;

/// <summary>
/// Read-only DICOMweb proxy settings (<c>Gateway:Viewer</c>): QIDO-RS and WADO-RS in front of the
/// archive, for the new study route that decision D3 adds beside the legacy Cornerstone viewer.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a proxy rather than a browser pointed at the archive.</b> Three reasons, all of them about
/// what a radiologist's workstation is allowed to reach: the archive's credentials stay on the gateway;
/// the archive does not have to be routable from every desktop; and every read passes one place where it
/// can be counted, capped and refused. A viewer that talks to the PACS directly is convenient until the
/// first time someone asks who opened a study.
/// </para>
/// <para>
/// <b>Read-only by construction.</b> Only QIDO-RS (search) and WADO-RS (retrieve) are proxied. There is
/// no STOW, no delete, no stored-query write: a viewer never needs to write, so the route cannot.
/// </para>
/// <para>
/// <b>Fail-closed defaults.</b> Disabled; a token is mandatory; cleartext to a non-loopback archive is
/// refused at startup; every request is size-capped and time-limited. The proxy forwards a fixed shape
/// of request and never a caller-supplied URL.
/// </para>
/// </remarks>
public sealed class ViewerOptions
{
    /// <summary>Path base the read endpoints are mounted under.</summary>
    public const string DefaultPrefix = "/viewer";

    /// <summary>Shortest acceptable API token, matching the inbound DICOMweb rule.</summary>
    public const int MinimumTokenLength = 32;

    /// <summary>Whether the proxy is mounted at all.</summary>
    public bool Enabled { get; set; }

    /// <summary>Path base, for example <c>/viewer</c>. Must start with a slash and not end with one.</summary>
    public string Prefix { get; set; } = DefaultPrefix;

    /// <summary>
    /// Archive DICOMweb base URL, ending with the archive's request path, for example
    /// <c>https://pacs.example:8443/dcm4chee-arc/aets/DCM4CHEE/rs</c>. Required when enabled.
    /// </summary>
    public string PacsDicomWebBaseUrl { get; set; } = string.Empty;

    /// <summary>Shared bearer token a viewer client must present. Required whenever the proxy is enabled.</summary>
    public string ApiToken { get; set; } = string.Empty;

    /// <summary>Permits a cleartext archive URL. Only for an isolated lab; echoed on <c>/health</c>.</summary>
    public bool AllowCleartext { get; set; }

    /// <summary>Largest response body the proxy will accept, in bytes. Default 128 MiB (a whole study's metadata is far smaller; frames are not).</summary>
    public int MaxResponseBytes { get; set; } = 128 * 1024 * 1024;

    /// <summary>Upstream request timeout, in seconds.</summary>
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>Largest <c>limit</c> a search may ask for; larger values are clamped (1..500).</summary>
    public int MaxResultsPerQuery { get; set; } = 100;

    /// <summary>
    /// Origins a browser may call the read endpoints from, for example <c>http://127.0.0.1:5099</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Empty means <b>same origin only</b>, which is what a deployment behind one reverse proxy needs
    /// and what a reader should get by default. The EMR's viewer page is served from the EMR origin and
    /// calls the gateway's origin, so unless the two are put behind one host this list must name the EMR.
    /// </para>
    /// <para>
    /// This was found the only way it could be: the page fetched, the browser refused, and the study
    /// metadata never appeared. A gateway a browser cannot call is a viewer that shows a button.
    /// </para>
    /// </remarks>
    public string[] AllowedOrigins { get; set; } = Array.Empty<string>();

    /// <summary>Largest number of origins accepted, so a typo cannot turn into an open proxy.</summary>
    public const int MaxAllowedOrigins = 10;

    /// <summary>Name of the CORS policy the read endpoints require.</summary>
    public const string CorsPolicyName = "viewer-read";

    /// <summary>Path a search is answered on, derived from <see cref="Prefix"/>.</summary>
    public string StudiesPath => Prefix.TrimEnd('/') + "/studies";

    /// <summary>Returns configuration problems; only meaningful when <see cref="Enabled"/> is true.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();

        if (!Enabled)
        {
            return problems;
        }

        if (!Prefix.StartsWith('/') || Prefix.Length < 2 || Prefix.EndsWith('/'))
        {
            problems.Add("Gateway:Viewer:Prefix must start with '/' and must not end with one (for example /viewer).");
        }

        if (string.IsNullOrWhiteSpace(ApiToken))
        {
            problems.Add("Gateway:Viewer:ApiToken is required: an unauthenticated proxy to patient images is not acceptable.");
        }
        else if (ApiToken.Length < MinimumTokenLength)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Viewer:ApiToken must be at least {MinimumTokenLength} characters (found {ApiToken.Length})."));
        }

        if (string.IsNullOrWhiteSpace(PacsDicomWebBaseUrl))
        {
            problems.Add("Gateway:Viewer:PacsDicomWebBaseUrl is required when the proxy is enabled.");
        }
        else if (!Uri.TryCreate(PacsDicomWebBaseUrl, UriKind.Absolute, out Uri? upstream))
        {
            problems.Add("Gateway:Viewer:PacsDicomWebBaseUrl must be an absolute URL.");
        }
        else
        {
            bool loopback = upstream.IsLoopback;
            bool isHttps = string.Equals(upstream.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);

            if (!isHttps && !loopback)
            {
                // Stricter than the other hops, on purpose. AllowCleartext exists to make a loopback lab
                // work without certificates; it is not a licence to send patient images across the LAN in
                // the clear, so an off-loopback http URL is refused even with the flag set.
                problems.Add("Gateway:Viewer:PacsDicomWebBaseUrl must be https: the cleartext flag covers a loopback lab only.");
            }

            if (upstream.Query.Length > 0 || upstream.Fragment.Length > 0)
            {
                problems.Add("Gateway:Viewer:PacsDicomWebBaseUrl must not carry a query string or fragment: the proxy appends its own.");
            }
        }

        if (MaxResponseBytes is < 1024 or > 512 * 1024 * 1024)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Viewer:MaxResponseBytes must be between 1024 and 536870912 (found {MaxResponseBytes})."));
        }

        if (TimeoutSeconds is < 1 or > 300)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Viewer:TimeoutSeconds must be between 1 and 300 (found {TimeoutSeconds})."));
        }

        if (MaxResultsPerQuery is < 1 or > 500)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Viewer:MaxResultsPerQuery must be between 1 and 500 (found {MaxResultsPerQuery})."));
        }

        if (AllowedOrigins.Length > MaxAllowedOrigins)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Viewer:AllowedOrigins may name at most {MaxAllowedOrigins} origins (found {AllowedOrigins.Length})."));
        }

        foreach (string? origin in AllowedOrigins)
        {
            // A CORS origin is scheme + host + port and nothing else. Accepting a path here would make
            // the header wrong in a way the browser silently ignores, which reads as "the proxy is
            // broken" long after the configuration was written.
            if (!Uri.TryCreate(origin, UriKind.Absolute, out Uri? parsed)
                || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps)
                || parsed.AbsolutePath != "/"
                || parsed.Query.Length > 0
                || parsed.Fragment.Length > 0)
            {
                problems.Add(
                    $"Gateway:Viewer:AllowedOrigins entry '{origin}' is not an origin: use scheme://host[:port] with no path.");
            }
        }

        return problems;
    }

    /// <summary>True when <paramref name="presented"/> matches the configured token, compared in constant time.</summary>
    public bool IsTokenValid(string? presented)
    {
        if (string.IsNullOrEmpty(ApiToken) || string.IsNullOrEmpty(presented))
        {
            return false;
        }

        // Length-independent compare: a byte-by-byte early exit leaks the prefix length to a patient
        // caller, and a proxy to patient images is exactly where that matters.
        return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(presented),
            System.Text.Encoding.UTF8.GetBytes(ApiToken));
    }
}
