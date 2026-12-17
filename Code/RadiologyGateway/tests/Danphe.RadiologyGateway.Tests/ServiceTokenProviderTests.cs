using System.IdentityModel.Tokens.Jwt;
using DanpheEMR.Contracts.Radiology;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Security;
using Microsoft.Extensions.Options;
using Xunit;

namespace Danphe.RadiologyGateway.Tests;

public class ServiceTokenProviderTests
{
    private const string Key = "0123456789abcdef0123456789abcdef-integration";

    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static IOptions<GatewayOptions> Options(string? key = Key, int lifetimeMinutes = 5)
        => Microsoft.Extensions.Options.Options.Create(new GatewayOptions
        {
            ServiceName = "radiology-gateway",
            IntegrationToken = new GatewayOptions.IntegrationTokenOptions
            {
                Issuer = "danphe-radiology-gateway",
                Audience = "danphe-emr-integration",
                SigningKey = key ?? string.Empty,
                LifetimeMinutes = lifetimeMinutes
            }
        });

    [Fact]
    public void GetToken_CarriesIssuerAudienceSubjectAndScopes()
    {
        var clock = new FakeClock();
        var provider = new ServiceTokenProvider(Options(), clock);

        JwtSecurityToken token = new JwtSecurityTokenHandler().ReadJwtToken(provider.GetToken());

        Assert.Equal("danphe-radiology-gateway", token.Issuer);
        Assert.Contains("danphe-emr-integration", token.Audiences);
        Assert.Equal("radiology-gateway", token.Claims.Single(c => c.Type == "sub").Value);
        Assert.Contains(RadiologyScopes.IntegrationWrite, token.Claims.Single(c => c.Type == "scope").Value);
        Assert.False(string.IsNullOrWhiteSpace(token.Claims.Single(c => c.Type == "jti").Value));
    }

    [Fact]
    public void GetToken_ExpiresAfterConfiguredLifetime()
    {
        var clock = new FakeClock();
        var provider = new ServiceTokenProvider(Options(lifetimeMinutes: 5), clock);

        JwtSecurityToken token = new JwtSecurityTokenHandler().ReadJwtToken(provider.GetToken());

        Assert.Equal(clock.Now.UtcDateTime.AddMinutes(5), token.ValidTo, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void GetToken_IsCachedWhileValid_AndRefreshedNearExpiry()
    {
        var clock = new FakeClock();
        var provider = new ServiceTokenProvider(Options(lifetimeMinutes: 5), clock);

        string first = provider.GetToken();
        clock.Now = clock.Now.AddMinutes(2);
        string second = provider.GetToken();

        Assert.Equal(first, second);
        Assert.Equal(1, provider.TokensIssued);

        // Inside the 30-second refresh skew the provider must mint a new token.
        clock.Now = clock.Now.AddMinutes(3).AddSeconds(10);
        string third = provider.GetToken();

        Assert.NotEqual(first, third);
        Assert.Equal(2, provider.TokensIssued);
    }

    [Fact]
    public void Invalidate_ForcesANewToken()
    {
        var clock = new FakeClock();
        var provider = new ServiceTokenProvider(Options(), clock);

        string first = provider.GetToken();
        provider.Invalidate();

        Assert.NotEqual(first, provider.GetToken());
        Assert.Equal(2, provider.TokensIssued);
    }

    [Fact]
    public void GetToken_RefusesAShortSigningKey()
    {
        var provider = new ServiceTokenProvider(Options("too-short"), new FakeClock());

        Assert.Throws<InvalidOperationException>(() => provider.GetToken());
    }

    [Fact]
    public void GetToken_DoesNotLeakTheSigningKeyIntoTokens()
    {
        var provider = new ServiceTokenProvider(Options(), new FakeClock());

        string token = provider.GetToken();

        // The signature is derived from the key; the key itself must never appear in the payload.
        Assert.DoesNotContain(Key, token, StringComparison.Ordinal);
    }
}
