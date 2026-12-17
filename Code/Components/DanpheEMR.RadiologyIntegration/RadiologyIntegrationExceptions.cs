using System;

namespace DanpheEMR.RadiologyIntegration
{
    /// <summary>
    /// Thrown when a new integration path is called while its flag (or the master flag) is off.
    /// </summary>
    /// <remarks>
    /// This is the mechanism behind rule 2 of the interoperability guide: flags default to off, so
    /// a release is rolled back by configuration. The caller turns it into a <c>503</c>-style
    /// envelope; nothing is written and no existing behaviour is touched.
    /// </remarks>
    public class RadiologyIntegrationDisabledException : Exception
    {
        /// <summary>Creates the exception for the flag that blocked the call.</summary>
        /// <param name="flagKey">Parameter name from <c>CORE_CFG_Parameters</c>.</param>
        public RadiologyIntegrationDisabledException(string flagKey)
            : base("Radiology integration is disabled by configuration flag '" + flagKey + "'.")
        {
            FlagKey = flagKey;
        }

        /// <summary>The flag that is off.</summary>
        public string FlagKey { get; private set; }
    }

    /// <summary>
    /// Thrown when a machine caller sends a payload that cannot be indexed (invalid UID, missing
    /// patient identity on a link request, missing reason on a manual link).
    /// </summary>
    /// <remarks>
    /// Deliberately distinct from an unexpected failure: the gateway treats it as a permanent
    /// rejection and does not retry it, whereas a transport or database failure is retried.
    /// </remarks>
    public class RadiologyIntegrationValidationException : Exception
    {
        /// <summary>Creates the exception with a caller-safe message.</summary>
        /// <param name="message">Message returned to the caller; must contain no PHI.</param>
        public RadiologyIntegrationValidationException(string message) : base(message)
        {
        }
    }
}
