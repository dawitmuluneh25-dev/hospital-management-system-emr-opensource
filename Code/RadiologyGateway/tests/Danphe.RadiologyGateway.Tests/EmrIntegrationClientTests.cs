using System.Net;
using System.Text;
using DanpheEMR.Contracts.Radiology;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Emr;
using Danphe.RadiologyGateway.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Danphe.RadiologyGateway.Tests;

public class EmrIntegrationClientTests
{
    private const string Key = "0123456789abcdef0123456789abcdef-integration";

    /// <summary>Captures the outgoing request and answers with a canned response.</summary>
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

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;

            if (request.Content is not null)
            {
                LastBody = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            return new HttpResponseMessage(_status)
            {
                Content = new StringContent(_body, Encoding.UTF8, "application/json")
            };
        }
    }

    private static EmrIntegrationClient CreateClient(StubHandler handler, out ServiceTokenProvider tokenProvider)
    {
        var options = Microsoft.Extensions.Options.Options.Create(new GatewayOptions
        {
            ServiceName = "radiology-gateway",
            Emr = new GatewayOptions.EmrOptions
            {
                BaseUrl = "https://emr.example.test/",
                HealthPath = "api/Integration/Radiology/health",
                StudyRegistrationPath = "api/Integration/Radiology/studies"
            },
            IntegrationToken = new GatewayOptions.IntegrationTokenOptions
            {
                Issuer = "danphe-radiology-gateway",
                Audience = "danphe-emr-integration",
                SigningKey = Key,
                LifetimeMinutes = 5
            }
        });

        tokenProvider = new ServiceTokenProvider(options, TimeProvider.System);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://emr.example.test/") };

        return new EmrIntegrationClient(
            http,
            tokenProvider,
            options,
            NullLogger<EmrIntegrationClient>.Instance);
    }

    [Fact]
    public async Task RegisterStudy_PostsBearerTokenCorrelationIdAndPayload()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            "{\"Results\":{\"StudyIndexId\":42,\"StudyInstanceUID\":\"1.2.3\",\"Created\":true,\"Matched\":true,\"LinkSource\":\"ACCESSION\"},\"Status\":\"OK\",\"ErrorMessage\":\"\"}");

        EmrIntegrationClient client = CreateClient(handler, out _);

        StudyRegistrationResultDto result = await client.RegisterStudyAsync(new StudyRegistrationDto
        {
            StudyInstanceUID = "1.2.3",
            AccessionNumber = "RAD-00000007",
            PatientId = "P-1",
            CorrelationId = "abc123"
        });

        Assert.Equal(42, result.StudyIndexId);
        Assert.True(result.Created);
        Assert.Equal("ACCESSION", result.LinkSource);

        Assert.Equal(HttpMethod.Post, handler.LastRequest!.Method);
        Assert.Equal("api/Integration/Radiology/studies", handler.LastRequest!.RequestUri!.AbsolutePath.TrimStart('/'));
        Assert.Equal("Bearer", handler.LastRequest.Headers.Authorization!.Scheme);
        Assert.False(string.IsNullOrWhiteSpace(handler.LastRequest.Headers.Authorization.Parameter));
        Assert.Equal("abc123", handler.LastRequest.Headers.GetValues(RadiologyConstants.CorrelationIdHeader).Single());
        Assert.Contains("\"StudyInstanceUID\":\"1.2.3\"", handler.LastBody);
    }

    [Fact]
    public async Task GetHealth_MapsTheEnvelopePayload()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            "{\"Results\":{\"IntegrationEnabled\":false,\"DatabaseReachable\":true,\"StudyCount\":3,\"UnmatchedCount\":1,\"Notes\":[\"flag off\"]},\"Status\":\"OK\",\"ErrorMessage\":\"\"}");

        EmrIntegrationClient client = CreateClient(handler, out _);

        IntegrationHealthDto health = await client.GetHealthAsync();

        Assert.False(health.IntegrationEnabled);
        Assert.True(health.DatabaseReachable);
        Assert.Equal(3, health.StudyCount);
        Assert.Single(health.Notes);
        Assert.Equal("api/Integration/Radiology/health", handler.LastRequest!.RequestUri!.AbsolutePath.TrimStart('/'));
    }

    [Fact]
    public async Task FailedEnvelopeWith503_IsTransient()
    {
        var handler = new StubHandler(HttpStatusCode.ServiceUnavailable,
            "{\"Results\":null,\"Status\":\"Failed\",\"ErrorMessage\":\"Radiology integration is disabled by configuration flag 'Radiology.Integration.Enabled'.\"}");

        EmrIntegrationClient client = CreateClient(handler, out _);

        EmrIntegrationException ex = await Assert.ThrowsAsync<EmrIntegrationException>(
            () => client.GetHealthAsync());

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ex.StatusCode);
        Assert.True(ex.IsTransient);
        Assert.Contains("Radiology.Integration.Enabled", ex.Message);
    }

    [Fact]
    public async Task Unauthorized_InvalidatesTheCachedTokenAndIsNotTransient()
    {
        var handler = new StubHandler(HttpStatusCode.Unauthorized, "{\"Status\":\"Failed\",\"ErrorMessage\":\"token rejected\"}");

        EmrIntegrationClient client = CreateClient(handler, out ServiceTokenProvider tokenProvider);

        EmrIntegrationException ex = await Assert.ThrowsAsync<EmrIntegrationException>(
            () => client.GetHealthAsync());

        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
        Assert.False(ex.IsTransient);

        // The next call must mint a fresh token rather than replay the rejected one.
        Assert.Equal(1, tokenProvider.TokensIssued);
    }

    [Fact]
    public async Task MalformedBody_IsReportedWithoutEchoingThePayload()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "<html>login page</html>");

        EmrIntegrationClient client = CreateClient(handler, out _);

        EmrIntegrationException ex = await Assert.ThrowsAsync<EmrIntegrationException>(
            () => client.GetHealthAsync());

        Assert.False(ex.IsTransient);
        Assert.DoesNotContain("login page", ex.Message);
    }

    [Fact]
    public async Task BadRequest_IsAPermanentRejection()
    {
        var handler = new StubHandler(HttpStatusCode.BadRequest,
            "{\"Status\":\"Failed\",\"ErrorMessage\":\"StudyInstanceUID is missing or is not a valid DICOM UID\"}");

        EmrIntegrationClient client = CreateClient(handler, out _);

        EmrIntegrationException ex = await Assert.ThrowsAsync<EmrIntegrationException>(
            () => client.RegisterStudyAsync(new StudyRegistrationDto { StudyInstanceUID = "1.2.3" }));

        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
        Assert.False(ex.IsTransient);
    }
}


