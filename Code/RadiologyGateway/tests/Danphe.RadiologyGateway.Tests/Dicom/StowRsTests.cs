using System.Net;
using System.Text;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Dicom;
using Microsoft.Extensions.Options;
using Xunit;

namespace Danphe.RadiologyGateway.Tests.Dicom;

/// <summary>
/// STOW-RS is the transport dcm4chee makes possible (D2), so its verdict logic is tested against the
/// responses that actually matter: a clean store, a partial store, an outright refusal.
/// </summary>
public sealed class StowRsTests : IDisposable
{
    private readonly string _instance = Path.Combine(Path.GetTempPath(), "stow-" + Guid.NewGuid().ToString("N") + ".dcm");

    public StowRsTests()
    {
        File.WriteAllBytes(_instance, new byte[] { 0x44, 0x49, 0x43, 0x4D, 0x01, 0x02 });
    }

    public void Dispose()
    {
        try
        {
            File.Delete(_instance);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task ACleanStore_IsADelivery()
    {
        const string body = "[{\"00081199\":{\"vr\":\"SQ\",\"Value\":[{\"00081150\":{\"vr\":\"UI\",\"Value\":[\"1.2.3\"]}}]}}]";
        var client = new StowRsClient(new HttpClient(new StubHandler(HttpStatusCode.OK, body)));
        DicomForwardOptions pacs = Configure();

        // No throw means delivered.
        await client.SendAsync(_instance, pacs, CancellationToken.None);
    }

    [Fact]
    public async Task APartialStore_IsRefusedEvenThoughTheStatusIs200()
    {
        // 200 OK with both a stored object and a refused one: the exact trap this class exists for.
        const string body =
            "[{\"00081199\":{\"vr\":\"SQ\",\"Value\":[{\"00081150\":{\"vr\":\"UI\",\"Value\":[\"1.2.3\"]}}]}," +
            "\"00081198\":{\"vr\":\"SQ\",\"Value\":[{\"00081150\":{\"vr\":\"UI\",\"Value\":[\"1.2.4\"]}}]}}]";

        var client = new StowRsClient(new HttpClient(new StubHandler(HttpStatusCode.OK, body)));
        DicomForwardOptions pacs = Configure();

        var failure = await Assert.ThrowsAsync<DicomForwardException>(
            () => client.SendAsync(_instance, pacs, CancellationToken.None));

        Assert.Contains("refused 1", failure.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not a delivery", failure.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ARejectedRequest_IsAFailure()
    {
        var client = new StowRsClient(new HttpClient(new StubHandler(HttpStatusCode.Conflict, string.Empty)));
        DicomForwardOptions pacs = Configure();

        var failure = await Assert.ThrowsAsync<DicomForwardException>(
            () => client.SendAsync(_instance, pacs, CancellationToken.None));

        Assert.Contains("409", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnUnreadableResponseBody_IsNotAssumedToBeSuccess()
    {
        var client = new StowRsClient(new HttpClient(new StubHandler(HttpStatusCode.OK, "not json at all")));
        DicomForwardOptions pacs = Configure();

        await Assert.ThrowsAsync<DicomForwardException>(
            () => client.SendAsync(_instance, pacs, CancellationToken.None));
    }

    [Fact]
    public async Task TheBodyIsMultipartRelatedWithTheDicomPart()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "[{\"00081199\":{\"vr\":\"SQ\",\"Value\":[{}]}}]");
        var client = new StowRsClient(new HttpClient(handler));
        DicomForwardOptions pacs = Configure();

        await client.SendAsync(_instance, pacs, CancellationToken.None);

        string contentType = handler.LastRequest!.Content!.Headers.ContentType!.ToString();

        Assert.StartsWith("multipart/related", contentType, StringComparison.Ordinal);
        Assert.Contains("type=\"application/dicom\"", contentType, StringComparison.Ordinal);
        Assert.Contains("boundary=", contentType, StringComparison.Ordinal);

        string body = handler.LastBody!;
        Assert.Contains("Content-Type: application/dicom", body, StringComparison.Ordinal);
        Assert.EndsWith("/studies", handler.LastRequest.RequestUri!.AbsolutePath, StringComparison.Ordinal);
        Assert.Equal(HttpMethod.Post, handler.LastRequest.Method);
    }

    [Fact]
    public void AnEmptyBody_IsAcceptedWithoutClaimingObjectsWereStored()
    {
        StowOutcome outcome = StowRsClient.Classify(string.Empty);

        // PS3.18 allows a 2xx without a dataset; the transport succeeded, so it is not a failure, but
        // nothing claims a stored object either.
        Assert.Equal(0, outcome.FailedCount);
        Assert.Equal(0, outcome.StoredCount);
        Assert.False(outcome.HadDataset);
        Assert.True(outcome.Delivered);
    }

    [Fact]
    public void Classify_ReportsFailuresWhenPresent()
    {
        StowOutcome outcome = StowRsClient.Classify(
            "[{\"00081198\":{\"vr\":\"SQ\",\"Value\":[{},{}]}}]");

        Assert.Equal(2, outcome.FailedCount);
        Assert.False(outcome.Delivered);
    }

    [Fact]
    public void ConfiguredStowWithoutAClient_IsRefusedRatherThanReportedAsDelivered()
    {
        var options = new GatewayOptions();
        options.Pacs.Transport = DicomForwardOptions.TransportStowRs;

        var forwarder = new DicomForwarder(Options.Create(options));

        Assert.ThrowsAsync<DicomForwardException>(
            () => forwarder.SendAsync(_instance, CancellationToken.None)).GetAwaiter().GetResult();
    }

    [Fact]
    public void TransportValidationRejectsAnUnknownValueAndAMissingBaseUrl()
    {
        var options = new GatewayOptions();
        options.Pacs.Enabled = true;
        options.Pacs.Host = "pacs.local";
        options.Pacs.CalledAeTitle = "PACS";

        options.Pacs.Transport = "DICOMWEB-ISH";
        Assert.Contains(options.Validate(), problem => problem.Contains("Transport", StringComparison.Ordinal));

        options.Pacs.Transport = DicomForwardOptions.TransportStowRs;
        options.Pacs.StowRsBaseUrl = string.Empty;
        Assert.Contains(options.Validate(), problem => problem.Contains("StowRsBaseUrl", StringComparison.Ordinal));

        options.Pacs.StowRsBaseUrl = "https://pacs.local:8443/dcm4chee-arc/aets/DCM4CHEE/rs";
        Assert.DoesNotContain(options.Validate(), problem => problem.Contains("StowRsBaseUrl", StringComparison.Ordinal));
    }

    [Fact]
    public void PlainHttpStowBaseUrl_IsReportedAsACleartextRisk()
    {
        var options = new GatewayOptions();
        options.Pacs.Enabled = true;
        options.Pacs.Host = "pacs.local";
        options.Pacs.CalledAeTitle = "PACS";
        options.Pacs.Transport = DicomForwardOptions.TransportStowRs;
        options.Pacs.StowRsBaseUrl = "http://pacs.local:8080/dcm4chee-arc/aets/DCM4CHEE/rs";

        Assert.Contains(options.Validate(), problem => problem.Contains("clear text", StringComparison.OrdinalIgnoreCase));
    }

    private static DicomForwardOptions Configure()
    {
        return new DicomForwardOptions
        {
            Enabled = true,
            Host = "pacs.local",
            CalledAeTitle = "DCM4CHEE",
            Transport = DicomForwardOptions.TransportStowRs,
            StowRsBaseUrl = "https://pacs.local:8443/dcm4chee-arc/aets/DCM4CHEE/rs",
            StowTimeoutMs = 10000
        };
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;

        public StubHandler(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        public HttpRequestMessage? LastRequest { get; private set; }

        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            LastRequest = request;

            if (request.Content is not null)
            {
                LastBody = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            return new HttpResponseMessage(_status)
            {
                Content = new StringContent(_body, Encoding.UTF8, "application/dicom+json")
            };
        }
    }
}
