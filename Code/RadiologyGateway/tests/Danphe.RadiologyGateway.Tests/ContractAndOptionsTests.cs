using DanpheEMR.Contracts.Privacy;
using DanpheEMR.Contracts.Radiology;
using Danphe.RadiologyGateway.Configuration;
using Xunit;

namespace Danphe.RadiologyGateway.Tests;

public class RadiologyConstantsTests
{
    [Theory]
    [InlineData(1, "RAD-00000001")]
    [InlineData(1234, "RAD-00001234")]
    [InlineData(99999999, "RAD-99999999")]
    public void FormatAccession_UsesTheAgreedFormat(int requisitionId, string expected)
    {
        Assert.Equal(expected, RadiologyConstants.FormatAccession(requisitionId));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void FormatAccession_RejectsNonPositiveIds(int requisitionId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RadiologyConstants.FormatAccession(requisitionId));
    }

    [Theory]
    [InlineData("1.2.840.113619.2.55.3.2831164566.894.1571146370.611", true)]
    [InlineData("1.2.3", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("1.2.3.", false)]
    [InlineData(".1.2.3", false)]
    [InlineData("1..2", false)]
    [InlineData("1.2.A", false)]
    [InlineData("1.2.3 4", false)]
    public void IsPlausibleStudyInstanceUid_ValidatesDicomUiShape(string value, bool expected)
    {
        Assert.Equal(expected, RadiologyConstants.IsPlausibleStudyInstanceUid(value));
    }

    [Fact]
    public void IsPlausibleStudyInstanceUid_RejectsOverlongValues()
    {
        string tooLong = string.Join('.', Enumerable.Repeat("1", 40));
        Assert.True(tooLong.Length > RadiologyConstants.MaxDicomUidLength);
        Assert.False(RadiologyConstants.IsPlausibleStudyInstanceUid(tooLong));
    }
}

public class PhiRedactorTests
{
    [Fact]
    public void CorrelationToken_IsDeterministicAndCaseInsensitive()
    {
        Assert.Equal(PhiRedactor.CorrelationToken("P-00123"), PhiRedactor.CorrelationToken("p-00123"));
        Assert.Equal(PhiRedactor.CorrelationToken("P-00123"), PhiRedactor.CorrelationToken("  P-00123  "));
    }

    [Fact]
    public void CorrelationToken_DiffersForDifferentPatients()
    {
        Assert.NotEqual(PhiRedactor.CorrelationToken("P-00123"), PhiRedactor.CorrelationToken("P-00124"));
    }

    [Fact]
    public void CorrelationToken_NeverContainsTheOriginalValue()
    {
        string token = PhiRedactor.CorrelationToken("Khadka Prasad Oli");

        Assert.DoesNotContain("Khadka", token, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Oli", token, StringComparison.OrdinalIgnoreCase);
        Assert.True(PhiRedactor.IsCorrelationToken(token));
    }

    [Fact]
    public void CorrelationToken_HandlesNullAndEmpty()
    {
        Assert.Equal("[null]", PhiRedactor.CorrelationToken(null));
        Assert.Equal("[empty]", PhiRedactor.CorrelationToken("   "));
    }

    [Fact]
    public void RedactPatientName_KeepsOnlyAFamilyInitial()
    {
        Assert.Equal("K****", PhiRedactor.RedactPatientName("Khadka^Krishna^P"));
        Assert.Equal("O***", PhiRedactor.RedactPatientName("Oli"));
        Assert.DoesNotContain("Krishna", PhiRedactor.RedactPatientName("Khadka^Krishna"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Redact_ProducesMaskPlusToken()
    {
        string redacted = PhiRedactor.Redact("P-00123");

        Assert.StartsWith(PhiRedactor.Mask, redacted);
        Assert.DoesNotContain("00123", redacted);
    }
}

public class GatewayOptionsValidationTests
{
    private static GatewayOptions Valid()
    {
        return new GatewayOptions
        {
            ServiceName = "radiology-gateway",
            IntegrationToken = new GatewayOptions.IntegrationTokenOptions
            {
                Issuer = "danphe-radiology-gateway",
                Audience = "danphe-emr-integration",
                SigningKey = "0123456789abcdef0123456789abcdef-integration",
                LifetimeMinutes = 5
            },
            Emr = new GatewayOptions.EmrOptions
            {
                BaseUrl = "https://emr.example.test/",
                HeartbeatSeconds = 60,
                RequestTimeoutSeconds = 30
            }
        };
    }

    [Fact]
    public void ValidConfiguration_HasNoProblems()
    {
        Assert.Empty(Valid().Validate());
    }

    [Fact]
    public void MissingEmrBaseUrl_IsReported()
    {
        GatewayOptions options = Valid();
        options.Emr.BaseUrl = "";

        Assert.Contains(options.Validate(), p => p.Contains("Emr:BaseUrl", StringComparison.Ordinal));
    }

    [Fact]
    public void PlainHttp_IsRejectedUnlessExplicitlyAllowed()
    {
        GatewayOptions options = Valid();
        options.Emr.BaseUrl = "http://emr.local/";

        Assert.Contains(options.Validate(), p => p.Contains("https", StringComparison.Ordinal));

        options.Emr.AllowInsecureHttp = true;
        Assert.Empty(options.Validate());
    }

    [Fact]
    public void ShortSigningKey_IsReported()
    {
        GatewayOptions options = Valid();
        options.IntegrationToken.SigningKey = "short";

        Assert.Contains(options.Validate(), p => p.Contains("32 characters", StringComparison.Ordinal));
    }

    [Fact]
    public void OutOfRangeHeartbeat_IsReported()
    {
        GatewayOptions options = Valid();
        options.Emr.HeartbeatSeconds = 2;

        Assert.Contains(options.Validate(), p => p.Contains("HeartbeatSeconds", StringComparison.Ordinal));
    }

    [Fact]
    public void AdminListenerDefaultsToLoopback()
    {
        Assert.StartsWith("http://127.0.0.1", new GatewayOptions().Admin.Url, StringComparison.Ordinal);
    }
}
