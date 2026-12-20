using DanpheEMR.Contracts.Radiology;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Dicom;

/// <summary>
/// The viewer token is the only thing standing between a browser and a patient's images, so its
/// failure modes are tested rather than assumed: tampering, expiry, wrong study, wrong key.
/// </summary>
public sealed class ViewerAccessTokenTests
{
    private const string Key = "test-signing-key-that-is-32-characters-long";
    private const string Study = "1.2.826.0.1.3680043.10.99.1";
    private const string OtherStudy = "1.2.826.0.1.3680043.10.99.2";

    private static readonly DateTime Now = new(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void AValidToken_YieldsItsStudyAndUser()
    {
        Guid jti = Guid.NewGuid();
        string token = ViewerAccessTokenCodec.Create(jti, 42, Study, Now, 5, Key);

        ViewerAccessTokenResult result = ViewerAccessTokenCodec.Verify(token, Key, Study, Now.AddMinutes(1));

        Assert.True(result.IsValid, result.Failure);
        Assert.Equal(jti, result.Jti);
        Assert.Equal(42, result.UserId);
        Assert.Equal(Study, result.StudyInstanceUid);
    }

    [Fact]
    public void ATokenForAnotherStudy_IsRefused()
    {
        string token = ViewerAccessTokenCodec.Create(Guid.NewGuid(), 42, Study, Now, 5, Key);

        // Presentation-layer scoping: a perfectly valid token must not open a different patient.
        ViewerAccessTokenResult result = ViewerAccessTokenCodec.Verify(token, Key, OtherStudy, Now);

        Assert.False(result.IsValid);
        Assert.Contains("different study", result.Failure, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AnExpiredToken_IsRefused()
    {
        string token = ViewerAccessTokenCodec.Create(Guid.NewGuid(), 42, Study, Now, 5, Key);

        // Beyond the lifetime plus the tolerated skew.
        ViewerAccessTokenResult result = ViewerAccessTokenCodec.Verify(
            token, Key, Study, Now.AddMinutes(5).AddSeconds(31));

        Assert.False(result.IsValid);
        Assert.Contains("expired", result.Failure, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ATokenFromTheFuture_IsRefused()
    {
        string token = ViewerAccessTokenCodec.Create(Guid.NewGuid(), 42, Study, Now.AddMinutes(10), 5, Key);

        ViewerAccessTokenResult result = ViewerAccessTokenCodec.Verify(token, Key, Study, Now);

        Assert.False(result.IsValid);
        Assert.Contains("not valid yet", result.Failure, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ATamperedPayload_IsRefused()
    {
        string token = ViewerAccessTokenCodec.Create(Guid.NewGuid(), 42, Study, Now, 5, Key);

        // Swap the study inside the payload, keeping the original signature: the classic attack.
        string[] parts = token.Split('.');
        string forgedPayload = Convert.ToBase64String(
                System.Text.Encoding.UTF8.GetBytes($"v1|{Guid.NewGuid():N}|42|{OtherStudy}|1|2"))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

        ViewerAccessTokenResult result = ViewerAccessTokenCodec.Verify(
            forgedPayload + "." + parts[1], Key, OtherStudy, Now);

        Assert.False(result.IsValid);
        Assert.Contains("signature", result.Failure, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AShortOrMissingKey_FailsClosed()
    {
        string token = ViewerAccessTokenCodec.Create(Guid.NewGuid(), 42, Study, Now, 5, Key);

        // A misconfigured deployment must never behave as "no signature check".
        Assert.False(ViewerAccessTokenCodec.Verify(token, string.Empty, Study, Now).IsValid);
        Assert.False(ViewerAccessTokenCodec.Verify(token, "too-short", Study, Now).IsValid);
        Assert.Throws<ArgumentException>(
            () => ViewerAccessTokenCodec.Create(Guid.NewGuid(), 42, Study, Now, 5, "too-short"));
    }

    [Fact]
    public void ARequestedLifetimeBeyondTheMaximum_IsClamped()
    {
        string token = ViewerAccessTokenCodec.Create(Guid.NewGuid(), 42, Study, Now, 1440, Key);

        // Asked for a day, got the ceiling: a token is a viewing session, not a login.
        Assert.True(ViewerAccessTokenCodec.Verify(token, Key, Study, Now.AddMinutes(59)).IsValid);
        Assert.False(ViewerAccessTokenCodec.Verify(
            token, Key, Study, Now.AddMinutes(ViewerAccessTokenCodec.MaxLifetimeMinutes).AddSeconds(31)).IsValid);
    }

    [Fact]
    public void GarbageInput_IsRefusedWithoutThrowing()
    {
        foreach (string token in new[] { "", "   ", "nodot", ".", "a.b", "!!!.???" })
        {
            ViewerAccessTokenResult result = ViewerAccessTokenCodec.Verify(token, Key, Study, Now);
            Assert.False(result.IsValid);
            Assert.False(string.IsNullOrWhiteSpace(result.Failure));
        }
    }
}
