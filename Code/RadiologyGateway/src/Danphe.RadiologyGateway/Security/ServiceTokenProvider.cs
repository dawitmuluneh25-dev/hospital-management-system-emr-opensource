using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Danphe.RadiologyGateway.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Danphe.RadiologyGateway.Security;

/// <summary>
/// Mints and caches the machine token the gateway presents to the EMR.
/// </summary>
/// <remarks>
/// <para>
/// Mechanism: a pre-shared HS256 key (client-credentials without an authorization server). The
/// EMR validates signature, issuer, audience, lifetime and scope in <c>ServiceIdentityAttribute</c>.
/// A token endpoint was considered and rejected for phase 1: it would add a credential store and
/// a second failure mode for one caller, while the shared key already lives in deployment
/// configuration on both sides.
/// </para>
/// <para>
/// The token is cached until shortly before expiry so a heartbeat every 60 seconds does not
/// re-sign on every call, and never logged (plan §9.3).
/// </para>
/// </remarks>
public sealed class ServiceTokenProvider
{
    /// <summary>Refresh this long before expiry, so a slow request cannot carry an expired token.</summary>
    private static readonly TimeSpan RefreshSkew = TimeSpan.FromSeconds(30);

    private readonly GatewayOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly JwtSecurityTokenHandler _handler = new();
    private readonly object _sync = new();

    private string? _cachedToken;
    private DateTimeOffset _cachedExpiry = DateTimeOffset.MinValue;

    /// <summary>Creates the provider.</summary>
    /// <param name="options">Gateway configuration (token settings are read from it).</param>
    /// <param name="timeProvider">Clock; replaced in tests.</param>
    public ServiceTokenProvider(IOptions<GatewayOptions> options, TimeProvider timeProvider)
    {
        _options = options.Value;
        _timeProvider = timeProvider;
    }

    /// <summary>Number of tokens minted since start — a metric, and a sign the cache is working.</summary>
    public long TokensIssued { get; private set; }

    /// <summary>
    /// Returns a valid bearer token, minting one when the cache is empty or about to expire.
    /// </summary>
    /// <exception cref="InvalidOperationException">Token settings are missing or too weak.</exception>
    public string GetToken()
    {
        lock (_sync)
        {
            DateTimeOffset now = _timeProvider.GetUtcNow();

            if (_cachedToken is not null && now < _cachedExpiry - RefreshSkew)
            {
                return _cachedToken;
            }

            GatewayOptions.IntegrationTokenOptions tokenOptions = _options.IntegrationToken;

            if (string.IsNullOrWhiteSpace(tokenOptions.SigningKey) || tokenOptions.SigningKey.Length < 32)
            {
                throw new InvalidOperationException(
                    "Integration token signing key is missing or shorter than 32 characters; the gateway cannot authenticate.");
            }

            DateTimeOffset expiry = now.AddMinutes(tokenOptions.LifetimeMinutes);

            var credentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(tokenOptions.SigningKey)),
                SecurityAlgorithms.HmacSha256);

            var claims = new List<Claim>
            {
                // sub is the caller identity the EMR writes into the audit trail.
                new(JwtRegisteredClaimNames.Sub, _options.ServiceName),
                new("scope", string.Join(" ", tokenOptions.Scopes)),
                new("client_name", _options.ServiceName),
                new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
            };

            var token = new JwtSecurityToken(
                issuer: tokenOptions.Issuer,
                audience: tokenOptions.Audience,
                claims: claims,
                notBefore: now.UtcDateTime,
                expires: expiry.UtcDateTime,
                signingCredentials: credentials);

            _cachedToken = _handler.WriteToken(token);
            _cachedExpiry = expiry;
            TokensIssued++;

            return _cachedToken;
        }
    }

    /// <summary>Drops the cached token (called after a 401, so the next call re-mints).</summary>
    public void Invalidate()
    {
        lock (_sync)
        {
            _cachedToken = null;
            _cachedExpiry = DateTimeOffset.MinValue;
        }
    }
}
