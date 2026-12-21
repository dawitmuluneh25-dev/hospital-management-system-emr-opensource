using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DanpheEMR.Contracts.Radiology;
using Danphe.RadiologyGateway.Configuration;
using Danphe.RadiologyGateway.Security;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Emr;

/// <summary>
/// Typed HTTP client for the EMR machine endpoints (<c>/api/Integration/Radiology/*</c>).
/// </summary>
/// <remarks>
/// <para>
/// The gateway never writes clinical tables directly (plan §8.2): every change goes through the
/// EMR API so validation, audit and billing stay in one place. This client is the only outbound
/// path to the EMR, which keeps the token handling in one class.
/// </para>
/// <para>
/// Failure classification matters more than the happy path: a 401/403 is an identity problem (the
/// operator must fix configuration), a 503 means the EMR has the integration switched off, and a
/// 400 is a permanent payload rejection that must not be retried.
/// </para>
/// </remarks>
public sealed class EmrIntegrationClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = null
    };

    private readonly HttpClient _http;
    private readonly ServiceTokenProvider _tokenProvider;
    private readonly GatewayOptions _options;
    private readonly ILogger<EmrIntegrationClient> _logger;

    /// <summary>Creates the client over a configured <see cref="HttpClient"/>.</summary>
    public EmrIntegrationClient(
        HttpClient http,
        ServiceTokenProvider tokenProvider,
        IOptions<GatewayOptions> options,
        ILogger<EmrIntegrationClient> logger)
    {
        _http = http;
        _tokenProvider = tokenProvider;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>Integration health and backlog summary from the EMR.</summary>
    public Task<IntegrationHealthDto> GetHealthAsync(CancellationToken cancellationToken = default)
        => GetAsync<IntegrationHealthDto>(_options.Emr.HealthPath, cancellationToken);

    /// <summary>Reads one index row; null when the EMR does not know the study.</summary>
    public Task<StudyIndexDto?> GetStudyAsync(string studyInstanceUid, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(studyInstanceUid);
        string path = $"{_options.Emr.StudyRegistrationPath.TrimEnd('/')}/{Uri.EscapeDataString(studyInstanceUid.Trim())}";
        return GetAsync<StudyIndexDto?>(path, cancellationToken);
    }

    /// <summary>
    /// Reads one page of index rows for reconciliation, ordered by ascending <c>StudyIndexId</c>.
    /// </summary>
    /// <param name="afterStudyIndexId">Exclusive cursor; 0 starts at the beginning.</param>
    /// <param name="take">Page size the EMR will clamp to 1..500.</param>
    public Task<IList<StudyIndexDto>> ListStudiesAsync(
        long afterStudyIndexId,
        int take,
        CancellationToken cancellationToken = default)
    {
        string path = FormattableString.Invariant(
            $"{_options.Emr.StudyRegistrationPath.TrimEnd('/')}?afterId={afterStudyIndexId}&take={take}");

        return GetAsync<IList<StudyIndexDto>>(path, cancellationToken);
    }

    /// <summary>
    /// Registers a study in the EMR index. Idempotent on the EMR side, so a retry after a timeout
    /// is safe and returns the existing row.
    /// </summary>
    public async Task<StudyRegistrationResultDto> RegisterStudyAsync(
        StudyRegistrationDto study,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(study);

        string correlationId = string.IsNullOrWhiteSpace(study.CorrelationId)
            ? Guid.NewGuid().ToString("N")
            : study.CorrelationId;
        study.CorrelationId = correlationId;

        using HttpRequestMessage request = CreateRequest(HttpMethod.Post, _options.Emr.StudyRegistrationPath, correlationId);
        request.Content = JsonContent.Create(study, options: JsonOptions);

        using HttpResponseMessage response = await SendAsync(request, correlationId, cancellationToken).ConfigureAwait(false);
        return await ReadEnvelopeAsync<StudyRegistrationResultDto>(response, correlationId, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Records an inbound ADT message in the EMR interface log. Idempotent on the control id, so a
    /// retry after a timeout is safe.
    /// </summary>
    public async Task<AdtResultDto> RecordAdtAsync(
        AdtMessageDto message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        string correlationId = string.IsNullOrWhiteSpace(message.ControlId)
            ? Guid.NewGuid().ToString("N")
            : message.ControlId;

        using HttpRequestMessage request = CreateRequest(HttpMethod.Post, _options.Emr.AdtPath, correlationId);
        request.Content = JsonContent.Create(message, options: JsonOptions);

        using HttpResponseMessage response = await SendAsync(request, correlationId, cancellationToken).ConfigureAwait(false);
        return await ReadEnvelopeAsync<AdtResultDto>(response, correlationId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads outbox rows that are due for delivery, oldest first.
    /// </summary>
    /// <param name="take">Maximum rows; the EMR clamps it to 1..100.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public Task<IList<OutboxItemDto>> ListOutboxAsync(int take, CancellationToken cancellationToken = default)
    {
        string path = FormattableString.Invariant($"{_options.Emr.OutboxPath.TrimEnd('/')}?take={take}");
        return GetAsync<IList<OutboxItemDto>>(path, cancellationToken);
    }

    /// <summary>
    /// Reports what the sender did with one outbox row. The EMR owns the retry schedule, so this
    /// sends a verdict and reads back the state it stored.
    /// </summary>
    /// <param name="outcome">The verdict: SENT, RETRY or DEAD_LETTER.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<OutboxOutcomeResultDto> ReportOutboxOutcomeAsync(
        OutboxOutcomeDto outcome,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(outcome);

        string path = _options.Emr.OutboxPath.TrimEnd('/') + "/" +
                      outcome.OutboxId.ToString(CultureInfo.InvariantCulture) + "/outcome";

        // The row id is the natural correlation id here: an operator investigating one result can find
        // the enqueue and the outcome by the same token.
        string correlationId = "outbox-" + outcome.OutboxId.ToString(CultureInfo.InvariantCulture);

        using HttpRequestMessage request = CreateRequest(HttpMethod.Post, path, correlationId);
        request.Content = JsonContent.Create(outcome, options: JsonOptions);

        using HttpResponseMessage response = await SendAsync(request, correlationId, cancellationToken).ConfigureAwait(false);
        return await ReadEnvelopeAsync<OutboxOutcomeResultDto>(response, correlationId, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Records an inbound ORU^R01 as a revision against its order. Idempotent on the control id, so a
    /// retried message writes nothing.
    /// </summary>
    /// <param name="report">Result as the gateway parsed it.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<ReportIntakeResultDto> RecordReportAsync(
        ReportIntakeDto report,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(report);

        string correlationId = string.IsNullOrWhiteSpace(report.SourceControlId)
            ? Guid.NewGuid().ToString("N")
            : report.SourceControlId;

        using HttpRequestMessage request = CreateRequest(HttpMethod.Post, _options.Emr.ReportPath, correlationId);
        request.Content = JsonContent.Create(report, options: JsonOptions);

        using HttpResponseMessage response = await SendAsync(request, correlationId, cancellationToken).ConfigureAwait(false);
        return await ReadEnvelopeAsync<ReportIntakeResultDto>(response, correlationId, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Parks a refused message in the EMR's dead-letter table, idempotently per reference.</summary>
    public async Task<DeadLetterDto> RecordDeadLetterAsync(DeadLetterDto deadLetter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(deadLetter);

        string correlationId = Guid.NewGuid().ToString("N");

        using HttpRequestMessage request = CreateRequest(HttpMethod.Post, _options.Emr.DeadLetterPath, correlationId);
        request.Content = JsonContent.Create(deadLetter, options: JsonOptions);

        using HttpResponseMessage response = await SendAsync(request, correlationId, cancellationToken).ConfigureAwait(false);
        return await ReadEnvelopeAsync<DeadLetterDto>(response, correlationId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Lists parked messages, newest first.</summary>
    public Task<IList<DeadLetterDto>> ListDeadLettersAsync(bool includeReplayed, int take, CancellationToken cancellationToken = default)
    {
        string path = FormattableString.Invariant(
            $"{_options.Emr.DeadLetterPath.TrimEnd('/')}?includeReplayed={includeReplayed}&take={take}");

        return GetAsync<IList<DeadLetterDto>>(path, cancellationToken);
    }

    /// <summary>Records that a named operator replayed a parked message.</summary>
    public async Task<DeadLetterResultDto> MarkDeadLetterReplayedAsync(long deadLetterId, string replayedBy, CancellationToken cancellationToken = default)
    {
        string path = _options.Emr.DeadLetterPath.TrimEnd('/')
            + "/" + deadLetterId.ToString(CultureInfo.InvariantCulture)
            + "/replayed?replayedBy=" + Uri.EscapeDataString(replayedBy ?? string.Empty);

        string correlationId = "deadletter-" + deadLetterId.ToString(CultureInfo.InvariantCulture);

        using HttpRequestMessage request = CreateRequest(HttpMethod.Post, path, correlationId);
        using HttpResponseMessage response = await SendAsync(request, correlationId, cancellationToken).ConfigureAwait(false);

        return await ReadEnvelopeAsync<DeadLetterResultDto>(response, correlationId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads the scheduled orders a modality asked for.
    /// </summary>
    /// <remarks>
    /// A C-FIND response is built from this call, and a modality repeats it every few minutes, so this
    /// is the hottest read in the gateway. Dates go over the wire as <c>yyyy-MM-dd</c> calendar dates:
    /// the EMR schedules in hospital-local time and converting to UTC would move exams across midnight.
    /// </remarks>
    /// <param name="query">Modality, local-date window, and optional accession or patient filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public Task<WorklistResultDto> ListWorklistAsync(
        WorklistQueryDto query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var builder = new System.Text.StringBuilder(_options.Emr.WorklistPath.TrimEnd('/'));
        builder.Append("?take=").Append(query.Take.ToString(CultureInfo.InvariantCulture));

        if (!string.IsNullOrWhiteSpace(query.Modality))
        {
            builder.Append("&modality=").Append(Uri.EscapeDataString(query.Modality.Trim()));
        }

        if (query.FromDate.HasValue)
        {
            builder.Append("&from=").Append(query.FromDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        if (query.ToDate.HasValue)
        {
            builder.Append("&to=").Append(query.ToDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        if (!string.IsNullOrWhiteSpace(query.AccessionNumber))
        {
            builder.Append("&accession=").Append(Uri.EscapeDataString(query.AccessionNumber.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(query.PatientId))
        {
            builder.Append("&patientId=").Append(Uri.EscapeDataString(query.PatientId.Trim()));
        }

        return GetAsync<WorklistResultDto>(builder.ToString(), cancellationToken);
    }

    private async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken)
    {
        string correlationId = Guid.NewGuid().ToString("N");

        using HttpRequestMessage request = CreateRequest(HttpMethod.Get, path, correlationId);
        using HttpResponseMessage response = await SendAsync(request, correlationId, cancellationToken).ConfigureAwait(false);

        return await ReadEnvelopeAsync<T>(response, correlationId, cancellationToken).ConfigureAwait(false);
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path, string correlationId)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _tokenProvider.GetToken());
        request.Headers.TryAddWithoutValidation(RadiologyConstants.CorrelationIdHeader, correlationId);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        string correlationId,
        CancellationToken cancellationToken)
    {
        HttpResponseMessage response;

        try
        {
            response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new EmrIntegrationException(
                HttpStatusCode.RequestTimeout,
                "The EMR did not answer within the configured timeout.",
                correlationId,
                isTransient: true);
        }
        catch (HttpRequestException ex)
        {
            throw new EmrIntegrationException(
                HttpStatusCode.ServiceUnavailable,
                "The EMR is unreachable: " + ex.Message,
                correlationId,
                isTransient: true);
        }

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            // A rejected token is configuration drift (key/issuer/audience), not a transient fault.
            _tokenProvider.Invalidate();
            response.Dispose();
            throw new EmrIntegrationException(
                HttpStatusCode.Unauthorized,
                "The EMR rejected the service token; check that IntegrationToken settings match on both sides.",
                correlationId,
                isTransient: false);
        }

        return response;
    }

    private async Task<T> ReadEnvelopeAsync<T>(
        HttpResponseMessage response,
        string correlationId,
        CancellationToken cancellationToken)
    {
        RadiologyResponseEnvelope<T>? envelope;

        try
        {
            envelope = await response.Content
                .ReadFromJsonAsync<RadiologyResponseEnvelope<T>>(JsonOptions, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (JsonException ex)
        {
            // Never include the body in the message: it may carry demographics.
            response.Dispose();
            throw new EmrIntegrationException(
                response.StatusCode,
                "The EMR returned a body that is not a DanpheHTTPResponse envelope (" + ex.GetType().Name + ").",
                correlationId,
                isTransient: false);
        }

        if (envelope is null)
        {
            response.Dispose();
            throw new EmrIntegrationException(
                response.StatusCode,
                "The EMR returned an empty response.",
                correlationId,
                isTransient: false);
        }

        if (!response.IsSuccessStatusCode || !envelope.IsOk)
        {
            HttpStatusCode status = response.StatusCode;
            response.Dispose();

            string message = string.IsNullOrWhiteSpace(envelope.ErrorMessage)
                ? "The EMR reported failure (" + (int)status + ")."
                : envelope.ErrorMessage;

            _logger.LogWarning(
                "EMR call failed with {StatusCode}: {Message} (correlation {CorrelationId})",
                (int)status,
                message,
                correlationId);

            // 503 = integration flagged off; 400 = permanent rejection. Neither is worth a tight retry loop.
            bool transient = status is HttpStatusCode.ServiceUnavailable
                or HttpStatusCode.InternalServerError
                or HttpStatusCode.BadGateway
                or HttpStatusCode.GatewayTimeout;

            throw new EmrIntegrationException(status, message, correlationId, transient);
        }

        if (envelope.Results is null && typeof(T).IsClass && Nullable.GetUnderlyingType(typeof(T)) is null)
        {
            throw new EmrIntegrationException(
                response.StatusCode,
                "The EMR returned OK without a payload.",
                correlationId,
                isTransient: false);
        }

        T results = envelope.Results!;
        response.Dispose();
        return results;
    }
}
