using System.Net;

namespace Danphe.RadiologyGateway.Emr;

/// <summary>
/// A failed call to the EMR integration API, carrying the classification the retry policy needs.
/// </summary>
public sealed class EmrIntegrationException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="statusCode">HTTP status the EMR answered with (or a synthetic one).</param>
    /// <param name="message">Caller-safe message; must contain no PHI.</param>
    /// <param name="correlationId">Correlation id echoed from the request.</param>
    /// <param name="isTransient">True when a retry could succeed (timeout, unreachable, 5xx).</param>
    public EmrIntegrationException(HttpStatusCode statusCode, string message, string correlationId, bool isTransient)
        : base(message)
    {
        StatusCode = statusCode;
        CorrelationId = correlationId;
        IsTransient = isTransient;
    }

    /// <summary>HTTP status code of the failure.</summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>Correlation id to quote in a support ticket and to find the EMR log line.</summary>
    public string CorrelationId { get; }

    /// <summary>Whether the retry policy should try again.</summary>
    public bool IsTransient { get; }
}
