namespace Danphe.RadiologyGateway.Configuration;

/// <summary>
/// Outbound archive settings (<c>Gateway:Pacs</c>): where staged instances are forwarded, and how
/// hard the gateway tries before it gives up and dead-letters one.
/// </summary>
/// <remarks>
/// <para>
/// Disabled by default and deliberately strict about placeholders. A gateway that forwards to
/// <c>PACS_PLACEHOLDER</c> looks healthy while archiving nothing, which is the worst of both worlds:
/// the modality was told Success, and no radiologist can open the study. <see cref="Validate"/>
/// therefore refuses to start on an obvious placeholder rather than trusting the operator to notice.
/// </para>
/// <para>
/// Only DIMSE C-STORE is implemented. DICOMweb forwarding (STOW-RS) waits on decision D2: building it
/// against an archive that may not offer it would be implementing a guess.
/// </para>
/// </remarks>
public sealed class DicomForwardOptions
{
    /// <summary>Value that must never reach production; used to detect an unfilled template.</summary>
    public const string PlaceholderCalledAe = "PACS_PLACEHOLDER";

    /// <summary>Enables forwarding to the archive. Default false.</summary>
    public bool Enabled { get; set; }

    /// <summary>Archive host name or IP. Configuration, because it belongs to equipment we do not own.</summary>
    public string Host { get; set; } = string.Empty;

    /// <summary>Archive DIMSE port.</summary>
    public int Port { get; set; } = 11112;

    /// <summary>AE title this gateway presents to the archive. Max 16 characters.</summary>
    public string CallingAeTitle { get; set; } = "DANPHE_RIG";

    /// <summary>AE title of the archive. Max 16 characters.</summary>
    public string CalledAeTitle { get; set; } = PlaceholderCalledAe;

    /// <summary>Requires DICOM TLS on the outbound association.</summary>
    public bool UseTls { get; set; }

    /// <summary>How often the outbound queue is drained, in seconds.</summary>
    public int PollSeconds { get; set; } = 15;

    /// <summary>Attempts before an instance is dead-lettered instead of retried forever.</summary>
    public int MaxAttempts { get; set; } = 10;

    /// <summary>First retry delay; doubled per attempt up to <see cref="MaxRetrySeconds"/>.</summary>
    public int BaseRetrySeconds { get; set; } = 30;

    /// <summary>Ceiling for the exponential backoff.</summary>
    public int MaxRetrySeconds { get; set; } = 3600;

    /// <summary>Per-association timeout, in milliseconds.</summary>
    public int AssociationTimeoutMs { get; set; } = 60000;

    /// <summary>Returns human-readable problems; empty means forwarding may start.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();

        if (!Enabled)
        {
            return problems;
        }

        if (string.IsNullOrWhiteSpace(Host))
        {
            problems.Add("Gateway:Pacs:Host is required when forwarding is enabled.");
        }
        else if (Host.Contains('<') || Host.Contains('>'))
        {
            problems.Add("Gateway:Pacs:Host still contains a template marker; fill in the archive address.");
        }

        if (Port is < 1 or > 65535)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Pacs:Port must be between 1 and 65535 (found {Port})."));
        }

        if (string.IsNullOrWhiteSpace(CallingAeTitle) || CallingAeTitle.Length > 16)
        {
            problems.Add("Gateway:Pacs:CallingAeTitle is required and must be at most 16 characters.");
        }

        if (string.IsNullOrWhiteSpace(CalledAeTitle) || CalledAeTitle.Length > 16)
        {
            problems.Add("Gateway:Pacs:CalledAeTitle is required and must be at most 16 characters.");
        }
        else if (IsPlaceholder(CalledAeTitle))
        {
            problems.Add(
                "Gateway:Pacs:CalledAeTitle is still the shipped placeholder (" + PlaceholderCalledAe +
                "). Studies would be acknowledged locally and archived nowhere.");
        }

        if (PollSeconds is < 5 or > 3600)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Pacs:PollSeconds must be between 5 and 3600 (found {PollSeconds})."));
        }

        if (MaxAttempts is < 1 or > 1000)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Pacs:MaxAttempts must be between 1 and 1000 (found {MaxAttempts})."));
        }

        if (BaseRetrySeconds is < 5 or > 3600)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Pacs:BaseRetrySeconds must be between 5 and 3600 (found {BaseRetrySeconds})."));
        }

        if (MaxRetrySeconds < BaseRetrySeconds)
        {
            problems.Add("Gateway:Pacs:MaxRetrySeconds must be at least Gateway:Pacs:BaseRetrySeconds.");
        }

        if (AssociationTimeoutMs is < 1000 or > 600000)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Pacs:AssociationTimeoutMs must be between 1000 and 600000 (found {AssociationTimeoutMs})."));
        }

        return problems;
    }

    /// <summary>
    /// Retry delay for the given attempt count (1 = first failure), exponential and capped.
    /// </summary>
    public TimeSpan RetryDelay(int attempt)
    {
        int exponent = Math.Clamp(attempt - 1, 0, 16);
        long seconds = (long)BaseRetrySeconds * (1L << Math.Min(exponent, 16));
        return TimeSpan.FromSeconds(Math.Min(seconds, MaxRetrySeconds));
    }

    private static bool IsPlaceholder(string value)
        => value.Contains("PLACEHOLDER", StringComparison.OrdinalIgnoreCase)
           || value.Contains("CHANGEME", StringComparison.OrdinalIgnoreCase)
           || value.Contains("TODO", StringComparison.OrdinalIgnoreCase);
}
