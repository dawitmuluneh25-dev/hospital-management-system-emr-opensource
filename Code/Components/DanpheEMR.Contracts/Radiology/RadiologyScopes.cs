namespace DanpheEMR.Contracts.Radiology
{
    /// <summary>
    /// Scopes carried in the integration service token (<c>scope</c> claim) and required by
    /// <c>ServiceIdentityAttribute</c>. They are separate from user RBAC policies: a machine
    /// token can never be granted a browser-facing policy.
    /// </summary>
    public static class RadiologyScopes
    {
        /// <summary>Register studies and write index rows.</summary>
        public const string IntegrationWrite = "radiology.integration.write";

        /// <summary>Read index, order and demographic snapshots.</summary>
        public const string IntegrationRead = "radiology.integration.read";

        /// <summary>Read gateway health/backlog summary.</summary>
        public const string IntegrationHealth = "radiology.integration.health";

        /// <summary>Every scope the Phase 1 gateway needs.</summary>
        public static readonly string[] GatewayDefault = { IntegrationWrite, IntegrationRead, IntegrationHealth };
    }

    /// <summary>Claims and configuration keys of the machine-only token. Never the user JWT.</summary>
    public static class ServiceIdentityClaims
    {
        /// <summary>Registered claim naming the calling service (DICOM AE / RIS identity).</summary>
        public const string Subject = "sub";

        /// <summary>Claim carrying the space-separated scope list.</summary>
        public const string Scope = "scope";

        /// <summary>Claim carrying the calling service's display name for audit rows.</summary>
        public const string ClientName = "client_name";
    }
}
