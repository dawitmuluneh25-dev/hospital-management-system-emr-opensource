namespace Danphe.RadiologyGateway.Configuration;

/// <summary>
/// Modality worklist C-FIND SCP settings (<c>Gateway:Mwl</c>). Disabled by default, like every other
/// listener: opening a DICOM port is an operational decision, and a worklist port hands out a list of
/// patients who have not been imaged yet.
/// </summary>
/// <remarks>
/// <para>
/// A separate port from <c>Gateway:Dicom</c> on purpose. One AE title and one port would be tidier for
/// a firewall, but it would also mean a site cannot grant a modality the right to query its worklist
/// without also letting it store images, and vice versa. Two listeners, two allowlists, two rules.
/// </para>
/// <para>
/// The window and the result cap are configuration rather than constants because they are scheduling
/// policy: a site that books a week ahead and a site that books a day ahead cannot share a default.
/// </para>
/// </remarks>
public sealed class MwlOptions
{
    /// <summary>Enables the worklist listener. Default false.</summary>
    public bool Enabled { get; set; }

    /// <summary>AE title the gateway answers to. Max 16 characters (DICOM PS3.5).</summary>
    public string AeTitle { get; set; } = "DANPHE_MWL";

    /// <summary>
    /// TCP port for the worklist listener. 4242 is a conventional MWL port; it must differ from
    /// <c>Gateway:Dicom:Port</c> when both listeners are enabled.
    /// </summary>
    public int Port { get; set; } = 4242;

    /// <summary>
    /// Calling AE titles allowed to query. Empty means "accept any", which is only acceptable in a
    /// lab: a worklist names patients and their appointments.
    /// </summary>
    public string[] AllowedCallingAeTitles { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Scheduled station AE title told to the modality. Empty means the caller's own AE title, which is
    /// what a single-room scanner expects and what makes the response match its own station filter.
    /// </summary>
    public string ScheduledStationAeTitle { get; set; } = string.Empty;

    /// <summary>Scheduled station name, a human label for the room. Purely informational to the modality.</summary>
    public string ScheduledStationName { get; set; } = "DANPHE";

    /// <summary>Days before today included when a query carries no scheduled date.</summary>
    public int LookBackDays { get; set; } = 0;

    /// <summary>Days after today included when a query carries no scheduled date.</summary>
    public int LookAheadDays { get; set; } = 7;

    /// <summary>Maximum items returned per C-FIND (1..500). Also the EMR's page size.</summary>
    public int MaxResults { get; set; } = 200;

    /// <summary>
    /// Per-site modality overrides keyed on the EMR imaging-type name, for master data the default rule
    /// reads wrongly. An empty map means the shared rule in <c>RadiologyModalityMap</c> is used as-is.
    /// </summary>
    public Dictionary<string, string> ModalityOverrides { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Returns human-readable problems; empty means the listener can be started.</summary>
    /// <param name="dicomPort">Port of the C-STORE listener, to catch a bind conflict before it happens.</param>
    /// <param name="dicomEnabled">Whether the C-STORE listener is also running.</param>
    public IReadOnlyList<string> Validate(int? dicomPort = null, bool dicomEnabled = false)
    {
        var problems = new List<string>();

        if (!Enabled)
        {
            return problems;
        }

        if (string.IsNullOrWhiteSpace(AeTitle) || AeTitle.Length > 16)
        {
            problems.Add("Gateway:Mwl:AeTitle is required and must be at most 16 characters.");
        }

        if (Port is < 1 or > 65535)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Mwl:Port must be between 1 and 65535 (found {Port})."));
        }

        if (dicomEnabled && dicomPort.HasValue && dicomPort.Value == Port)
        {
            // Two fo-dicom servers cannot share a port; catching it here turns a mid-startup bind
            // failure into a configuration message an operator can act on.
            problems.Add(FormattableString.Invariant(
                $"Gateway:Mwl:Port ({Port}) must differ from Gateway:Dicom:Port: both listeners cannot bind one port."));
        }

        if (LookBackDays is < 0 or > 31)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Mwl:LookBackDays must be between 0 and 31 (found {LookBackDays})."));
        }

        if (LookAheadDays is < 0 or > 31)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Mwl:LookAheadDays must be between 0 and 31 (found {LookAheadDays})."));
        }

        if (MaxResults is < 1 or > 500)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Mwl:MaxResults must be between 1 and 500 (found {MaxResults})."));
        }

        if (!string.IsNullOrWhiteSpace(ScheduledStationAeTitle) && ScheduledStationAeTitle.Length > 16)
        {
            problems.Add("Gateway:Mwl:ScheduledStationAeTitle must be at most 16 characters when set.");
        }

        foreach (KeyValuePair<string, string> pair in ModalityOverrides)
        {
            if (string.IsNullOrWhiteSpace(pair.Key))
            {
                problems.Add("Gateway:Mwl:ModalityOverrides contains an entry with no imaging-type name.");
                continue;
            }

            if (!IsModalityCode(pair.Value))
            {
                // A typo here silently removes a room from the worklist, so it is a startup problem.
                problems.Add(FormattableString.Invariant(
                    $"Gateway:Mwl:ModalityOverrides['{pair.Key}']='{pair.Value}' is not a DICOM modality code (two characters, letters or digits)."));
            }
        }

        return problems;
    }

    /// <summary>True when <paramref name="callingAe"/> may query, honouring an empty allowlist.</summary>
    public bool IsCallerAllowed(string? callingAe)
    {
        if (AllowedCallingAeTitles.Length == 0)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(callingAe))
        {
            return false;
        }

        return AllowedCallingAeTitles.Any(allowed =>
            string.Equals(allowed?.Trim(), callingAe.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Resolves the modality for an EMR imaging type, honouring a site override.</summary>
    /// <param name="imagingTypeName">Raw type name from the EMR.</param>
    /// <param name="derivedModality">Modality the EMR derived with the shared rule.</param>
    public string ResolveModality(string? imagingTypeName, string? derivedModality)
    {
        if (!string.IsNullOrWhiteSpace(imagingTypeName)
            && ModalityOverrides.TryGetValue(imagingTypeName.Trim(), out string? mapped)
            && !string.IsNullOrWhiteSpace(mapped))
        {
            return mapped.Trim().ToUpperInvariant();
        }

        return string.IsNullOrWhiteSpace(derivedModality) ? string.Empty : derivedModality.Trim().ToUpperInvariant();
    }

    private static bool IsModalityCode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        string trimmed = value.Trim();
        if (trimmed.Length != 2)
        {
            return false;
        }

        return char.IsLetterOrDigit(trimmed[0]) && char.IsLetterOrDigit(trimmed[1]);
    }
}
