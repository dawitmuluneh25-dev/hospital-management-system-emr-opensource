namespace Danphe.RadiologyGateway.Configuration;

/// <summary>
/// Inbound DICOM listener settings (<c>Gateway:Dicom</c>). Disabled by default: opening a DICOM port
/// is an operational decision, and a shipped default that listens would be a port nobody approved.
/// </summary>
/// <remarks>
/// AE titles and caller addresses are configuration, not code, because they belong to equipment we
/// do not own. Placeholder values must look obviously fake so a lab config can never be mistaken for
/// the ones a firewall rule or a certificate was requested against.
/// </remarks>
public sealed class DicomScpOptions
{
    /// <summary>Enables the C-STORE SCP. Default false.</summary>
    public bool Enabled { get; set; }

    /// <summary>AE title the gateway answers to. Max 16 characters (DICOM PS3.5 AE limits).</summary>
    public string AeTitle { get; set; } = "DANPHE_RIG";

    /// <summary>TCP port for DIMSE. The plan reserves 11112.</summary>
    public int Port { get; set; } = 11112;

    /// <summary>Directed staging directory for received instances. Pixels never enter SQL Server.</summary>
    public string StorageDirectory { get; set; } = "dicom-inbox";

    /// <summary>
    /// Calling AE titles allowed to store. Empty means "accept any", which is only acceptable in a
    /// lab; production must list the modalities (plan §9.2).
    /// </summary>
    public string[] AllowedCallingAeTitles { get; set; } = Array.Empty<string>();

    /// <summary>How often the retry loop attempts pending registrations.</summary>
    public int RegistrationPollSeconds { get; set; } = 15;

    /// <summary>
    /// Issuer asserted for the modality-supplied PatientID (the hospital code). Empty means unknown:
    /// the study then goes to the unmatched queue instead of being linked to a guessed patient.
    /// </summary>
    public string PatientIdIssuer { get; set; } = string.Empty;

    /// <summary>Returns human-readable problems; empty means the listener can be started.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();

        if (!Enabled)
        {
            return problems;
        }

        if (string.IsNullOrWhiteSpace(AeTitle) || AeTitle.Length > 16)
        {
            problems.Add("Gateway:Dicom:AeTitle is required and must be at most 16 characters.");
        }

        if (Port is < 1 or > 65535)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Dicom:Port must be between 1 and 65535 (found {Port})."));
        }

        if (string.IsNullOrWhiteSpace(StorageDirectory))
        {
            problems.Add("Gateway:Dicom:StorageDirectory is required when the listener is enabled.");
        }

        if (RegistrationPollSeconds is < 5 or > 3600)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Dicom:RegistrationPollSeconds must be between 5 and 3600 (found {RegistrationPollSeconds})."));
        }

        return problems;
    }

    /// <summary>True when <paramref name="callingAe"/> may store, honouring an empty allowlist.</summary>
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
}
