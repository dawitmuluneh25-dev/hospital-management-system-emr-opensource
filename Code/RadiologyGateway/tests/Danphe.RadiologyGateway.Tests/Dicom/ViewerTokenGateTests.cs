using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Dicom;
using DanpheEMR.Contracts.Radiology;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Dicom;

/// <summary>
/// Which credential opens which door: an operator token reads anything, a viewer token reads exactly one
/// study and cannot search.
/// </summary>
/// <remarks>
/// These tests use the real <see cref="ViewerAccessTokenCodec"/> from the contracts project rather than a
/// hand-rolled token, because the property under test is that the two ends agree. A stub token would prove
/// only that the gateway can verify tokens the gateway invented.
/// </remarks>
public sealed class ViewerTokenGateTests
{
    private const string SigningKey = "0123456789abcdef0123456789abcdef-integration";
    private const string Study = "1.2.826.0.1.3680043.10.5432.1";
    private const string OtherStudy = "1.2.826.0.1.3680043.10.5432.2";

    [Fact]
    public void OperatorToken_ReadsAnyStudyAndMaySearch()
    {
        GatewayOptions options = Options();

        Assert.True(ViewerTokenGate.TryAuthorise(options.Viewer.ApiToken, options, Study, out ViewerTokenGate.Grant g1, out _));
        Assert.Equal(ViewerTokenGate.Grant.OperatorToken, g1);

        Assert.True(ViewerTokenGate.TryAuthorise(options.Viewer.ApiToken, options, null, out ViewerTokenGate.Grant g2, out _));
        Assert.Equal(ViewerTokenGate.Grant.OperatorToken, g2);
    }

    [Fact]
    public void ViewerToken_OpensTheStudyItNames()
    {
        GatewayOptions options = Options();
        string token = Mint(Study, DateTime.UtcNow, 5);

        Assert.True(ViewerTokenGate.TryAuthorise(token, options, Study, out ViewerTokenGate.Grant grant, out _));
        Assert.Equal(ViewerTokenGate.Grant.ViewerToken, grant);
    }

    [Fact]
    public void ViewerToken_IsReusableWithinItsLifetime()
    {
        GatewayOptions options = Options();
        string token = Mint(Study, DateTime.UtcNow, 5);

        // This is a limit of the design, pinned so nobody "fixes" it into single use by accident. One
        // page load of the viewer costs four reads with the same token - study metadata, series,
        // instances and one rendered frame - plus one per image clicked. A token that died on first
        // presentation would refuse the second read and leave the page half-drawn. If single use is ever
        // wanted, the credential model has to change first: one read per token, or a server-side
        // exchange that mints a per-page session.
        Assert.True(ViewerTokenGate.TryAuthorise(token, options, Study, out ViewerTokenGate.Grant first, out _));
        Assert.True(ViewerTokenGate.TryAuthorise(token, options, Study, out ViewerTokenGate.Grant second, out _));
        Assert.Equal(ViewerTokenGate.Grant.ViewerToken, first);
        Assert.Equal(ViewerTokenGate.Grant.ViewerToken, second);

        // The window still closes: reuse is bounded by expiry, not unlimited.
        string expired = Mint(Study, DateTime.UtcNow.AddHours(-2), 1);
        Assert.False(ViewerTokenGate.TryAuthorise(expired, options, Study, out _, out _));
    }

    [Fact]
    public void ViewerToken_CannotOpenADifferentStudy()
    {
        GatewayOptions options = Options();
        string token = Mint(Study, DateTime.UtcNow, 5);

        Assert.False(ViewerTokenGate.TryAuthorise(token, options, OtherStudy, out _, out string reason));
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Fact]
    public void ViewerToken_CannotSearch()
    {
        GatewayOptions options = Options();
        string token = Mint(Study, DateTime.UtcNow, 5);

        // A search enumerates studies, and a token that says "study X" must not be able to.
        Assert.False(ViewerTokenGate.TryAuthorise(token, options, null, out _, out string reason));
        Assert.Contains("search", reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ViewerToken_Expires()
    {
        GatewayOptions options = Options();
        string token = Mint(Study, DateTime.UtcNow.AddHours(-2), 1);

        Assert.False(ViewerTokenGate.TryAuthorise(token, options, Study, out _, out string reason));
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Fact]
    public void ViewerToken_RefusesATamperedStudy()
    {
        GatewayOptions options = Options();
        string token = Mint(Study, DateTime.UtcNow, 5);

        // Rewrite the payload's study segment and keep the signature: the classic thing an attacker tries.
        string tampered = token.Replace(Study, OtherStudy);

        Assert.False(ViewerTokenGate.TryAuthorise(tampered, options, OtherStudy, out _, out _));
    }

    [Fact]
    public void MissingToken_IsRefusedWithAReason()
    {
        GatewayOptions options = Options();

        Assert.False(ViewerTokenGate.TryAuthorise(null, options, Study, out _, out string reason));
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Fact]
    public void WithoutASigningKey_ViewerTokensAreRefusedRatherThanAccepted()
    {
        GatewayOptions options = Options();
        options.IntegrationToken.SigningKey = string.Empty;
        string token = Mint(Study, DateTime.UtcNow, 5);

        Assert.False(ViewerTokenGate.TryAuthorise(token, options, Study, out _, out string reason));
        Assert.Contains("not configured", reason, StringComparison.OrdinalIgnoreCase);
    }

    private static string Mint(string study, DateTime issued, int minutes)
        => ViewerAccessTokenCodec.Create(Guid.NewGuid(), 1, study, issued, minutes, SigningKey);

    private static GatewayOptions Options()
    {
        return new GatewayOptions
        {
            IntegrationToken = new GatewayOptions.IntegrationTokenOptions
            {
                SigningKey = SigningKey,
                Issuer = "danphe-radiology-gateway",
                Audience = "danphe-emr-integration"
            },
            Viewer = new ViewerOptions
            {
                Enabled = true,
                Prefix = "/viewer",
                PacsDicomWebBaseUrl = "https://pacs.example.test/rs",
                ApiToken = new string('o', 40)
            }
        };
    }
}
