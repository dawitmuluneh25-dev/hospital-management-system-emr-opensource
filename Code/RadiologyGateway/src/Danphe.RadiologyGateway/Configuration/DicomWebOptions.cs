namespace Danphe.RadiologyGateway.Configuration;

/// <summary>
/// Inbound DICOMweb receiver settings (<c>Gateway:DicomWeb</c>): the STOW-RS endpoint a sender pushes
/// studies to when it has no DIMSE path. Disabled by default, like every other listener.
/// </summary>
/// <remarks>
/// Decision D2 named dcm4chee with DICOMweb *and* DIMSE, so the outbound side may use either. The
/// inbound side was DIMSE-only until this point, which meant a DICOMweb-only sender could not onboard
/// at all. Two controls are deliberately stricter than a lab would like:
/// <list type="bullet">
/// <item>an API token is mandatory — an endpoint that accepts patient images without authentication
/// is a data-ingest hole, not a convenience;</item>
/// <item>cleartext is refused unless <see cref="AllowCleartext"/> is explicitly set, and the flag is
/// surfaced on <c>/health</c> so it cannot be left on unnoticed.</item>
/// </list>
/// </remarks>
public sealed class DicomWebOptions
{
    /// <summary>Path base the store endpoint is mounted under.</summary>
    public const string DefaultPrefix = "/dicomweb";

    /// <summary>Shortest acceptable API token. A short shared secret is a weakness, not a style issue.</summary>
    public const int MinimumTokenLength = 32;

    /// <summary>Lower bound for <see cref="MaxRequestBytes"/> (1 MiB).</summary>
    public const int MinimumRequestBytes = 1024 * 1024;

    /// <summary>Upper bound for <see cref="MaxRequestBytes"/> (512 MiB).</summary>
    public const int MaximumRequestBytes = 512 * 1024 * 1024;

    /// <summary>Whether the receiver is mounted at all.</summary>
    public bool Enabled { get; set; }

    /// <summary>Path base, for example <c>/dicomweb</c>. Must start with a slash and not end with one.</summary>
    public string Prefix { get; set; } = DefaultPrefix;

    /// <summary>Shared bearer token a sender must present. Required whenever the receiver is enabled.</summary>
    public string ApiToken { get; set; } = string.Empty;

    /// <summary>Permits plain HTTP. Only for an isolated lab; never in production.</summary>
    public bool AllowCleartext { get; set; }

    /// <summary>Largest accepted request body, in bytes.</summary>
    public int MaxRequestBytes { get; set; } = 50 * 1024 * 1024;

    /// <summary>Largest number of instances accepted in one request.</summary>
    public int MaxInstancesPerRequest { get; set; } = 100;

    /// <summary>Path the store endpoint answers on, derived from <see cref="Prefix"/>.</summary>
    public string StudiesPath => Prefix.TrimEnd('/') + "/studies";

    /// <summary>Returns configuration problems; only meaningful when <see cref="Enabled"/> is true.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();

        if (!Enabled)
        {
            // A disabled receiver cannot be misconfigured. Reporting an unset token here would make a
            // shipped, flags-off deployment look broken.
            return problems;
        }

        if (!Prefix.StartsWith('/') || Prefix.Length < 2 || Prefix.EndsWith('/'))
        {
            problems.Add("Gateway:DicomWeb:Prefix must start with '/' and must not end with one (for example /dicomweb).");
        }

        if (string.IsNullOrWhiteSpace(ApiToken))
        {
            problems.Add("Gateway:DicomWeb:ApiToken is required: an unauthenticated endpoint that accepts patient images is not acceptable.");
        }
        else if (ApiToken.Length < MinimumTokenLength)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:DicomWeb:ApiToken must be at least {MinimumTokenLength} characters (found {ApiToken.Length})."));
        }

        if (MaxRequestBytes < MinimumRequestBytes || MaxRequestBytes > MaximumRequestBytes)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:DicomWeb:MaxRequestBytes must be between {MinimumRequestBytes} and {MaximumRequestBytes} (found {MaxRequestBytes})."));
        }

        if (MaxInstancesPerRequest < 1 || MaxInstancesPerRequest > 1000)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:DicomWeb:MaxInstancesPerRequest must be between 1 and 1000 (found {MaxInstancesPerRequest})."));
        }

        return problems;
    }
}
