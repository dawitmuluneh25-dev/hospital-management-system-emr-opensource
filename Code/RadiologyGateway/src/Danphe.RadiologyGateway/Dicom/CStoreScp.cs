using System.Text;
using Danphe.RadiologyGateway.Configuration;
using FellowOakDicom;
using FellowOakDicom.Network;
using Microsoft.Extensions.Options;

namespace Danphe.RadiologyGateway.Dicom;

/// <summary>
/// Inbound DIMSE storage service: accepts C-STORE, stages the instance, and answers Success only
/// once the object is durably on disk.
/// </summary>
/// <remarks>
/// <para>
/// Deliberately does **not** forward to a PACS inside the association. The modality is waiting on a
/// response, and a slow or unavailable PACS must not turn into a failed modality transfer; the
/// outbox owns forwarding (plan §8). What the modality is told is "the object is committed here",
/// which is what C-STORE success is allowed to mean.
/// </para>
/// <para>
/// C-ECHO is answered so a modality or a network team can verify reachability without storing
/// anything — every DICOM device's first integration test is an echo.
/// </para>
/// </remarks>
internal sealed class CStoreScp : DicomService, IDicomServiceProvider, IDicomCStoreProvider, IDicomCEchoProvider
{
    private readonly DicomInbox _inbox;
    private readonly DicomScpState _state;
    private readonly GatewayOptions _options;
    private readonly ILogger _logger;

    /// <summary>Created by the fo-dicom server factory through the container.</summary>
    public CStoreScp(
        INetworkStream stream,
        Encoding fallbackEncoding,
        ILogger log,
        DicomServiceDependencies dependencies,
        DicomInbox inbox,
        DicomScpState state,
        IOptions<GatewayOptions> options)
        : base(stream, fallbackEncoding, log, dependencies)
    {
        _inbox = inbox;
        _state = state;
        _options = options.Value;
        _logger = log;
    }

    /// <inheritdoc />
    public Task OnReceiveAssociationRequestAsync(DicomAssociation association)
    {
        ArgumentNullException.ThrowIfNull(association);

        // AE titles are asserted by the caller, not authenticated (DICOM PS3.8), so the allowlist is
        // a traffic-shaping control that must be paired with the network allowlist — not a substitute.
        if (!_options.Dicom.IsCallerAllowed(association.CallingAE))
        {
            string reason = $"Association from AE '{association.CallingAE}' rejected: not in Gateway:Dicom:AllowedCallingAeTitles.";
            _state.RecordRejected(reason);
            _logger.LogWarning("{Reason}", reason);
            return SendAssociationRejectAsync(
                DicomRejectResult.Permanent,
                DicomRejectSource.ServiceUser,
                DicomRejectReason.CallingAENotRecognized);
        }

        foreach (DicomPresentationContext context in association.PresentationContexts)
        {
            if (context.AbstractSyntax == DicomUID.Verification)
            {
                context.AcceptTransferSyntaxes(DicomTransferSyntax.ImplicitVRLittleEndian);
                continue;
            }

            if (context.AbstractSyntax.StorageCategory != DicomStorageCategory.None)
            {
                // Accept exactly what the modality proposed. Re-negotiating here would break
                // modalities that only speak their own local transfer syntax.
                context.AcceptTransferSyntaxes(context.GetTransferSyntaxes().ToArray());
                continue;
            }

            context.SetResult(DicomPresentationContextResult.RejectAbstractSyntaxNotSupported);
        }

        _logger.LogInformation("Association accepted from {CallingAE} for {CalledAE}.",
            association.CallingAE, association.CalledAE);

        return SendAssociationAcceptAsync(association);
    }

    /// <inheritdoc />
    public async Task<DicomCStoreResponse> OnCStoreRequestAsync(DicomCStoreRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        MappedInstance? mapped = StudyDatasetMapper.Map(
            request.Dataset,
            Association?.CallingAE,
            _options.Dicom.PatientIdIssuer);

        if (mapped is null)
        {
            const string reason = "C-STORE without a StudyInstanceUID; not indexed.";
            _state.RecordRejected(reason);
            _logger.LogWarning("{Reason} SOP instance {SopInstanceUid} from {CallingAE}.",
                reason, request.SOPInstanceUID?.UID, Association?.CallingAE);
            return new DicomCStoreResponse(request, DicomStatus.ProcessingFailure);
        }

        try
        {
            var file = new DicomFile(request.Dataset);
            await _inbox.SaveAsync(mapped, file, CancellationToken.None).ConfigureAwait(false);

            _state.RecordReceived();
            _state.LastInstanceUtc = DateTime.UtcNow;

            _logger.LogInformation("Stored {Modality} study {StudyInstanceUid} instance {SopInstanceUid} from {CallingAE}.",
                mapped.Registration.Modality, mapped.StudyInstanceUid, mapped.SopInstanceUid, Association?.CallingAE);

            return new DicomCStoreResponse(request, DicomStatus.Success);
        }
        catch (Exception ex)
        {
            // The object is not on disk, so the honest answer is a failure the modality can retry.
            _state.RecordRejected("Staging failed: " + ex.GetType().Name);
            _logger.LogError(ex, "Failed to stage instance {SopInstanceUid}.", request.SOPInstanceUID?.UID);
            return new DicomCStoreResponse(request, DicomStatus.ProcessingFailure);
        }
    }

    /// <inheritdoc />
    public Task OnCStoreRequestExceptionAsync(string tempFileName, Exception e)
    {
        // fo-dicom raises this when a dataset could not be parsed at all; nothing was staged.
        _state.RecordRejected("C-STORE dataset could not be parsed: " + (e?.GetType().Name ?? "unknown"));
        _logger.LogError(e, "C-STORE request failed before staging (temp file {TempFileName}).", tempFileName);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<DicomCEchoResponse> OnCEchoRequestAsync(DicomCEchoRequest request)
        => Task.FromResult(new DicomCEchoResponse(request, DicomStatus.Success));

    /// <inheritdoc />
    public Task OnReceiveAssociationReleaseRequestAsync() => SendAssociationReleaseResponseAsync();

    /// <inheritdoc />
    public void OnReceiveAbort(DicomAbortSource source, DicomAbortReason reason)
        => _logger.LogDebug("Association aborted by {Source}: {Reason}.", source, reason);

    /// <inheritdoc />
    public void OnConnectionClosed(Exception? exception)
    {
        if (exception is not null)
        {
            _logger.LogDebug(exception, "DICOM connection closed with an error.");
        }
    }
}
