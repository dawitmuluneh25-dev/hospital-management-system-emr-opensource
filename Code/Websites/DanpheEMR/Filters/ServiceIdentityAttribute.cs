using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net;
using System.Security.Claims;
using System.Text;
using DanpheEMR.CommonTypes;
using DanpheEMR.Contracts.Radiology;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Serilog;

namespace DanpheEMR.Filters
{
    /// <summary>
    /// Authenticates a machine caller (the Radiology Integration Gateway, a RIS) with a service
    /// token, instead of the user JWT and ASP.NET session.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Why this exists: <c>ExceptionMiddleware</c> throws <c>SessionExpiredException</c> whenever
    /// <c>Session.Get&lt;RbacUser&gt;("currentuser")</c> is null, and <c>CommonController</c> carries
    /// <c>[DanpheDataFilter]</c>, which parses a <c>currentUser</c> claim out of the user JWT. A PACS,
    /// RIS or gateway can satisfy neither, so machine endpoints need their own identity.
    /// </para>
    /// <para>
    /// The token is validated against <c>IntegrationTokenConfig</c> — a key, issuer and audience
    /// that are deliberately separate from <c>JwtTokenConfig</c>. Reusing the user key would make a
    /// stolen browser token forgeable as a service token and vice versa.
    /// </para>
    /// <para>
    /// This attribute is applied only to the new <c>Controllers/RadiologyIntegration</c>
    /// controllers. Adding it to <c>RadiologyController</c> or <c>DicomController</c> would change
    /// existing behaviour and is a separately approved hardening task.
    /// </para>
    /// <para>
    /// Failure mode is closed: if <c>IntegrationTokenConfig</c> is absent (it is not committed, by
    /// design) every call is refused with 503 rather than falling back to no authentication.
    /// </para>
    /// </remarks>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
    public class ServiceIdentityAttribute : ActionFilterAttribute
    {
        /// <summary>Key of the HTTP item carrying the authenticated service name downstream.</summary>
        public const string HttpContextItemKey = "RadiologyIntegration.ActorName";

        /// <summary>Configuration section holding the machine-token settings.</summary>
        public const string ConfigurationSection = "IntegrationTokenConfig";

        /// <summary>
        /// Scopes the caller must hold. Empty means "authenticated only"; each action declares the
        /// scope it actually needs.
        /// </summary>
        public string[] RequiredScopes { get; set; }

        /// <summary>Creates the attribute with no scope requirement.</summary>
        public ServiceIdentityAttribute()
        {
            RequiredScopes = new string[0];
        }

        /// <inheritdoc />
        public override void OnActionExecuting(ActionExecutingContext context)
        {
            base.OnActionExecuting(context);

            if (context.HttpContext == null)
            {
                return;
            }

            IConfiguration configuration = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>();

            string issuer = configuration[ConfigurationSection + ":Issuer"];
            string audience = configuration[ConfigurationSection + ":Audience"];
            string signingKey = configuration[ConfigurationSection + ":SigningKey"];

            if (string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(audience) || string.IsNullOrWhiteSpace(signingKey))
            {
                // Fail closed: an unconfigured deployment must not expose an unauthenticated endpoint.
                Log.Error("{Section} is not configured; refusing machine call to {Path}.",
                    ConfigurationSection, context.HttpContext.Request.Path.Value);
                context.Result = Failure(HttpStatusCode.ServiceUnavailable,
                    "Service identity is not configured on this server (" + ConfigurationSection + ").");
                return;
            }

            string remoteAddress = ResolveRemoteAddress(context);

            if (!IsRemoteAddressAllowed(configuration[ConfigurationSection + ":AllowedRemoteAddresses"], remoteAddress))
            {
                Log.Warning("Service identity refused for {RemoteAddress} on {Path}: address not in the allowlist.",
                    remoteAddress, context.HttpContext.Request.Path.Value);
                context.Result = Failure(HttpStatusCode.Forbidden, "Caller address is not allowed to use the integration API.");
                return;
            }

            string authorization = context.HttpContext.Request.Headers["Authorization"];
            if (string.IsNullOrWhiteSpace(authorization) ||
                !authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                context.Result = Failure(HttpStatusCode.Unauthorized, "A service bearer token is required.");
                return;
            }

            string token = authorization.Substring("Bearer ".Length).Trim();

            ClaimsPrincipal principal;
            try
            {
                TokenValidationParameters validation = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
                    ValidateIssuer = true,
                    ValidIssuer = issuer,
                    ValidateAudience = true,
                    ValidAudience = audience,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    RequireSignedTokens = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    // No name/role mapping: this token is not a user identity.
                    NameClaimType = ServiceIdentityClaims.Subject
                };

                JwtSecurityTokenHandler handler = new JwtSecurityTokenHandler();

                // JwtSecurityTokenHandler maps short JWT claim names onto WS-Federation URIs by
                // default ("sub" -> ClaimTypes.NameIdentifier). This token is not a user identity,
                // so the map is cleared and sub/scope are read by the names the RIG mints. Without
                // this every well-formed service token fails the sub check below.
                handler.InboundClaimTypeMap.Clear();

                SecurityToken validatedToken;
                principal = handler.ValidateToken(token, validation, out validatedToken);
            }
            catch (Exception ex)
            {
                // Never log the token itself.
                Log.Warning("Service token rejected on {Path}: {Reason}.",
                    context.HttpContext.Request.Path.Value, ex.GetType().Name);
                context.Result = Failure(HttpStatusCode.Unauthorized, "The service token is invalid or expired.");
                return;
            }

