using System.Linq;
using Danphe.RadiologyGateway.Configuration;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Configuration;

/// <summary>
/// The viewer's cross-origin allowlist, which exists because the first browser read of a study failed
/// with "Failed to fetch" while the gateway answered 200 to the same URL from a terminal.
/// </summary>
public class ViewerOptionsTests
{
    private static ViewerOptions Viewer(params string[] origins) => new()
    {
        Enabled = true,
        PacsDicomWebBaseUrl = "https://pacs.example:8443/dcm4chee-arc/aets/DCM4CHEE/rs",
        ApiToken = new string('k', ViewerOptions.MinimumTokenLength),
        AllowedOrigins = origins
    };

    [Fact]
    public void Validate_AcceptsAnEmptyAllowlist_MeaningSameOriginOnly()
    {
        Assert.Empty(Viewer().Validate());
    }

    [Fact]
    public void Validate_AcceptsAnOriginWithAPort()
    {
        Assert.Empty(Viewer("http://127.0.0.1:5099").Validate());
    }

    [Fact]
    public void Validate_AcceptsATrailingSlash_BecauseBrowsersSendTheOriginWithoutOne()
    {
        Assert.Empty(Viewer("https://emr.example.org/").Validate());
    }

    [Theory]
    [InlineData("not-an-origin")]
    [InlineData("http://127.0.0.1:5099/app")]
    [InlineData("http://127.0.0.1:5099?tenant=a")]
    [InlineData("ftp://files.example.org")]
    public void Validate_RejectsAnythingThatIsNotAnOrigin(string origin)
    {
        string problem = Assert.Single(Viewer(origin).Validate());

        Assert.Contains("is not an origin", problem);
    }

    [Fact]
    public void Validate_RejectsMoreOriginsThanTheCap()
    {
        string[] origins = Enumerable.Range(0, ViewerOptions.MaxAllowedOrigins + 1)
            .Select(index => $"http://host{index}.example.org")
            .ToArray();

        Assert.Contains(Viewer(origins).Validate(), problem => problem.Contains("at most"));
    }
}
