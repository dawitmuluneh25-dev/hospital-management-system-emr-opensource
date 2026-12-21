using DanpheEMR.Contracts.Radiology;

namespace Danphe.RadiologyGateway.Configuration;

/// <summary>
/// Strongly typed configuration for the gateway (<c>Gateway</c> section of appsettings.json).
/// </summary>
/// <remarks>
/// Secrets rule (plan §9.3): the signing key belongs in deployment configuration or a secret
/// store, never in the repository. <see cref="Validate"/> exists so a misconfigured service fails
/// visibly on <c>/health</c> instead of quietly accepting traffic it cannot authenticate.
/// </remarks>
public sealed class GatewayOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Gateway";

    /// <summary>Identity presented to the EMR in the <c>sub</c> claim, and used in logs.</summary>
    public string ServiceName { get; set; } = "radiology-gateway";

    /// <summary>Service-token settings — must match the EMR's <c>IntegrationTokenConfig</c>.</summary>
    public IntegrationTokenOptions IntegrationToken { get; set; } = new();

    /// <summary>EMR endpoint settings.</summary>
    public EmrOptions Emr { get; set; } = new();

    /// <summary>Admin listener (health/metrics) settings.</summary>
    public AdminOptions Admin { get; set; } = new();

    /// <summary>Inbound DICOM listener (C-STORE SCP). Disabled by default.</summary>
    public DicomScpOptions Dicom { get; set; } = new();

    /// <summary>Outbound archive forwarding (C-STORE SCU). Disabled by default.</summary>
    public DicomForwardOptions Pacs { get; set; } = new();

    /// <summary>Index-versus-archive reconciliation. Disabled by default.</summary>
    public ReconciliationOptions Reconciliation { get; set; } = new();

    /// <summary>Inbound DICOMweb receiver (STOW-RS). Disabled by default.</summary>
    public DicomWebOptions DicomWeb { get; set; } = new();

    /// <summary>Inbound HL7 v2 listener (MLLP). Disabled by default.</summary>
    public Hl7Options Hl7 { get; set; } = new();

    /// <summary>Outbound HL7 v2 result delivery (MLLP). Disabled by default.</summary>
    public Hl7OutboundOptions Hl7Outbound { get; set; } = new();

    /// <summary>Modality worklist C-FIND SCP. Disabled by default.</summary>
    public MwlOptions Mwl { get; set; } = new();

    /// <summary>Read-only DICOMweb proxy for the new study route (Phase 3). Disabled by default.</summary>
    public ViewerOptions Viewer { get; set; } = new();

    /// <summary>
    /// Returns human-readable configuration problems. An empty list means the gateway can start
    /// and authenticate; anything else is reported on <c>/health</c> and logged at startup.
    /// </summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();

        if (string.IsNullOrWhiteSpace(ServiceName))
        {
            problems.Add("Gateway:ServiceName is required.");
        }

        if (string.IsNullOrWhiteSpace(IntegrationToken.Issuer))
        {
            problems.Add("Gateway:IntegrationToken:Issuer is required.");
        }

        if (string.IsNullOrWhiteSpace(IntegrationToken.Audience))
        {
            problems.Add("Gateway:IntegrationToken:Audience is required.");
        }

        if (string.IsNullOrWhiteSpace(IntegrationToken.SigningKey))
        {
            problems.Add("Gateway:IntegrationToken:SigningKey is required and must be shared with the EMR.");
        }
        else if (IntegrationToken.SigningKey.Length < 32)
        {
            // HS256 with a short key is a real weakness, not a style preference.
            problems.Add(FormattableString.Invariant(
                $"Gateway:IntegrationToken:SigningKey must be at least 32 characters (found {IntegrationToken.SigningKey.Length})."));
        }

        if (IntegrationToken.LifetimeMinutes < 1 || IntegrationToken.LifetimeMinutes > 60)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:IntegrationToken:LifetimeMinutes must be between 1 and 60 (found {IntegrationToken.LifetimeMinutes})."));
        }

        if (IntegrationToken.Scopes.Length == 0)
        {
            problems.Add("Gateway:IntegrationToken:Scopes must contain at least one scope.");
        }

        if (string.IsNullOrWhiteSpace(Emr.BaseUrl))
        {
            problems.Add("Gateway:Emr:BaseUrl is required.");
        }
        else if (!Uri.TryCreate(Emr.BaseUrl, UriKind.Absolute, out Uri? baseUri))
        {
            problems.Add("Gateway:Emr:BaseUrl must be an absolute URL.");
        }
        else if (baseUri.Scheme != Uri.UriSchemeHttps && !Emr.AllowInsecureHttp)
        {
            // Credentials never travel over plain HTTP unless a lab deployment explicitly opts in.
            problems.Add("Gateway:Emr:BaseUrl must use https (set Gateway:Emr:AllowInsecureHttp=true only for a local lab).");
        }

        if (Emr.HeartbeatSeconds < 10 || Emr.HeartbeatSeconds > 3600)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Emr:HeartbeatSeconds must be between 10 and 3600 (found {Emr.HeartbeatSeconds})."));
        }

        if (Emr.RequestTimeoutSeconds < 5 || Emr.RequestTimeoutSeconds > 300)
        {
            problems.Add(FormattableString.Invariant(
                $"Gateway:Emr:RequestTimeoutSeconds must be between 5 and 300 (found {Emr.RequestTimeoutSeconds})."));
        }

        // Only validated when the listener is enabled: a disabled listener cannot be misconfigured.
        problems.AddRange(Dicom.Validate());

        // Likewise for forwarding: a disabled archive destination cannot be wrong.
        problems.AddRange(Pacs.Validate());

        // Reconciliation without a configured archive would query nothing and report a clean bill of
        // health for an archive it never reached.
        problems.AddRange(Reconciliation.Validate());

        // An enabled STOW-RS receiver without a token would accept patient images from anyone who can
        // reach the port, so the token is a startup problem rather than a request-time nuisance.
        problems.AddRange(DicomWeb.Validate());

        // MLLP has no credential at all: the bind address and the sender allowlist are the whole
        // access-control story, so an off-host bind without TLS is refused rather than warned about.
        problems.AddRange(Hl7.Validate());

        // The sending half has its own rules: a cleartext peer off the loopback is refused, because a
        // result message carries the patient's name, date of birth and report text.
        problems.AddRange(Hl7Outbound.Validate());

        // The worklist listener needs the C-STORE port only to avoid a bind conflict: two fo-dicom
        // servers on one port is a startup failure that reads like a network fault.
        problems.AddRange(Mwl.Validate(Dicom.Port, Dicom.Enabled));

        // The viewer proxy is a read path to patient images: a token is mandatory and a cleartext
        // archive off the loopback is a startup problem, not a runtime surprise.
        problems.AddRange(Viewer.Validate());

        if (Reconciliation.Enabled && !Pacs.Enabled)
        {
            problems.Add("Gateway:Reconciliation requires Gateway:Pacs to be enabled: it queries the archive through the same endpoint.");
        }

        return problems;
    }

    /// <summary>Token settings shared with the EMR's <c>IntegrationTokenConfig</c>.</summary>
    public sealed class IntegrationTokenOptions
    {
        /// <summary>Issuer; must differ from the user JWT issuer.</summary>
        public string Issuer { get; set; } = "danphe-radiology-gateway";

        /// <summary>Audience; must differ from the user JWT audience.</summary>
        public string Audience { get; set; } = "danphe-emr-integration";

        /// <summary>HS256 key, at least 32 characters. Supplied by deployment, never committed.</summary>
        public string SigningKey { get; set; } = string.Empty;

        /// <summary>Requested token lifetime; short by design (default 5 minutes).</summary>
        public int LifetimeMinutes { get; set; } = 5;

        /// <summary>Scopes requested for the token.</summary>
        public string[] Scopes { get; set; } =
        {
            RadiologyScopes.IntegrationWrite,
            RadiologyScopes.IntegrationRead,
            RadiologyScopes.IntegrationHealth
        };
    }

    /// <summary>Where the EMR lives, and how hard the heartbeat pushes it.</summary>
    public sealed class EmrOptions
    {
        /// <summary>Base URL of the EMR web application, for example <c>https://emr.local/</c>.</summary>
        public string BaseUrl { get; set; } = string.Empty;

        /// <summary>Heartbeat period (health probe) in seconds.</summary>
        public int HeartbeatSeconds { get; set; } = 60;

        /// <summary>Per-request timeout in seconds.</summary>
        public int RequestTimeoutSeconds { get; set; } = 30;

        /// <summary>Permits <c>http</c> base URLs. Only for an isolated lab; never in production.</summary>
        public bool AllowInsecureHttp { get; set; }

        /// <summary>JSON path of the integration health endpoint.</summary>
        public string HealthPath { get; set; } = "api/Integration/Radiology/health";

        /// <summary>JSON path of the study registration endpoint.</summary>
        public string StudyRegistrationPath { get; set; } = "api/Integration/Radiology/studies";

        /// <summary>Relative path of the ADT recording endpoint (Phase 4).</summary>
        public string AdtPath { get; set; } = "api/Integration/Radiology/adt";

        /// <summary>Relative path of the outbox endpoints (Phase 4, result delivery).</summary>
        public string OutboxPath { get; set; } = "api/Integration/Radiology/outbox";
        /// <summary>Where an inbound ORU^R01 is recorded. Separate from the outbox: the two directions fail apart.</summary>
        public string ReportPath { get; set; } = "api/Integration/Radiology/reports";
        /// <summary>Where a refused message is parked. Separate from intake: parking must work even when intake refuses.</summary>
        public string DeadLetterPath { get; set; } = "api/Integration/Radiology/deadletter";

        /// <summary>Where a modality worklist query is answered (Phase 5).</summary>
        public string WorklistPath { get; set; } = "api/Integration/Radiology/worklist";
    }

    /// <summary>Listener for <c>/health</c> and <c>/metrics</c>; ops-only, never public.</summary>
    public sealed class AdminOptions
    {
        /// <summary>Bind URL. Default is loopback so the surface is not exposed by accident.</summary>
        public string Url { get; set; } = "http://127.0.0.1:8081";
    }
}
