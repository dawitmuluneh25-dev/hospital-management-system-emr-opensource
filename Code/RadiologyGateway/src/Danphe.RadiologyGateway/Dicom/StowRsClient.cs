using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Danphe.RadiologyGateway.Configuration;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>
/// Posts one staged instance to a DICOMweb archive with STOW-RS and decides whether the archive
/// actually stored it.
/// </summary>
/// <remarks>
/// <para>
/// The hard part is not the POST, it is the verdict. A STOW-RS response can be an HTTP 200 that still
/// contains a Failed SOP Sequence — the archive accepted the request and rejected some or all of the
/// objects inside it. Treating the status code as the answer is how a study is reported archived while
/// it is not, which is the same failure as reading a C-STORE Warning as delivery.
/// </para>
/// <para>
/// So the rule here is: delivered only when the status is 2xx <i>and</i> no Failed SOP Sequence appears
/// in the response dataset. An empty 2xx body is accepted as delivered and recorded, because PS3.18
/// allows an archive to answer without a dataset and the transport itself succeeded.
/// </para>
/// </remarks>
public sealed class StowRsClient
{
    /// <summary>DICOM JSON tag for Referenced SOP Sequence — the objects the archive stored.</summary>
    private const string TagReferencedSopSequence = "00081199";

    /// <summary>DICOM JSON tag for Failed SOP Sequence — the objects it refused.</summary>
    private const string TagFailedSopSequence = "00081198";

    private readonly HttpClient _http;

    /// <summary>Creates the client over an injected <see cref="HttpClient"/>.</summary>
    public StowRsClient(HttpClient http)
    {
        ArgumentNullException.ThrowIfNull(http);
        _http = http;
    }

    /// <summary>Sends the file at <paramref name="instancePath"/>; throws when it is not stored.</summary>
    public async Task SendAsync(string instancePath, DicomForwardOptions pacs, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instancePath);
        ArgumentNullException.ThrowIfNull(pacs);

        if (string.IsNullOrWhiteSpace(pacs.StowRsBaseUrl))
        {
            throw new DicomForwardException("Gateway:Pacs:StowRsBaseUrl is not configured.");
        }

        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(instancePath, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException ex)
        {
            throw new DicomForwardException("Staged file could not be read: " + ex.Message, ex);
        }

        string boundary = "danphe-" + Guid.NewGuid().ToString("N");
        using var content = new ByteArrayContent(BuildBody(bytes, boundary));
        content.Headers.ContentType = MediaTypeHeaderValue.Parse(
            "multipart/related; type=\"application/dicom\"; boundary=" + boundary);

        string target = pacs.StowRsBaseUrl.TrimEnd('/') + "/studies";
        using var request = new HttpRequestMessage(HttpMethod.Post, target) { Content = content };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/dicom+json"));

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(pacs.StowTimeoutMs);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DicomForwardException(FormattableString.Invariant(
                $"STOW-RS timed out after {pacs.StowTimeoutMs} ms."));
        }
        catch (HttpRequestException ex)
        {
            throw new DicomForwardException("STOW-RS request failed: " + ex.Message, ex);
        }

        using (response)
        {
            string body = await response.Content.ReadAsStringAsync(deadline.Token).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                throw new DicomForwardException(FormattableString.Invariant(
                    $"STOW-RS returned {(int)response.StatusCode} {response.ReasonPhrase}."));
            }

            StowOutcome outcome = Classify(body);

            if (outcome.FailedCount > 0)
            {
                string stored = outcome.StoredCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string failed = outcome.FailedCount.ToString(System.Globalization.CultureInfo.InvariantCulture);

                throw new DicomForwardException(
                    "STOW-RS stored " + stored + " object(s) but refused " + failed +
                    "; a partial answer is not a delivery.");
            }
        }
    }

    /// <summary>Reads the STOW-RS response dataset just far enough to count stored and refused objects.</summary>
    internal static StowOutcome Classify(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            // 2xx without a dataset: PS3.18 permits it, and the request itself succeeded.
            return new StowOutcome(0, 0, false);
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(body);

            if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() == 0)
            {
                return new StowOutcome(0, 0, false);
            }

            JsonElement dataset = document.RootElement[0];
            int stored = CountSequenceItems(dataset, TagReferencedSopSequence);
            int failed = CountSequenceItems(dataset, TagFailedSopSequence);

            return new StowOutcome(stored, failed, true);
        }
        catch (JsonException ex)
        {
            // A body we cannot read is not evidence of storage. Refuse rather than assume success.
            throw new DicomForwardException("STOW-RS response could not be parsed: " + ex.Message, ex);
        }
    }

    private static int CountSequenceItems(JsonElement dataset, string tag)
    {
        if (!dataset.TryGetProperty(tag, out JsonElement element))
        {
            return 0;
        }

        if (!element.TryGetProperty("Value", out JsonElement value) || value.ValueKind != JsonValueKind.Array)
        {
            return 0;
        }

        return value.GetArrayLength();
    }

    /// <summary>Builds an RFC 2387 multipart/related body with one <c>application/dicom</c> part.</summary>
    internal static byte[] BuildBody(byte[] dicomBytes, string boundary)
    {
        ArgumentNullException.ThrowIfNull(dicomBytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(boundary);

        using var buffer = new MemoryStream();
        using var writer = new StreamWriter(buffer, new System.Text.UTF8Encoding(false), 1024, leaveOpen: true);

        writer.Write("--" + boundary + "\r\n");
        writer.Write("Content-Type: application/dicom\r\n");
        writer.Write("\r\n");
        writer.Flush();

        buffer.Write(dicomBytes, 0, dicomBytes.Length);

        writer.Write("\r\n--" + boundary + "--\r\n");
        writer.Flush();

        return buffer.ToArray();
    }
}

/// <summary>What a STOW-RS response said about the objects in the request.</summary>
/// <param name="StoredCount">Objects the archive listed as stored.</param>
/// <param name="FailedCount">Objects it listed as refused.</param>
/// <param name="HadDataset">Whether the response carried a dataset at all.</param>
public sealed record StowOutcome(int StoredCount, int FailedCount, bool HadDataset)
{
    /// <summary>True when the archive confirmed storage of at least one object and refused none.</summary>
    public bool Delivered => FailedCount == 0 && (HadDataset ? StoredCount > 0 : true);
}
