using System.Net;
using System.Text;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Dicom;
using Microsoft.Extensions.Options;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Dicom;

/// <summary>
/// The viewer proxy's contract: what it will express, what it refuses, and what it reports when the
/// archive misbehaves.
/// </summary>
/// <remarks>
/// These are unit tests over the proxy with a stubbed upstream, deliberately. The interesting failures
/// here are not network failures but request-shape failures — a path that escapes the base URL, a query
/// parameter that reaches the archive unfiltered, a 200 that hides an unreadable body — and those are
/// reproducible without a socket.
/// </remarks>
public sealed class DicomWebProxyTests
{
    private const string Upstream = "https://pacs.example.test/dcm4chee-arc/aets/DCM4CHEE/rs";

    [Fact]
    public void BuildUrl_ComposesTheArchiveUrlFromValidatedSegments()
    {
        DicomWebProxy proxy = Create(new StubHandler(HttpStatusCode.OK, "[]"));

        string url = proxy.BuildUrl(new[] { "studies", "1.2.840.113619.2.55.3" }, null);

        Assert.Equal(Upstream + "/studies/1.2.840.113619.2.55.3", url);
    }

    [Fact]
    public void BuildUrl_ComposesTheRenderedReadOfOneInstance()
    {
        DicomWebProxy proxy = Create(new StubHandler(HttpStatusCode.OK, "[]"));

        string url = proxy.BuildUrl(
            new[] { "studies", "1.2.3", "series", "1.2.3.1", "instances", "1.2.3.1.2", "rendered" },
            null);

        // The image route is the only read a plain <img> can consume, so its composition is worth pinning.
        Assert.Equal(Upstream + "/studies/1.2.3/series/1.2.3.1/instances/1.2.3.1.2/rendered", url);
    }

    [Fact]
    public void BuildUrl_ForwardsOnlyTheParametersAViewerNeeds()
    {
        DicomWebProxy proxy = Create(new StubHandler(HttpStatusCode.OK, "[]"));

        string url = proxy.BuildUrl(
            new[] { "studies" },
            new[]
            {
                new KeyValuePair<string, string?>("PatientID", "2505000001"),
                new KeyValuePair<string, string?>("AccessionNumber", "RAD-00000003"),
                new KeyValuePair<string, string?>("fuzzymatching", "true"),
                new KeyValuePair<string, string?>("includefield", "0020000D")
            });

        Assert.Contains("PatientID=2505000001", url);
        Assert.Contains("AccessionNumber=RAD-00000003", url);
        Assert.Contains("includefield=0020000D", url);
        // An archive-specific extension must not travel through this door.
        Assert.DoesNotContain("fuzzymatching", url);
    }

    [Fact]
    public void BuildUrl_ClampsTheLimitToTheConfiguredCap()
    {
        DicomWebProxy proxy = Create(new StubHandler(HttpStatusCode.OK, "[]"));

        string url = proxy.BuildUrl(
            new[] { "studies" },
            new[] { new KeyValuePair<string, string?>("limit", "5000") });

        Assert.Contains("limit=100", url);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("studies/../../admin")]
    [InlineData("%2e%2e")]
    [InlineData("1.2.3?x=1")]
    [InlineData("C:\\windows")]
    public void BuildUrl_RefusesASegmentThatIsNotAKeywordOrUid(string segment)
    {
        DicomWebProxy proxy = Create(new StubHandler(HttpStatusCode.OK, "[]"));

        Assert.Throws<ViewerProxyException>(() => proxy.BuildUrl(new[] { "studies", segment }, null));
    }

    [Theory]
    [InlineData("1.2.840.113619", true)]
    [InlineData("1", true)]
    [InlineData("1.2.3.4.5.6", true)]
    [InlineData("1.2.3.4.5.6.7.8.9.10.11.12.13.14.15.16.17.18.19.20", true)]
    [InlineData("", false)]
    [InlineData("abc", false)]
    [InlineData("1..2", false)]
    [InlineData("1.2.", false)]
    [InlineData("../etc/passwd", false)]
    public void IsUid_AcceptsOnlyDigitsAndDots(string value, bool expected)
    {
        Assert.Equal(expected, DicomWebProxy.IsUid(value));
    }

