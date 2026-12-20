using Danphe.RadiologyGateway.Configuration;
using FellowOakDicom;
using FellowOakDicom.Network;
using FellowOakDicom.Network.Client;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>Raised when the archive does not accept an instance; carries the DIMSE status for the log.</summary>
public sealed class DicomForwardException : Exception
{
    /// <summary>Creates the exception with the status the archive returned.</summary>
    public DicomForwardException(string message) : base(message)
    {
    }

    /// <summary>Creates the exception with an inner cause.</summary>
    public DicomForwardException(string message, Exception inner) : base(message, inner)
    {
    }
}

/// <summary>
/// Sends one staged instance to the archive over DIMSE C-STORE and reports whether the archive
/// acknowledged it.
/// </summary>
/// <remarks>
/// <para>
/// The file on disk is sent unmodified. Re-encoding here would mean the archive holds something
/// different from what the modality produced, and the only copy of the original is a staging
/// directory that may later be cleaned.
/// </para>
/// <para>
/// A non-Success status is a failure, not a warning: C-STORE Success is the archive's promise to have
/// stored the object, and treating a Warning as delivery is how studies go missing quietly.
/// </para>
/// </remarks>
public sealed class DicomForwarder
{
    private readonly IOptions<GatewayOptions> _options;
    private readonly StowRsClient? _stow;

    /// <summary>Creates the forwarder from configuration.</summary>
    /// <param name="options">Gateway configuration.</param>
    /// <param name="stow">DICOMweb client; only required when the configured transport is STOW-RS.</param>
    public DicomForwarder(IOptions<GatewayOptions> options, StowRsClient? stow = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        _stow = stow;
    }

    /// <summary>Sends the file at <paramref name="instancePath"/>; throws when it is not acknowledged.</summary>
    public async Task SendAsync(string instancePath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instancePath);

        DicomForwardOptions pacs = _options.Value.Pacs;

        if (string.Equals(pacs.Transport, DicomForwardOptions.TransportStowRs, StringComparison.OrdinalIgnoreCase))
        {
            if (_stow is null)
            {
                throw new DicomForwardException(
                    "Transport is STOW-RS but no DICOMweb client is configured; refusing to report a delivery.");
            }

            await _stow.SendAsync(instancePath, pacs, cancellationToken).ConfigureAwait(false);
            return;
        }

        DicomFile file;
        try
        {
            file = await DicomFile.OpenAsync(instancePath).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new DicomForwardException("Staged file could not be read: " + ex.Message, ex);
        }

        IDicomClient client = DicomClientFactory.Create(
            pacs.Host,
            pacs.Port,
            pacs.UseTls,
            pacs.CallingAeTitle,
            pacs.CalledAeTitle);

        var request = new DicomCStoreRequest(file);

        // The status arrives on a callback, not as a return value: fo-dicom raises one response per
        // request, and a request without a captured response must not be reported as delivered.
        DicomStatus? status = null;
        request.OnResponseReceived += (_, response) => status = response.Status;

        await client.AddRequestAsync(request).ConfigureAwait(false);

        // The association timeout is applied as a deadline on the send rather than through a client
        // property, because the interface exposes no per-association timeout in this version.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(pacs.AssociationTimeoutMs);

        try
        {
            await client.SendAsync(deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DicomForwardException(FormattableString.Invariant(
                $"Association timed out after {pacs.AssociationTimeoutMs} ms."));
        }
        catch (DicomException ex)
        {
            throw new DicomForwardException("Association failed: " + ex.Message, ex);
        }

        if (status is null)
        {
            throw new DicomForwardException("The archive returned no response status for this instance.");
        }

        if (status.State != DicomState.Success)
        {
            throw new DicomForwardException(FormattableString.Invariant(
                $"Archive returned {status.State} (0x{status.Code:X4}) {status.Description}."));
        }
    }
}
