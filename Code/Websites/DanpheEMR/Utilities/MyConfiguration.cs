using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

//try to move this to some other namespace later on.-- sud: 8June'18
namespace DanpheEMR.Core.Configuration
{
    public class MyConfiguration
    {
        public string Connectionstring { get; set; }
        public string ConnectionStringAdmin { get; set; }
        public string ConnectionStringPACSServer { get; set; }
        public int CacheExpirationMinutes { get; set; }
        public string FileStorageRelativeLocation { get; set; }
        public bool highlightAbnormalLabResult { get; set; }
        public bool RealTimeRemoteSyncEnabled { get; set; }
        public string ApplicationVersionNum { get; set; }
        public bool IsAuditEnable { get; set; }
        public string LISDataBaseUrl { get; set; }
        public GoogleDriveConfiguration GoogleDriveFileUpload { get; set; }
        public JWTTokenConfiguration JwtTokenConfig { get; set; }
        public bool RealTimeSSFClaimBooking { get; set; }
        public DemoEnvironment DemoEnvironment { get; set; }
        public bool EnableFewaPay { get; set; }
        public bool EnableDirectFonePay { get; set; }

        /// <summary>
        /// Machine-to-machine token settings for system interfaces (currently the radiology
        /// integration gateway). Deliberately separate from <see cref="JwtTokenConfig"/>: the user
        /// JWT key must never sign a service token. Absent in the committed appsettings.json, which
        /// is why <c>ServiceIdentityAttribute</c> fails closed when this section is missing.
        /// </summary>
        public IntegrationTokenConfiguration IntegrationTokenConfig { get; set; }
    }

    /// <summary>
    /// Settings for the integration service token (<c>IntegrationTokenConfig</c> in
    /// appsettings.json). Keys live in deployment configuration or a secret store, never in the
    /// repository.
    /// </summary>
    public class IntegrationTokenConfiguration
    {
        /// <summary>Token issuer; must differ from <c>JwtTokenConfig.JwtIssuer</c>.</summary>
        public string Issuer { get; set; }

        /// <summary>Token audience; must differ from <c>JwtTokenConfig.JwtAudience</c>.</summary>
        public string Audience { get; set; }

        /// <summary>HS256 signing key shared with the gateway; at least 32 characters.</summary>
        public string SigningKey { get; set; }

        /// <summary>Token lifetime in minutes (5 by default).</summary>
        public int LifetimeMinutes { get; set; }

        /// <summary>Optional IP allowlist (comma-separated addresses or CIDR blocks).</summary>
        public string AllowedRemoteAddresses { get; set; }
    }
    public class DemoEnvironment
    {
        public bool IsDemoEnvironment { get; set; }
    }
    public class GoogleDriveConfiguration
    {
        public string ServiceAccountKey { get; set; }
        public string LoggerFilePath { get; set; }
        public string UploadFileBasePath { get; set; }
        public string FileUrlCommon { get; set; }
    }

    public class JWTTokenConfiguration
    {
        public string JwtKey { get; set; }
        public string JwtIssuer { get; set; }
        public string JwtAudience { get; set; }
        public string JwtValidMinutes { get; set; }
    }
}