    [Fact]
    public async Task GetAsync_ReturnsTheArchiveStatusAndBodyUnchanged()
    {
        var handler = new StubHandler(HttpStatusCode.NotFound, "{\"error\":\"no such study\"}", "application/dicom+json");
        DicomWebProxy proxy = Create(handler, out ViewerState state);

        DicomWebProxy.ProxyResult result = await proxy.GetAsync(Upstream + "/studies/1", "application/dicom+json", default);

        Assert.Equal(HttpStatusCode.NotFound, result.Status);
        // The content type is passed through as the archive sent it, charset included: a viewer keys its
        // parser off this header, so rewriting it would misdescribe the body.
        Assert.StartsWith("application/dicom+json", result.ContentType);
        Assert.Contains("no such study", Encoding.UTF8.GetString(result.Body));
        Assert.Equal(1, state.Requests);
        Assert.Equal(0, state.Failures);
    }

    [Fact]
    public async Task GetAsync_RefusesAResponseAboveTheCap()
    {
        var options = Options(maxResponseBytes: 1024);
        var handler = new StubHandler(HttpStatusCode.OK, new string('x', 4096));
        var proxy = new DicomWebProxy(new HttpClient(handler), Microsoft.Extensions.Options.Options.Create(options), new ViewerState());

        ViewerProxyException ex = await Assert.ThrowsAsync<ViewerProxyException>(
            () => proxy.GetAsync(Upstream + "/studies/1", null, default));

        Assert.Contains("cap", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetAsync_ReportsAnUnreachableArchiveAsAFailureNotAnEmptySuccess()
    {
        var handler = new ThrowingHandler();
        DicomWebProxy proxy = Create(handler, out ViewerState state);

        await Assert.ThrowsAsync<ViewerProxyException>(
            () => proxy.GetAsync(Upstream + "/studies/1", null, default));

        Assert.Equal(1, state.Failures);
        Assert.NotNull(state.LastError);
    }

    [Fact]
    public void Validate_RefusesCleartextToANonLoopbackArchive()
    {
        ViewerOptions options = Viewer(clearText: true, upstream: "http://pacs.example.test/rs");

        IReadOnlyList<string> problems = options.Validate();

        Assert.Contains(problems, p => p.Contains("https", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_AllowsCleartextOnLoopback()
    {
        ViewerOptions options = Viewer(clearText: true, upstream: "http://127.0.0.1:8080/rs");

        Assert.Empty(options.Validate());
    }

    [Fact]
    public void Validate_RequiresATokenOfReasonableLength()
    {
        ViewerOptions shortToken = Viewer(clearText: false, upstream: Upstream, token: "tooshort");

        Assert.Contains(shortToken.Validate(), p => p.Contains("ApiToken", StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------------------------------------
    // Fixtures
    // ---------------------------------------------------------------------------------------------

    private static DicomWebProxy Create(StubHandler handler)
        => Create(handler, out _);

    private static DicomWebProxy Create(HttpMessageHandler handler, out ViewerState state)
    {
        state = new ViewerState();
        return new DicomWebProxy(new HttpClient(handler), Microsoft.Extensions.Options.Options.Create(Options()), state);
    }

    private static GatewayOptions Options(int maxResponseBytes = 128 * 1024 * 1024)
    {
        return new GatewayOptions
        {
            Viewer = new ViewerOptions
            {
                Enabled = true,
                Prefix = "/viewer",
                PacsDicomWebBaseUrl = Upstream,
                ApiToken = new string('t', 40),
                MaxResponseBytes = maxResponseBytes,
                MaxResultsPerQuery = 100
            }
        };
    }

    private static ViewerOptions Viewer(bool clearText, string upstream, string token = "0123456789abcdef0123456789abcdef")
    {
        return new ViewerOptions
        {
            Enabled = true,
            Prefix = "/viewer",
            PacsDicomWebBaseUrl = upstream,
            ApiToken = token,
            AllowCleartext = clearText
        };
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;
        private readonly string _contentType;

        public StubHandler(HttpStatusCode status, string body, string contentType = "application/dicom+json")
        {
            _status = status;
            _body = body;
            _contentType = contentType;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(_status)
            {
                Content = new StringContent(_body, Encoding.UTF8, _contentType)
            });
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => throw new HttpRequestException("connection refused");
    }
}