            string serviceName = principal.FindFirst(ServiceIdentityClaims.Subject)?.Value;
            if (string.IsNullOrWhiteSpace(serviceName))
            {
                context.Result = Failure(HttpStatusCode.Unauthorized, "The service token does not identify a caller (sub claim).");
                return;
            }

            if (RequiredScopes != null && RequiredScopes.Length > 0)
            {
                HashSet<string> granted = new HashSet<string>(
                    (principal.FindFirst(ServiceIdentityClaims.Scope)?.Value ?? string.Empty)
                        .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries),
                    StringComparer.OrdinalIgnoreCase);

                string missing = RequiredScopes.FirstOrDefault(scope => !granted.Contains(scope));
                if (missing != null)
                {
                    Log.Warning("Service {ServiceName} lacks scope {Scope} for {Path}.", serviceName, missing,
                        context.HttpContext.Request.Path.Value);
                    context.Result = Failure(HttpStatusCode.Forbidden, "The service token is missing the required scope '" + missing + "'.");
                    return;
                }
            }

            context.HttpContext.Items[HttpContextItemKey] = serviceName;
        }

        private static JsonResult Failure(HttpStatusCode statusCode, string message)
        {
            return new JsonResult(new DanpheHTTPResponse<object>
            {
                Status = "Failed",
                ErrorMessage = message,
                Results = null
            })
            {
                StatusCode = (int)statusCode
            };
        }

        private static string ResolveRemoteAddress(ActionExecutingContext context)
        {
            IPAddress address = context.HttpContext.Connection.RemoteIpAddress;

            if (address != null && address.IsIPv4MappedToIPv6)
            {
                address = address.MapToIPv4();
            }

            return address == null ? string.Empty : address.ToString();
        }

        /// <summary>
        /// Applies the optional IP allowlist (<c>a.b.c.d</c> entries or <c>a.b.c.d/n</c> CIDR
        /// blocks, comma separated). An empty configuration means "no address restriction", which
        /// is only acceptable on a loopback-bound or VLAN-restricted listener; that assumption is
        /// recorded in the phase note rather than enforced here.
        /// </summary>
        private static bool IsRemoteAddressAllowed(string allowList, string remoteAddress)
        {
            if (string.IsNullOrWhiteSpace(allowList))
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(remoteAddress) || !IPAddress.TryParse(remoteAddress, out IPAddress remote))
            {
                return false;
            }

            foreach (string entry in allowList.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string candidate = entry.Trim();
                if (candidate.Length == 0)
                {
                    continue;
                }

                int slash = candidate.IndexOf('/');
                if (slash > 0)
                {
                    if (MatchesCidr(remote, candidate.Substring(0, slash), candidate.Substring(slash + 1)))
                    {
                        return true;
                    }

                    continue;
                }

                if (IPAddress.TryParse(candidate, out IPAddress exact) && exact.Equals(remote))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool MatchesCidr(IPAddress remote, string network, string prefixLength)
        {
            if (!IPAddress.TryParse(network, out IPAddress networkAddress) ||
                !int.TryParse(prefixLength, out int bits) ||
                bits < 0 || bits > 32)
            {
                return false;
            }

            byte[] remoteBytes = remote.MapToIPv4().GetAddressBytes();
            byte[] networkBytes = networkAddress.MapToIPv4().GetAddressBytes();

            if (remoteBytes.Length != 4 || networkBytes.Length != 4)
            {
                return false;
            }

            uint remoteValue = ToUInt32(remoteBytes);
            uint networkValue = ToUInt32(networkBytes);
            uint mask = bits == 0 ? 0u : uint.MaxValue << (32 - bits);

            return (remoteValue & mask) == (networkValue & mask);
        }

        private static uint ToUInt32(byte[] bytes)
        {
            return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
        }
    }
}
